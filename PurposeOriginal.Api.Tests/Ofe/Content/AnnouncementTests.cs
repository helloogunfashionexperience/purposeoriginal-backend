using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Content;

[Collection(ApiCollection.Name)]
public class AnnouncementTests(ApiFactory api) : IAsyncLifetime
{
    private const string Admin = "/api/admin/ofe/announcements";
    private HttpClient _admin = null!;
    private TestEdition _edition = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
        _edition = await api.CreateEditionAsync();
    }

    public ValueTask DisposeAsync()
    {
        api.Clock.Reset();
        return ValueTask.CompletedTask;
    }

    private async Task<JsonElement> CreateAsync(object body)
    {
        var response = await _admin.PostAsJsonAsync(Admin, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadJsonAsync();
    }

    private async Task<List<string?>> PublicTitlesAsync(string? edition = null)
    {
        var url = edition is null ? "/api/ofe/announcements?pageSize=50" : $"/api/ofe/announcements?edition={edition}&pageSize=50";
        var page = await api.CreateBrowser().GetFromJsonAsync<JsonElement>(url);
        return page.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("title").GetString()).ToList();
    }

    [Fact]
    public async Task Drafts_and_scheduled_updates_stay_hidden_until_their_time()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var now = api.Clock.GetUtcNow();
        var draft = await CreateAsync(new { title = $"Draft {tag}", body = "Not yet." });
        var scheduled = await CreateAsync(new { title = $"Scheduled {tag}", body = "Soon.", publishedAt = now.AddDays(2) });
        var published = await CreateAsync(new { title = $"Live {tag}", body = "Out now.", editionId = _edition.Id, publishedAt = now.AddMinutes(-1) });

        Assert.Equal("Draft", draft.GetProperty("state").GetString());
        Assert.Equal("Scheduled", scheduled.GetProperty("state").GetString());
        Assert.Equal("Published", published.GetProperty("state").GetString());

        var titles = await PublicTitlesAsync();
        Assert.Contains($"Live {tag}", titles);
        Assert.DoesNotContain($"Draft {tag}", titles);
        Assert.DoesNotContain($"Scheduled {tag}", titles);
        var anonymous = api.CreateBrowser();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/ofe/announcements/{draft.GetProperty("id").GetGuid()}")).StatusCode);

        api.Clock.Set(now.AddDays(3));
        titles = await PublicTitlesAsync();
        Assert.True(titles.IndexOf($"Scheduled {tag}") < titles.IndexOf($"Live {tag}"));   // newest first

        var detail = await anonymous.GetFromJsonAsync<JsonElement>($"/api/ofe/announcements/{published.GetProperty("id").GetGuid()}");
        Assert.Equal("Out now.", detail.GetProperty("body").GetString());
        Assert.Equal(_edition.Slug, detail.GetProperty("edition").GetProperty("slug").GetString());
    }

    [Fact]
    public async Task Updates_about_a_draft_edition_stay_hidden_and_the_edition_filter_works()
    {
        var draftEdition = await api.CreateEditionAsync(published: false);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var past = api.Clock.GetUtcNow().AddHours(-1);
        await CreateAsync(new { title = $"Secret {tag}", body = "Shh.", editionId = draftEdition.Id, publishedAt = past });
        await CreateAsync(new { title = $"Edition {tag}", body = "Hi.", editionId = _edition.Id, publishedAt = past });
        await CreateAsync(new { title = $"General {tag}", body = "All.", publishedAt = past });

        var all = await PublicTitlesAsync();
        Assert.DoesNotContain($"Secret {tag}", all);
        Assert.Contains($"General {tag}", all);

        Assert.Equal([$"Edition {tag}"], await PublicTitlesAsync(_edition.Slug));
        var hidden = await api.CreateBrowser().GetAsync($"/api/ofe/announcements?edition={draftEdition.Slug}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task Excerpt_is_the_first_paragraph_cut_at_a_word()
    {
        var longParagraph = string.Join(' ', Enumerable.Repeat("word", 100));
        var created = await CreateAsync(new
        {
            title = $"Long {Guid.NewGuid():N}", body = $"{longParagraph}\n\nSecond paragraph.", editionId = _edition.Id,
            publishedAt = api.Clock.GetUtcNow().AddMinutes(-1),
        });

        var page = await api.CreateBrowser().GetFromJsonAsync<JsonElement>($"/api/ofe/announcements?edition={_edition.Slug}");
        var excerpt = page.GetProperty("items").EnumerateArray()
            .Single(a => a.GetProperty("id").GetGuid() == created.GetProperty("id").GetGuid())
            .GetProperty("excerpt").GetString()!;
        Assert.EndsWith("word…", excerpt);
        Assert.True(excerpt.Length <= 281);
        Assert.DoesNotContain("Second", excerpt);
    }

    [Fact]
    public async Task Admin_can_edit_unpublish_add_an_image_and_delete()
    {
        var created = await CreateAsync(new { title = "Casting call", body = "Apply now.", publishedAt = api.Clock.GetUtcNow() });
        var id = created.GetProperty("id").GetGuid();

        var image = await _admin.SendImageAsync(HttpMethod.Put, $"{Admin}/{id}/image");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        var file = api.FileFor((await image.ReadJsonAsync()).GetProperty("image"));
        Assert.True(File.Exists(file));

        var unpublished = await _admin.PutAsJsonAsync($"{Admin}/{id}", new { title = "Casting call (draft)", body = "Apply now.", publishedAt = (DateTime?)null });
        Assert.Equal(HttpStatusCode.OK, unpublished.StatusCode);
        Assert.Equal("Draft", (await unpublished.ReadJsonAsync()).GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateBrowser().GetAsync($"/api/ofe/announcements/{id}")).StatusCode);

        var drafts = await _admin.GetFromJsonAsync<JsonElement>($"{Admin}?state=Draft&pageSize=200");
        Assert.Contains(drafts.GetProperty("items").EnumerateArray(), a => a.GetProperty("id").GetGuid() == id && a.GetProperty("hasImage").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"{Admin}/{id}")).StatusCode);
        Assert.False(File.Exists(file));
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{Admin}/{id}")).StatusCode);
    }

    [Fact]
    public async Task Unknown_edition_is_rejected()
    {
        var response = await _admin.PostAsJsonAsync(Admin, new { title = "X", body = "Y", editionId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("editionId"));
    }

    [Fact]
    public async Task Admin_updates_need_a_staff_session()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateBrowser().GetAsync(Admin)).StatusCode);
    }
}

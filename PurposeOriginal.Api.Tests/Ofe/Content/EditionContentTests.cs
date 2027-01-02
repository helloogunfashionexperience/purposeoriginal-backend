using System.Net;
using System.Net.Http.Json;
using ImageMagick;
using PurposeOriginal.Api.Domain.Ofe.Content;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Content;

[Collection(ApiCollection.Name)]
public class EditionContentTests(ApiFactory api) : IAsyncLifetime
{
    private const string Admin = "/api/admin/ofe";
    private HttpClient _admin = null!;
    private TestEdition _edition = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
        _edition = await api.CreateEditionAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<System.Text.Json.JsonElement> PublicPageAsync() =>
        api.CreateBrowser().GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/ofe/{_edition.Slug}");

    // ---------- Text and cover ----------

    [Fact]
    public async Task Edition_text_shows_on_the_public_page_and_blank_fields_clear()
    {
        var response = await _admin.PutAsJsonAsync($"{Admin}/editions/{_edition.Id}/content", new
        {
            theme = "  Roots & Runways ",
            description = "Two days of fashion.\n\nIn Abeokuta.",
            highlights = "",
            videoUrl = "https://www.youtube.com/watch?v=abc",
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Roots & Runways", (await response.ReadJsonAsync()).GetProperty("theme").GetString());

        var page = await PublicPageAsync();
        Assert.Equal("Roots & Runways", page.GetProperty("theme").GetString());
        Assert.Equal("Two days of fashion.\n\nIn Abeokuta.", page.GetProperty("description").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, page.GetProperty("highlights").ValueKind);
        Assert.Equal("https://www.youtube.com/watch?v=abc", page.GetProperty("videoUrl").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, page.GetProperty("cover").ValueKind);
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("EditionContentUpdated") && l.Contains(_edition.Id.ToString()));
    }

    [Fact]
    public async Task Video_link_must_be_a_url()
    {
        var response = await _admin.PutAsJsonAsync($"{Admin}/editions/{_edition.Id}/content", new { videoUrl = "not a link" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("videoUrl"));
    }

    [Fact]
    public async Task Cover_is_cleaned_served_and_the_old_file_deleted_on_replace_and_remove()
    {
        var first = await _admin.SendImageAsync(HttpMethod.Put, $"{Admin}/editions/{_edition.Id}/cover");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var cover = (await first.ReadJsonAsync()).GetProperty("cover");
        // Turned upright (the sample is 64×32 with "rotate 90°"), location and camera data removed.
        Assert.Equal(32, cover.GetProperty("width").GetInt32());
        Assert.Equal(64, cover.GetProperty("height").GetInt32());
        var firstFile = api.FileFor(cover);
        using (var stored = new MagickImage(firstFile))
            Assert.Null(stored.GetExifProfile());

        // Served by the API in Development at /media.
        var served = await api.CreateBrowser().GetAsync(cover.GetProperty("url").GetString());
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/jpeg", served.Content.Headers.ContentType?.MediaType);

        var page = await PublicPageAsync();
        Assert.Equal(cover.GetProperty("url").GetString(), page.GetProperty("cover").GetProperty("url").GetString());

        var second = await _admin.SendImageAsync(HttpMethod.Put, $"{Admin}/editions/{_edition.Id}/cover", ModelTestData.Png());
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var secondFile = api.FileFor((await second.ReadJsonAsync()).GetProperty("cover"));
        Assert.False(File.Exists(firstFile));
        Assert.True(File.Exists(secondFile));
        Assert.EndsWith(".png", secondFile);

        var removed = await _admin.DeleteAsync($"{Admin}/editions/{_edition.Id}/cover");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await removed.ReadJsonAsync()).GetProperty("cover").ValueKind);
        Assert.False(File.Exists(secondFile));
    }

    [Fact]
    public async Task Large_images_are_shrunk_to_web_size()
    {
        var response = await _admin.SendImageAsync(HttpMethod.Put, $"{Admin}/editions/{_edition.Id}/cover", ContentTestData.Jpeg(3000, 1500));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cover = (await response.ReadJsonAsync()).GetProperty("cover");
        Assert.Equal(2400, cover.GetProperty("width").GetInt32());
        Assert.Equal(1200, cover.GetProperty("height").GetInt32());
        using var stored = new MagickImage(api.FileFor(cover));
        Assert.Equal(2400u, stored.Width);
    }

    [Fact]
    public async Task Cover_rejects_files_that_are_not_images_or_too_big()
    {
        var exe = await _admin.SendImageAsync(HttpMethod.Put, $"{Admin}/editions/{_edition.Id}/cover", ModelTestData.Exe(), "cover.jpg");
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, exe.StatusCode);

        var big = new byte[10 * 1024 * 1024 + 1];
        ModelTestData.JpegWithLocation().CopyTo(big, 0);
        var tooBig = await _admin.SendImageAsync(HttpMethod.Put, $"{Admin}/editions/{_edition.Id}/cover", big);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooBig.StatusCode);

        var content = await _admin.GetFromJsonAsync<System.Text.Json.JsonElement>($"{Admin}/editions/{_edition.Id}/content");
        Assert.Equal(System.Text.Json.JsonValueKind.Null, content.GetProperty("cover").ValueKind);
    }

    // ---------- Programme ----------

    [Fact]
    public async Task Programme_is_listed_by_start_time_and_can_be_edited_and_deleted()
    {
        var url = $"{Admin}/editions/{_edition.Id}/programme";
        var later = await _admin.PostAsJsonAsync(url, new
        {
            startsAt = "2027-12-01T15:00:00+01:00", endsAt = "2027-12-01T17:00:00+01:00",
            title = "Runway: emerging designers", location = "Main hall",
        });
        Assert.Equal(HttpStatusCode.Created, later.StatusCode);
        var earlier = await _admin.PostAsJsonAsync(url, new { startsAt = "2027-12-01T10:00:00+01:00", title = "Doors open" });
        Assert.Equal(HttpStatusCode.Created, earlier.StatusCode);

        var page = await PublicPageAsync();
        var titles = page.GetProperty("programme").EnumerateArray().Select(p => p.GetProperty("title").GetString()).ToList();
        Assert.Equal(["Doors open", "Runway: emerging designers"], titles);
        Assert.Equal(new DateTime(2027, 12, 1, 14, 0, 0, DateTimeKind.Utc),
            page.GetProperty("programme")[1].GetProperty("startsAt").GetDateTime().ToUniversalTime());

        var id = (await later.ReadJsonAsync()).GetProperty("id").GetGuid();
        var updated = await _admin.PutAsJsonAsync($"{Admin}/programme/{id}", new
        {
            startsAt = "2027-12-01T16:00:00+01:00", title = "Runway finale", description = "All designers",
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("Runway finale", (await updated.ReadJsonAsync()).GetProperty("title").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await updated.ReadJsonAsync()).GetProperty("location").ValueKind);

        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"{Admin}/programme/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.DeleteAsync($"{Admin}/programme/{id}")).StatusCode);
        var list = await _admin.GetFromJsonAsync<System.Text.Json.JsonElement>(url);
        Assert.Equal(1, list.GetArrayLength());
    }

    [Fact]
    public async Task Programme_item_must_end_after_it_starts()
    {
        var response = await _admin.PostAsJsonAsync($"{Admin}/editions/{_edition.Id}/programme", new
        {
            startsAt = "2027-12-01T15:00:00Z", endsAt = "2027-12-01T15:00:00Z", title = "Zero length",
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("endsAt"));
    }

    // ---------- People ----------

    [Fact]
    public async Task People_are_shown_in_order_with_photos_and_deleting_removes_the_photo_file()
    {
        var url = $"{Admin}/editions/{_edition.Id}/people";
        var ada = await _admin.PostAsJsonAsync(url, new { name = "Ada Designer", role = "Designer", title = "Founder, Adire House" });
        var bola = await _admin.PostAsJsonAsync(url, new { name = "Bola Speaker", role = "Speaker", linkUrl = "https://instagram.com/bola" });
        var chi = await _admin.PostAsJsonAsync(url, new { name = "Chi First", role = "Mentor", sortOrder = 0 });
        Assert.Equal(HttpStatusCode.Created, ada.StatusCode);
        Assert.Equal(0, (await ada.ReadJsonAsync()).GetProperty("sortOrder").GetInt32());
        Assert.Equal(1, (await bola.ReadJsonAsync()).GetProperty("sortOrder").GetInt32());

        var adaId = (await ada.ReadJsonAsync()).GetProperty("id").GetGuid();
        var photo = await _admin.SendImageAsync(HttpMethod.Put, $"{Admin}/people/{adaId}/photo", ContentTestData.Jpeg(2000, 3000));
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        var image = (await photo.ReadJsonAsync()).GetProperty("photo");
        Assert.Equal(1200, image.GetProperty("height").GetInt32());   // portraits are shrunk to 1200 px
        var file = api.FileFor(image);

        var people = (await PublicPageAsync()).GetProperty("people").EnumerateArray().ToList();
        // Same sort order (0): by name. Then Bola (1).
        Assert.Equal(["Ada Designer", "Chi First", "Bola Speaker"], people.Select(p => p.GetProperty("name").GetString()));
        Assert.Equal("Designer", people[0].GetProperty("role").GetString());
        Assert.Equal(image.GetProperty("url").GetString(), people[0].GetProperty("photo").GetProperty("url").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, people[1].GetProperty("photo").ValueKind);

        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"{Admin}/people/{adaId}")).StatusCode);
        Assert.False(File.Exists(file));
        Assert.Equal(2, (await PublicPageAsync()).GetProperty("people").GetArrayLength());
        Assert.Equal(HttpStatusCode.Created, chi.StatusCode);
    }

    [Fact]
    public async Task Person_needs_a_known_role()
    {
        var response = await _admin.PostAsJsonAsync($"{Admin}/editions/{_edition.Id}/people", new { name = "X", role = 42 });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("role"));
    }

    [Fact]
    public async Task Updating_a_person_without_sort_order_keeps_the_position()
    {
        var created = await _admin.PostAsJsonAsync($"{Admin}/editions/{_edition.Id}/people", new { name = "Dayo", role = "Performer", sortOrder = 7 });
        var id = (await created.ReadJsonAsync()).GetProperty("id").GetGuid();

        var updated = await _admin.PutAsJsonAsync($"{Admin}/people/{id}", new { name = "Dayo Performer", role = "Performer", bio = "Sings." });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(7, (await updated.ReadJsonAsync()).GetProperty("sortOrder").GetInt32());
        Assert.Equal("Sings.", (await updated.ReadJsonAsync()).GetProperty("bio").GetString());
    }

    // ---------- Sponsors ----------

    [Fact]
    public async Task Sponsors_keep_png_logos_and_are_shown_in_order()
    {
        var url = $"{Admin}/editions/{_edition.Id}/sponsors";
        var gold = await _admin.PostAsJsonAsync(url, new { name = "Gold Co", tier = "Gold", sortOrder = 5 });
        var headline = await _admin.PostAsJsonAsync(url, new { name = "Big Bank", tier = "Headline", websiteUrl = "https://bank.example", sortOrder = 1 });
        Assert.Equal(HttpStatusCode.Created, gold.StatusCode);

        var bankId = (await headline.ReadJsonAsync()).GetProperty("id").GetGuid();
        var logo = await _admin.SendImageAsync(HttpMethod.Put, $"{Admin}/sponsors/{bankId}/logo", ModelTestData.Png(1600, 400), "logo.png");
        Assert.Equal(HttpStatusCode.OK, logo.StatusCode);
        var image = (await logo.ReadJsonAsync()).GetProperty("logo");
        Assert.EndsWith(".png", image.GetProperty("url").GetString());
        Assert.Equal(800, image.GetProperty("width").GetInt32());

        var sponsors = (await PublicPageAsync()).GetProperty("sponsors").EnumerateArray().ToList();
        Assert.Equal(["Big Bank", "Gold Co"], sponsors.Select(s => s.GetProperty("name").GetString()));
        Assert.Equal("Headline", sponsors[0].GetProperty("tier").GetString());

        var removed = await _admin.DeleteAsync($"{Admin}/sponsors/{bankId}/logo");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.False(File.Exists(api.FileFor(image)));
    }

    // ---------- Archive, slugs, access ----------

    [Fact]
    public async Task Archive_lists_published_editions_that_have_ended_newest_first()
    {
        var older = await AddPastEditionAsync(2025, published: true);
        var newer = await AddPastEditionAsync(2026, published: true);
        var draft = await AddPastEditionAsync(2024, published: false);
        await api.WithDbAsync(async db =>
        {
            var album = new GalleryAlbum { EventId = newer.Id, Title = "Runway", Category = GalleryCategory.Runway, IsPublished = true };
            album.Photos.Add(new GalleryPhoto { Image = new() { Key = "ofe/x/a.jpg", ContentType = "image/jpeg", Width = 1, Height = 1 } });
            db.GalleryAlbums.Add(album);
            db.GalleryAlbums.Add(new GalleryAlbum { EventId = newer.Id, Title = "Empty", Category = GalleryCategory.Audience, IsPublished = true });
            await db.SaveChangesAsync();
        });

        var archive = await api.CreateBrowser().GetFromJsonAsync<System.Text.Json.JsonElement>("/api/ofe/editions");
        var slugs = archive.EnumerateArray().Select(e => e.GetProperty("slug").GetString()).ToList();
        Assert.True(slugs.IndexOf(newer.Slug) < slugs.IndexOf(older.Slug));
        Assert.DoesNotContain(draft.Slug, slugs);
        Assert.DoesNotContain(_edition.Slug, slugs);   // December 2027 hasn't happened yet
        var entry = archive.EnumerateArray().Single(e => e.GetProperty("slug").GetString() == newer.Slug);
        Assert.Equal(1, entry.GetProperty("albumCount").GetInt32());
        Assert.Equal("Theme 2026", entry.GetProperty("theme").GetString());
    }

    private async Task<Event> AddPastEditionAsync(int year, bool published)
    {
        var e = new Event
        {
            Slug = OfeTestData.NewSlug("past"),
            Name = $"OFE {year}",
            Theme = $"Theme {year}",
            Status = published ? EventStatus.Published : EventStatus.Draft,
            StartsAt = new DateTime(year, 12, 1, 9, 0, 0, DateTimeKind.Utc),
            EndsAt = new DateTime(year, 12, 1, 21, 0, 0, DateTimeKind.Utc),
        };
        await api.WithDbAsync(async db => { db.Events.Add(e); await db.SaveChangesAsync(); });
        return e;
    }

    [Theory]
    [InlineData("editions")]
    [InlineData("announcements")]
    [InlineData("gallery")]
    public async Task Public_route_names_cannot_be_edition_links(string slug)
    {
        var response = await _admin.PostAsJsonAsync($"{Admin}/editions", new
        {
            slug, name = "Clash", startsAt = "2028-12-01T09:00:00Z", endsAt = "2028-12-01T21:00:00Z",
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("slug"));
    }

    [Fact]
    public async Task Content_endpoints_need_a_staff_session()
    {
        var anonymous = api.CreateBrowser();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"{Admin}/editions/{_edition.Id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.SendImageAsync(HttpMethod.Put, $"{Admin}/editions/{_edition.Id}/cover")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{Admin}/editions/{Guid.NewGuid()}/people")).StatusCode);
    }
}

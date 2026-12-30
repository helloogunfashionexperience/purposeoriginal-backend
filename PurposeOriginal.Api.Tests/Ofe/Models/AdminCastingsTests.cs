using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Models;

[Collection(ApiCollection.Name)]
public class AdminCastingsTests(ApiFactory api) : IAsyncLifetime
{
    private const string Admin = "/api/admin/ofe/castings";
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<HttpResponseMessage> UpdateAsync(Guid id, object body) => _admin.PutAsJsonAsync($"{Admin}/{id}", body);

    [Fact]
    public async Task A_new_edition_gets_its_model_call()
    {
        var created = await (await _admin.PostAsJsonAsync("/api/admin/ofe/editions", new
        {
            slug = OfeTestData.NewSlug(),
            name = "OFE 2028",
            startsAt = DateTimeOffset.Parse("2028-12-01T10:00:00Z"),
            endsAt = DateTimeOffset.Parse("2028-12-01T20:00:00Z"),
        })).ReadJsonAsync();

        var response = await _admin.GetAsync($"{Admin}?editionId={created.GetProperty("id").GetGuid()}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var casting = await response.ReadJsonAsync();
        Assert.Equal("OFE 2028 casting", casting.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, casting.GetProperty("selectedWhatsappUrl").ValueKind);
        Assert.Equal(0, casting.GetProperty("applicationCount").GetInt32());
    }

    [Fact]
    public async Task Admin_sets_the_age_range_and_group_link_and_the_link_change_is_logged()
    {
        var edition = await api.CreateEditionAsync(selectedWhatsappUrl: null);

        var response = await UpdateAsync(edition.CastingId, new
        {
            title = "Runway casting", minAge = 18, maxAge = 28,
            selectedWhatsappUrl = " https://chat.whatsapp.com/NewSelectedGroup ",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.ReadJsonAsync();
        Assert.Equal(18, json.GetProperty("minAge").GetInt32());
        Assert.Equal(28, json.GetProperty("maxAge").GetInt32());
        Assert.Equal("https://chat.whatsapp.com/NewSelectedGroup", json.GetProperty("selectedWhatsappUrl").GetString());
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("CastingWhatsappLinkChanged") && l.Contains(edition.CastingId.ToString()));

        var publicEdition = await (await api.CreateBrowser().GetAsync($"/api/ofe/{edition.Slug}")).ReadJsonAsync();
        var modelCall = publicEdition.GetProperty("modelCall");
        Assert.Equal(18, modelCall.GetProperty("minAge").GetInt32());
        Assert.Equal(28, modelCall.GetProperty("maxAge").GetInt32());
        Assert.DoesNotContain("NewSelectedGroup", publicEdition.GetRawText());   // the group link is never public
    }

    [Fact]
    public async Task Bad_settings_are_refused()
    {
        var edition = await api.CreateEditionAsync();

        var backwards = await UpdateAsync(edition.CastingId, new { title = "Casting", minAge = 25, maxAge = 18 });
        var notWhatsapp = await UpdateAsync(edition.CastingId, new { title = "Casting", selectedWhatsappUrl = "https://evil.example.com/group" });
        var noTitle = await UpdateAsync(edition.CastingId, new { title = "  " });

        Assert.Equal(HttpStatusCode.BadRequest, backwards.StatusCode);
        Assert.NotEmpty(await backwards.FieldErrorsAsync("maxAge"));
        Assert.Equal(HttpStatusCode.BadRequest, notWhatsapp.StatusCode);
        Assert.NotEmpty(await notWhatsapp.FieldErrorsAsync("selectedWhatsappUrl"));
        Assert.Equal(HttpStatusCode.BadRequest, noTitle.StatusCode);
    }

    [Fact]
    public async Task Unknown_castings_are_not_found()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{Admin}?editionId={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await UpdateAsync(Guid.NewGuid(), new { title = "Casting" })).StatusCode);
    }
}

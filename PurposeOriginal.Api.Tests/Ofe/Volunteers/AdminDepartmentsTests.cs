using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PurposeOriginal.Api.Domain.Ofe.Volunteers;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Volunteers;

[Collection(ApiCollection.Name)]
public class AdminDepartmentsTests(ApiFactory api) : IAsyncLifetime
{
    private const string Admin = "/api/admin/ofe/departments";
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<List<JsonElement>> ListAsync(Guid editionId) =>
        (await (await _admin.GetAsync($"{Admin}?editionId={editionId}")).ReadJsonAsync()).EnumerateArray().ToList();

    [Fact]
    public async Task A_new_edition_starts_with_the_five_default_teams_switched_off()
    {
        var created = await _admin.PostAsJsonAsync("/api/admin/ofe/editions", new
        {
            slug = OfeTestData.NewSlug(), name = "Defaults test",
            startsAt = DateTimeOffset.Parse("2027-12-01T09:00:00Z"), endsAt = DateTimeOffset.Parse("2027-12-01T21:00:00Z"),
        });
        var editionId = (await created.ReadJsonAsync()).GetProperty("id").GetGuid();

        var teams = await ListAsync(editionId);

        Assert.Equal(["Backstage support", "Media", "Protocol", "Ushering", "Other"], teams.Select(t => t.GetProperty("name").GetString()));
        Assert.All(teams, t =>
        {
            Assert.False(t.GetProperty("isActive").GetBoolean());
            Assert.Equal(JsonValueKind.Null, t.GetProperty("whatsappUrl").ValueKind);
        });
        Assert.True(teams[^1].GetProperty("isOther").GetBoolean());
    }

    [Fact]
    public async Task The_list_shows_each_teams_volunteer_count()
    {
        var edition = await api.CreateEditionAsync();
        var browser = api.CreateBrowser();
        await browser.PostAsJsonAsync($"/api/ofe/{edition.Slug}/volunteers", OfeTestData.VolunteerForm(edition.Team("Media")));
        await browser.PostAsJsonAsync($"/api/ofe/{edition.Slug}/volunteers", OfeTestData.VolunteerForm(edition.Team("Media")));

        var media = (await ListAsync(edition.Id)).Single(t => t.GetProperty("name").GetString() == "Media");

        Assert.Equal(2, media.GetProperty("volunteerCount").GetInt32());
    }

    [Fact]
    public async Task A_team_cannot_be_switched_on_without_a_whatsapp_link()
    {
        var edition = await api.CreateEditionAsync();

        var create = await _admin.PostAsJsonAsync(Admin, new { editionId = edition.Id, name = "Logistics", isActive = true });
        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
        Assert.NotEmpty(await create.FieldErrorsAsync("whatsappUrl"));

        var update = await _admin.PutAsJsonAsync($"{Admin}/{edition.Team("Media")}", new { name = "Media", whatsappUrl = (string?)null, isActive = true });
        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
    }

    [Theory]
    [InlineData("http://chat.whatsapp.com/abc")]     // not https
    [InlineData("https://evil.example.com/abc")]     // not WhatsApp
    [InlineData("javascript:alert(1)")]
    public async Task Only_https_whatsapp_links_are_accepted(string link)
    {
        var edition = await api.CreateEditionAsync();
        var response = await _admin.PostAsJsonAsync(Admin, new { editionId = edition.Id, name = "Logistics", whatsappUrl = link, isActive = true });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_then_update_then_switch_off()
    {
        var edition = await api.CreateEditionAsync();

        var create = await _admin.PostAsJsonAsync(Admin, new { editionId = edition.Id, name = "Logistics", whatsappUrl = "https://chat.whatsapp.com/log1", isActive = true });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.ReadJsonAsync()).GetProperty("id").GetGuid();

        var update = await _admin.PutAsJsonAsync($"{Admin}/{id}", new { name = "Logistics & transport", whatsappUrl = "https://chat.whatsapp.com/log2", isActive = false });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var body = await update.ReadJsonAsync();
        Assert.Equal("Logistics & transport", body.GetProperty("name").GetString());
        Assert.False(body.GetProperty("isActive").GetBoolean());
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("TeamWhatsappLinkChanged") && l.Contains(id.ToString()));
    }

    [Fact]
    public async Task An_edition_has_at_most_one_other_team()
    {
        var edition = await api.CreateEditionAsync();
        var response = await _admin.PostAsJsonAsync(Admin, new { editionId = edition.Id, name = "Something else", isOther = true });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Team_names_are_unique_per_edition_ignoring_case()
    {
        var edition = await api.CreateEditionAsync();
        var response = await _admin.PostAsJsonAsync(Admin, new { editionId = edition.Id, name = "media" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        // The same name in another edition is fine.
        var other = await api.CreateEditionAsync();
        await api.WithDbAsync(db => db.VolunteerDepartments.Where(d => d.Id == other.Team("Media")).ExecuteDeleteAsync());
        Assert.Equal(HttpStatusCode.Created, (await _admin.PostAsJsonAsync(Admin, new { editionId = other.Id, name = "media" })).StatusCode);
    }

    [Fact]
    public async Task A_team_with_volunteers_cannot_be_deleted_but_an_empty_one_can()
    {
        var edition = await api.CreateEditionAsync();
        await api.CreateBrowser().PostAsJsonAsync($"/api/ofe/{edition.Slug}/volunteers", OfeTestData.VolunteerForm(edition.Team("Media")));

        Assert.Equal(HttpStatusCode.Conflict, (await _admin.DeleteAsync($"{Admin}/{edition.Team("Media")}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"{Admin}/{edition.Team("Protocol")}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{Admin}/{edition.Team("Protocol")}")).StatusCode);
    }

    [Fact]
    public async Task The_database_refuses_an_active_team_without_a_link()
    {
        var edition = await api.CreateEditionAsync();
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => api.WithDbAsync(async db =>
        {
            db.VolunteerDepartments.Add(new VolunteerDepartment { EventId = edition.Id, Name = "No link", IsActive = true });
            await db.SaveChangesAsync();
        }));
        Assert.Equal(PostgresErrorCodes.CheckViolation, (ex.InnerException as PostgresException)?.SqlState);
    }

    [Fact]
    public async Task Unknown_edition_is_404_and_no_session_is_401()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{Admin}?editionId={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateBrowser().GetAsync($"{Admin}?editionId={Guid.NewGuid()}")).StatusCode);
    }
}

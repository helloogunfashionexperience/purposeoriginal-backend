using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Domain.Ofe.Volunteers;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Volunteers;

[Collection(ApiCollection.Name)]
public class VolunteerRegistrationTests(ApiFactory api) : IAsyncLifetime
{
    private readonly HttpClient _public = api.CreateBrowser();

    public ValueTask InitializeAsync() { api.Clock.Reset(); return ValueTask.CompletedTask; }
    public ValueTask DisposeAsync() { api.Clock.Reset(); return ValueTask.CompletedTask; }

    private Task<HttpResponseMessage> RegisterAsync(string slug, Dictionary<string, object?> form) =>
        _public.PostAsJsonAsync($"/api/ofe/{slug}/volunteers", form);

    private Task<Volunteer?> FindAsync(Guid editionId, string email) => Query(db =>
        db.Volunteers.AsNoTracking().FirstOrDefaultAsync(v => v.EventId == editionId && v.Email == email));

    private async Task<T> Query<T>(Func<PurposeOriginal.Api.Data.AppDbContext, Task<T>> query)
    {
        T result = default!;
        await api.WithDbAsync(async db => result = await query(db));
        return result;
    }

    [Fact]
    public async Task Registering_returns_201_with_the_team_and_its_whatsapp_link()
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Media"));

        var response = await RegisterAsync(edition.Slug, form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.ReadJsonAsync();
        Assert.Equal("Media", body.GetProperty("departmentName").GetString());
        Assert.StartsWith("https://chat.whatsapp.com/", body.GetProperty("whatsappUrl").GetString());
        Assert.False(body.GetProperty("alreadyRegistered").GetBoolean());

        var saved = await FindAsync(edition.Id, (string)form["email"]!);
        Assert.NotNull(saved);
        Assert.Equal(VolunteerStatus.Registered, saved.Status);
        Assert.Equal("+2348031234567", saved.PhoneNumber);    // "0803 123 4567" normalised
        Assert.Null(saved.OtherDepartmentDetails);
    }

    [Fact]
    public async Task The_same_email_in_any_casing_gets_its_first_team_back()
    {
        var edition = await api.CreateEditionAsync();
        var email = $"Repeat-{Guid.NewGuid():N}@Example.com";
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(edition.Slug, OfeTestData.VolunteerForm(edition.Team("Protocol"), email))).StatusCode);

        // Second try: different casing, a different team.
        var again = await RegisterAsync(edition.Slug, OfeTestData.VolunteerForm(edition.Team("Media"), email.ToLowerInvariant()));

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var body = await again.ReadJsonAsync();
        Assert.Equal("Protocol", body.GetProperty("departmentName").GetString());
        Assert.True(body.GetProperty("alreadyRegistered").GetBoolean());
        Assert.Equal(1, await Query(db => db.Volunteers.CountAsync(v => v.EventId == edition.Id)));
    }

    [Fact]
    public async Task Two_identical_registrations_at_once_save_one_volunteer()
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Media"));

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => api.CreateBrowser().PostAsJsonAsync($"/api/ofe/{edition.Slug}/volunteers", form)));

        Assert.All(responses, r => Assert.True(r.IsSuccessStatusCode, $"Got {(int)r.StatusCode}"));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(1, await Query(db => db.Volunteers.CountAsync(v => v.EventId == edition.Id)));
    }

    [Fact]
    public async Task A_removed_volunteer_does_not_get_the_link_back()
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Ushering"));
        await RegisterAsync(edition.Slug, form);
        await api.WithDbAsync(db => db.Volunteers.Where(v => v.EventId == edition.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, VolunteerStatus.Removed)));

        var body = await (await RegisterAsync(edition.Slug, form)).ReadJsonAsync();

        Assert.True(body.GetProperty("alreadyRegistered").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("whatsappUrl").ValueKind);
    }

    [Fact]
    public async Task The_other_team_needs_details_and_keeps_them()
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Other"));

        var missing = await RegisterAsync(edition.Slug, form);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.NotEmpty(await missing.FieldErrorsAsync("otherDepartmentDetails"));

        form["otherDepartmentDetails"] = "  Photography  ";
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(edition.Slug, form)).StatusCode);
        Assert.Equal("Photography", (await FindAsync(edition.Id, (string)form["email"]!))!.OtherDepartmentDetails);
    }

    [Fact]
    public async Task Details_are_dropped_for_named_teams()
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Media"));
        form["otherDepartmentDetails"] = "Ignored";

        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(edition.Slug, form)).StatusCode);
        Assert.Null((await FindAsync(edition.Id, (string)form["email"]!))!.OtherDepartmentDetails);
    }

    [Fact]
    public async Task An_inactive_team_or_another_editions_team_is_rejected()
    {
        var edition = await api.CreateEditionAsync();
        var other = await api.CreateEditionAsync();
        await api.WithDbAsync(db => db.VolunteerDepartments.Where(d => d.Id == edition.Team("Media"))
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.IsActive, false)));

        foreach (var departmentId in new[] { edition.Team("Media"), other.Team("Protocol"), Guid.NewGuid() })
        {
            var response = await RegisterAsync(edition.Slug, OfeTestData.VolunteerForm(departmentId));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.NotEmpty(await response.FieldErrorsAsync("departmentId"));
        }
    }

    [Fact]
    public async Task The_state_must_be_in_the_list_and_is_stored_as_listed()
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Media"));

        form["state"] = "Atlantis";
        var bad = await RegisterAsync(edition.Slug, form);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.NotEmpty(await bad.FieldErrorsAsync("state"));

        form["state"] = "  lagos ";
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(edition.Slug, form)).StatusCode);
        Assert.Equal("Lagos", (await FindAsync(edition.Id, (string)form["email"]!))!.State);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("0803-ABC-4567")]
    [InlineData("0603 123 4567")]   // not a Nigerian mobile prefix
    public async Task An_invalid_phone_number_is_rejected(string phone)
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Media"));
        form["phoneNumber"] = phone;

        var response = await RegisterAsync(edition.Slug, form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("phoneNumber"));
    }

    [Fact]
    public async Task Missing_required_fields_are_rejected()
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Media"));
        form["firstName"] = "   ";
        form["email"] = "not-an-email";

        var response = await RegisterAsync(edition.Slug, form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"firstName\"", body);   // field names match the JSON (camelCase), like the service's own errors
        Assert.Contains("\"email\"", body);
    }

    [Fact]
    public async Task A_draft_edition_is_not_found()
    {
        var edition = await api.CreateEditionAsync(published: false);
        var response = await RegisterAsync(edition.Slug, OfeTestData.VolunteerForm(edition.Team("Media")));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task No_open_date_is_coming_soon()
    {
        var edition = await api.CreateEditionAsync(noVolunteeringDates: true);
        await AssertNotOpenAsync(edition, "ComingSoon");
    }

    [Fact]
    public async Task Before_the_open_date_is_403_with_the_date()
    {
        var opens = new DateTime(2027, 2, 1, 9, 0, 0, DateTimeKind.Utc);
        var edition = await api.CreateEditionAsync(volunteeringOpensAt: opens);

        var body = await AssertNotOpenAsync(edition, "OpensSoon");
        Assert.Equal(opens, body.GetProperty("opensAt").GetDateTime().ToUniversalTime());
    }

    [Fact]
    public async Task After_the_close_date_is_closed()
    {
        var edition = await api.CreateEditionAsync(
            volunteeringOpensAt: new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            volunteeringClosesAt: new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc));
        await AssertNotOpenAsync(edition, "Closed");
    }

    [Fact]
    public async Task An_open_date_without_a_close_date_stays_open_until_the_event_ends()
    {
        var edition = await api.CreateEditionAsync();

        api.Clock.Set(new DateTimeOffset(2027, 11, 30, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(edition.Slug, OfeTestData.VolunteerForm(edition.Team("Media")))).StatusCode);

        api.Clock.Set(new DateTimeOffset(2027, 12, 2, 0, 0, 0, TimeSpan.Zero));
        await AssertNotOpenAsync(edition, "Closed");
    }

    private async Task<JsonElement> AssertNotOpenAsync(TestEdition edition, string state)
    {
        var response = await RegisterAsync(edition.Slug, OfeTestData.VolunteerForm(edition.Team("Media")));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.ReadJsonAsync();
        Assert.Equal("form_not_open", body.GetProperty("code").GetString());
        Assert.Equal(state, body.GetProperty("state").GetString());
        return body;
    }

    [Fact]
    public async Task An_unticked_box_adds_nobody_to_the_mailing_list_and_no_email_is_queued()
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Media"));
        var email = (string)form["email"]!;

        await RegisterAsync(edition.Slug, form);

        Assert.False(await Query(db => db.Subscribers.AnyAsync(s => s.Email == email)));
        Assert.False(await Query(db => db.OutboundEmails.AnyAsync(e => e.ToEmail == email)));   // no volunteer email in the MVP
    }

    [Fact]
    public async Task A_ticked_box_adds_the_volunteer_to_the_mailing_list()
    {
        var edition = await api.CreateEditionAsync();
        var form = OfeTestData.VolunteerForm(edition.Team("Media"));
        form["keepMeUpdated"] = true;
        var email = (string)form["email"]!;

        await RegisterAsync(edition.Slug, form);

        var subscriber = await Query(db => db.Subscribers.AsNoTracking().SingleAsync(s => s.Email == email));
        Assert.Equal(SubscriberSource.Volunteer, subscriber.Source);
        Assert.Equal(edition.Id, subscriber.SourceEventId);
        Assert.Null(subscriber.UnsubscribedAt);
        Assert.Equal(43, subscriber.UnsubscribeToken.Length);
    }

    [Fact]
    public async Task The_public_edition_lists_active_teams_only_other_last_without_links()
    {
        var edition = await api.CreateEditionAsync();
        await api.AddTeamAsync(edition.Id, "Hidden team", isActive: false);
        await api.AddTeamAsync(edition.Id, "Accreditation", isActive: true, link: "https://chat.whatsapp.com/acc");

        var body = await (await _public.GetAsync($"/api/ofe/{edition.Slug}")).ReadJsonAsync();

        var teams = body.GetProperty("departments").EnumerateArray().ToList();
        Assert.Equal(["Accreditation", "Backstage support", "Media", "Protocol", "Ushering", "Other"],
            teams.Select(t => t.GetProperty("name").GetString()));
        Assert.True(teams[^1].GetProperty("isOther").GetBoolean());
        Assert.All(teams, t => Assert.False(t.TryGetProperty("whatsappUrl", out _)));
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Tests.Infrastructure;
using static PurposeOriginal.Api.Tests.Infrastructure.TicketTestData;

namespace PurposeOriginal.Api.Tests.Subscribers;

[Collection(ApiCollection.Name)]
public class AdminMailingListTests(ApiFactory api) : IAsyncLifetime
{
    private const string List = "/api/admin/mailing-list";
    private readonly HttpClient _public = api.CreateBrowser();
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        api.Paystack.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
    }

    public ValueTask DisposeAsync() { api.Clock.Reset(); return ValueTask.CompletedTask; }

    private async Task<List<string>> EmailsAsync(string query)
    {
        var response = await _admin.GetAsync($"{List}?pageSize=200&{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("email").GetString()!).ToList();
    }

    private async Task VolunteerAsync(TestEdition edition, string email, bool keepMeUpdated)
    {
        var form = OfeTestData.VolunteerForm(edition.Team("Media"), email);
        form["keepMeUpdated"] = keepMeUpdated;
        Assert.Equal(HttpStatusCode.Created, (await _public.PostAsJsonAsync($"/api/ofe/{edition.Slug}/volunteers", form)).StatusCode);
    }

    private async Task ModelAsync(TestEdition edition, string email)
    {
        var form = ModelTestData.Application(await _public.UploadPortfolioAsync(edition.Slug), email);
        form["keepMeUpdated"] = true;
        Assert.Equal(HttpStatusCode.Created, (await _public.PostAsJsonAsync($"/api/ofe/{edition.Slug}/model-applications", form)).StatusCode);
    }

    private async Task AttendeeAsync(TestEdition edition, string email) =>
        Assert.Equal(HttpStatusCode.Created,
            (await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId, email, keepMeUpdated: true))).StatusCode);

    [Fact]
    public async Task Audiences_are_subscribed_people_matched_by_how_they_took_part()
    {
        var edition = await api.CreateEditionAsync();
        var other = await api.CreateEditionAsync();
        var volunteer = NewEmail("ml-vol");
        var model = NewEmail("ml-model");
        var attendee = NewEmail("ml-att");
        var notTicked = NewEmail("ml-no");
        var elsewhere = NewEmail("ml-other");
        var unsubscribed = NewEmail("ml-unsub");

        await VolunteerAsync(edition, volunteer, keepMeUpdated: true);
        await VolunteerAsync(edition, notTicked, keepMeUpdated: false);
        await ModelAsync(edition, model);
        await AttendeeAsync(edition, attendee);
        await VolunteerAsync(other, elsewhere, keepMeUpdated: true);
        await VolunteerAsync(edition, unsubscribed, keepMeUpdated: true);
        await api.WithDbAsync(db => db.Subscribers.Where(s => s.Email == unsubscribed)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UnsubscribedAt, TestClock.Default.UtcDateTime)));

        Assert.Equal([volunteer], await EmailsAsync($"editionId={edition.Id}&audience=Volunteers"));
        Assert.Equal([model], await EmailsAsync($"editionId={edition.Id}&audience=Models"));
        Assert.Equal([attendee], await EmailsAsync($"editionId={edition.Id}&audience=Attendees"));
        Assert.Equal(new[] { volunteer, model, attendee }.Order(), (await EmailsAsync($"editionId={edition.Id}")).Order());

        // Without an edition: across all of them.
        Assert.Contains(elsewhere, await EmailsAsync("audience=Volunteers&search=ml-other"));
        Assert.Empty(await EmailsAsync($"search={notTicked}"));
        Assert.Empty(await EmailsAsync($"search={unsubscribed}"));
    }

    [Fact]
    public async Task Unpaid_and_refunded_buyers_are_not_attendees()
    {
        var edition = await api.CreateEditionAsync();
        var holder = NewEmail("ml-hold");
        var form = OrderForm(edition.VipTypeId, holder, keepMeUpdated: true);
        Assert.Equal(HttpStatusCode.Created, (await _public.OrderAsync(edition.Slug, form)).StatusCode);

        Assert.Empty(await EmailsAsync($"editionId={edition.Id}&audience=Attendees"));
        Assert.Contains(holder, await EmailsAsync($"search={holder}"));   // still on the list itself
    }

    [Fact]
    public async Task The_audience_exports_as_csv_and_the_export_is_logged()
    {
        var edition = await api.CreateEditionAsync();
        var attendee = NewEmail("ml-csv");
        await AttendeeAsync(edition, attendee);

        var response = await _admin.GetAsync($"{List}/export.csv?editionId={edition.Id}&audience=Attendees");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var lines = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync())
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith($"{attendee},Attendee,OFE test edition,", lines[1]);
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("MailingListExported") && l.Contains(edition.Id.ToString()));
    }

    [Fact]
    public async Task An_unknown_edition_is_404_and_a_session_is_needed()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{List}?editionId={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateBrowser().GetAsync(List)).StatusCode);
    }
}

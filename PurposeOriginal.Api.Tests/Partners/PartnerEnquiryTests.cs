using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Partners;

[Collection(ApiCollection.Name)]
public class PartnerEnquiryTests(ApiFactory api) : IAsyncLifetime
{
    private const string Public = "/api/partner-enquiries";
    private const string Admin = "/api/admin/partner-enquiries";
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static Dictionary<string, object?> Form(string? email = null) => new()
    {
        ["name"] = "Tolu Partner",
        ["organisation"] = $"Brand {Guid.NewGuid():N}"[..20],
        ["email"] = email ?? $"partner-{Guid.NewGuid():N}@example.com",
        ["phoneNumber"] = "0803 123 4567",
        ["message"] = "We'd like to sponsor the runway.",
        ["turnstileToken"] = "test-token",
    };

    private async Task<JsonElement> FindAsync(string organisation)
    {
        var list = await _admin.GetFromJsonAsync<JsonElement>($"{Admin}?search={Uri.EscapeDataString(organisation)}");
        return Assert.Single(list.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Enquiry_is_saved_for_the_team_without_sending_email()
    {
        var edition = await api.CreateEditionAsync();
        var form = Form();
        form["editionSlug"] = edition.Slug;
        var emailsBefore = await api.QueryAsync(db => db.OutboundEmails.CountAsync());

        var response = await api.CreateBrowser().PostAsJsonAsync(Public, form);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var item = await FindAsync((string)form["organisation"]!);
        Assert.Equal("New", item.GetProperty("status").GetString());
        Assert.Equal("OFE test edition", item.GetProperty("editionName").GetString());

        var detail = await _admin.GetFromJsonAsync<JsonElement>($"{Admin}/{item.GetProperty("id").GetGuid()}");
        Assert.Equal("+2348031234567", detail.GetProperty("phoneNumber").GetString());
        Assert.Equal("We'd like to sponsor the runway.", detail.GetProperty("message").GetString());
        Assert.Equal(emailsBefore, await api.QueryAsync(db => db.OutboundEmails.CountAsync()));
    }

    [Fact]
    public async Task Bad_phone_and_unknown_or_draft_edition_are_rejected()
    {
        var draft = await api.CreateEditionAsync(published: false);
        var form = Form();
        form["phoneNumber"] = "12";
        form["editionSlug"] = draft.Slug;

        var response = await api.CreateBrowser().PostAsJsonAsync(Public, form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("phoneNumber"));
        Assert.NotEmpty(await response.FieldErrorsAsync("editionSlug"));
    }

    [Fact]
    public async Task Phone_is_optional()
    {
        var form = Form();
        form["phoneNumber"] = null;
        Assert.Equal(HttpStatusCode.NoContent, (await api.CreateBrowser().PostAsJsonAsync(Public, form)).StatusCode);
    }

    [Fact]
    public async Task Status_change_records_who_and_when_and_is_logged()
    {
        var form = Form();
        await api.CreateBrowser().PostAsJsonAsync(Public, form);
        var id = (await FindAsync((string)form["organisation"]!)).GetProperty("id").GetGuid();

        var response = await _admin.PutAsJsonAsync($"{Admin}/{id}/status", new { status = "Contacted" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.ReadJsonAsync();
        Assert.Equal("Contacted", body.GetProperty("status").GetString());
        Assert.Equal("Test Admin", body.GetProperty("statusChangedByName").GetString());
        Assert.Equal(TestClock.Default.UtcDateTime, body.GetProperty("statusChangedAt").GetDateTime().ToUniversalTime());
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("PartnerEnquiryStatusChanged") && l.Contains(id.ToString()));

        var contacted = await _admin.GetFromJsonAsync<JsonElement>($"{Admin}?status=Contacted&pageSize=200");
        Assert.Contains(contacted.GetProperty("items").EnumerateArray(), e => e.GetProperty("id").GetGuid() == id);
        var fresh = await _admin.GetFromJsonAsync<JsonElement>($"{Admin}?status=New&pageSize=200");
        Assert.DoesNotContain(fresh.GetProperty("items").EnumerateArray(), e => e.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task Admin_list_needs_a_staff_session()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateBrowser().GetAsync(Admin)).StatusCode);
    }
}

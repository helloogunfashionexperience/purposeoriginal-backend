using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Infrastructure.Auth;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Models;

[Collection(ApiCollection.Name)]
public class AdminModelApplicationsTests(ApiFactory api) : IAsyncLifetime
{
    private const string Admin = "/api/admin/ofe/model-applications";
    private HttpClient _admin = null!;
    private HttpClient _public = null!;
    private TestEdition _edition = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
        _public = api.CreateBrowser();
        _edition = await api.CreateEditionAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<Guid> ApplyAsync(Action<Dictionary<string, object?>>? change = null, TestEdition? edition = null)
    {
        edition ??= _edition;
        var form = ModelTestData.Application(await _public.UploadPortfolioAsync(edition.Slug));
        change?.Invoke(form);
        var response = await _public.PostAsJsonAsync($"/api/ofe/{edition.Slug}/model-applications", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadJsonAsync()).GetProperty("applicationId").GetGuid();
    }

    private async Task<JsonElement> ListAsync(string query = "") =>
        await (await _admin.GetAsync($"{Admin}?editionId={_edition.Id}&{query}")).ReadJsonAsync();

    private Task<HttpResponseMessage> SetStatusAsync(Guid id, string status, HttpClient? client = null) =>
        (client ?? _admin).PutAsJsonAsync($"{Admin}/{id}/status", new { status });

    [Fact]
    public async Task Admin_endpoints_need_a_staff_session()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _public.GetAsync($"{Admin}?editionId={_edition.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _public.GetAsync($"/api/admin/ofe/castings?editionId={_edition.Id}")).StatusCode);
    }

    [Fact]
    public async Task The_list_filters_and_never_includes_health_answers()
    {
        await ApplyAsync(f => { f.Section("aboutYou")["firstName"] = "Kemi"; f.Section("aboutYou")["age"] = 19; });
        await ApplyAsync(f => { f.Section("aboutYou")["gender"] = "Male"; f.Section("measurements")["height"] = 188; });
        await ApplyAsync(f => f.Section("experience")["hasRunwayExperience"] = false);
        await ApplyAsync(edition: await api.CreateEditionAsync());   // another edition: never listed here

        var all = await ListAsync();
        Assert.Equal(3, all.GetProperty("totalCount").GetInt32());
        Assert.DoesNotContain("medicalConditions", all.GetRawText(), StringComparison.OrdinalIgnoreCase);

        Assert.Equal(1, (await ListAsync("gender=Male")).GetProperty("totalCount").GetInt32());
        Assert.Equal(1, (await ListAsync("minHeightCm=180")).GetProperty("totalCount").GetInt32());
        Assert.Equal(1, (await ListAsync("hasRunwayExperience=false")).GetProperty("totalCount").GetInt32());
        Assert.Equal(1, (await ListAsync("maxAge=20")).GetProperty("totalCount").GetInt32());
        Assert.Equal("Kemi", (await ListAsync("search=kem")).GetProperty("items")[0].GetProperty("firstName").GetString());
        Assert.Equal(3, (await ListAsync("search=0803 123 4567")).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task The_detail_has_every_answer_health_and_working_file_links()
    {
        var id = await ApplyAsync();

        var response = await _admin.GetAsync($"{Admin}/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.ReadJsonAsync();
        Assert.Equal(_edition.Id, json.GetProperty("editionId").GetGuid());
        Assert.Equal("Asthma (mild)", json.GetProperty("health").GetProperty("medicalConditions").GetString());
        Assert.Equal(175m, json.GetProperty("measurements").GetProperty("heightCm").GetDecimal());

        var portfolio = json.GetProperty("portfolio");
        Assert.Equal(TestClock.Default.UtcDateTime.AddMinutes(15), portfolio.GetProperty("linksExpireAt").GetDateTime());
        var video = portfolio.GetProperty("walkVideo");
        Assert.Equal("video/mp4", video.GetProperty("contentType").GetString());

        var file = await _public.GetAsync(new Uri(video.GetProperty("url").GetString()!).PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("video/mp4", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ModelTestData.Mp4(), await file.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task A_tampered_file_link_does_not_work()
    {
        var id = await ApplyAsync();
        var json = await (await _admin.GetAsync($"{Admin}/{id}")).ReadJsonAsync();
        var url = new Uri(json.GetProperty("portfolio").GetProperty("headshot").GetProperty("url").GetString()!).PathAndQuery;

        var response = await _public.GetAsync(url[..^4] + "AAAA");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Staff_without_health_access_get_the_application_without_health_answers()
    {
        var id = await ApplyAsync();
        await using var noHealth = api.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.PostConfigure<AuthorizationOptions>(o => o.AddPolicy(AuthPolicies.CanSeeHealthData, p => p.RequireAssertion(_ => false)))));
        var browser = noHealth.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false,
        });
        var email = await api.CreateStaffAsync();
        (await browser.PostAsJsonAsync("/api/auth/login", new { email, password = ApiFactory.StaffPassword })).EnsureSuccessStatusCode();

        var response = await browser.GetAsync($"{Admin}/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.ReadJsonAsync();
        Assert.Equal(JsonValueKind.Null, json.GetProperty("health").ValueKind);
        Assert.DoesNotContain("Asthma", json.GetRawText());
    }

    [Fact]
    public async Task Selecting_a_model_records_who_and_when_and_queues_the_email_with_the_group_link()
    {
        var id = await ApplyAsync(f => f.Section("aboutYou")["firstName"] = "Bisi");
        api.Clock.Set(TestClock.Default.AddHours(1));   // within the 8-hour staff session

        var response = await SetStatusAsync(id, "Selected");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.ReadJsonAsync();
        Assert.Equal("Selected", json.GetProperty("status").GetString());
        Assert.Equal(TestClock.Default.UtcDateTime.AddHours(1), json.GetProperty("statusChangedAt").GetDateTime());
        Assert.Equal("Test Admin", json.GetProperty("statusChangedByName").GetString());

        var email = json.GetProperty("email").GetString()!;
        OutboundEmail? selected = null;
        await api.WithDbAsync(async db => selected = await db.OutboundEmails.AsNoTracking()
            .SingleAsync(e => e.ToEmail == email && e.Template == EmailTemplate.ModelSelected));
        Assert.Contains("https://chat.whatsapp.com/selected-models-test", selected!.TextBody);
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("ModelApplicationStatusChanged") && l.Contains(id.ToString()));

        // Saving the same status again changes nothing and sends nothing.
        Assert.Equal(HttpStatusCode.OK, (await SetStatusAsync(id, "Selected")).StatusCode);
        var count = 0;
        await api.WithDbAsync(async db => count = await db.OutboundEmails.CountAsync(e => e.ToEmail == email && e.Template == EmailTemplate.ModelSelected));
        Assert.Equal(1, count);
        api.Clock.Reset();
    }

    [Fact]
    public async Task A_model_cannot_be_selected_before_the_group_link_is_set()
    {
        var edition = await api.CreateEditionAsync(selectedWhatsappUrl: null);
        var id = await ApplyAsync(edition: edition);

        var response = await SetStatusAsync(id, "Selected");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("status"));
        Assert.Equal(HttpStatusCode.OK, (await SetStatusAsync(id, "Shortlisted")).StatusCode);
    }

    [Fact]
    public async Task The_CSV_export_has_no_health_answers_and_is_logged()
    {
        await ApplyAsync(f => f.Section("aboutYou")["lastName"] = "=HYPERLINK(\"x\")");

        var response = await _admin.GetAsync($"{Admin}/export.csv?editionId={_edition.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        var text = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync());
        Assert.DoesNotContain("Asthma", text);
        Assert.DoesNotContain(",=HYPERLINK", text);              // formula escaped
        Assert.Contains("Lagos Fashion Week", text);
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("ModelApplicationsExported") && l.Contains(_edition.Id.ToString()));
    }

    [Fact]
    public async Task Unknown_editions_and_applications_are_not_found()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{Admin}?editionId={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{Admin}/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SetStatusAsync(Guid.NewGuid(), "Shortlisted")).StatusCode);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Volunteers;

[Collection(ApiCollection.Name)]
public class AdminVolunteersTests(ApiFactory api) : IAsyncLifetime
{
    private const string Admin = "/api/admin/ofe/volunteers";
    private HttpClient _admin = null!;
    private TestEdition _edition = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
        _edition = await api.CreateEditionAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<Guid> RegisterAsync(string team, Action<Dictionary<string, object?>>? change = null)
    {
        var form = OfeTestData.VolunteerForm(_edition.Team(team));
        if (team == "Other") form["otherDepartmentDetails"] = "Anything";
        change?.Invoke(form);
        var response = await api.CreateBrowser().PostAsJsonAsync($"/api/ofe/{_edition.Slug}/volunteers", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var list = await (await _admin.GetAsync($"{Admin}?editionId={_edition.Id}&search={Uri.EscapeDataString((string)form["email"]!)}")).ReadJsonAsync();
        return list.GetProperty("items")[0].GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> ListAsync(string query) =>
        await (await _admin.GetAsync($"{Admin}?editionId={_edition.Id}&{query}")).ReadJsonAsync();

    [Fact]
    public async Task List_filters_by_team_and_pages()
    {
        await RegisterAsync("Media");
        await RegisterAsync("Media");
        await RegisterAsync("Protocol");

        var media = await ListAsync($"departmentId={_edition.Team("Media")}&pageSize=1&page=2");

        Assert.Equal(2, media.GetProperty("totalCount").GetInt32());
        Assert.Single(media.GetProperty("items").EnumerateArray());
        Assert.Equal("Media", media.GetProperty("items")[0].GetProperty("departmentName").GetString());
    }

    [Fact]
    public async Task Search_matches_names_and_a_phone_number_typed_in_local_format()
    {
        await RegisterAsync("Media", f => { f["firstName"] = "Chiamaka"; f["phoneNumber"] = "+234 909 876 5432"; });
        await RegisterAsync("Media", f => f["firstName"] = "Tunde");

        Assert.Equal(1, (await ListAsync("search=chiam")).GetProperty("totalCount").GetInt32());
        Assert.Equal(1, (await ListAsync("search=0909%20876%205432")).GetProperty("totalCount").GetInt32());
        Assert.Equal(0, (await ListAsync("search=%25")).GetProperty("totalCount").GetInt32());   // "%" is literal, not a wildcard
    }

    [Fact]
    public async Task Status_change_is_saved_filterable_and_logged()
    {
        var id = await RegisterAsync("Ushering");

        var response = await _admin.PutAsJsonAsync($"{Admin}/{id}/status", new { status = "Confirmed" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Confirmed", (await response.ReadJsonAsync()).GetProperty("status").GetString());
        Assert.Equal(1, (await ListAsync("status=Confirmed")).GetProperty("totalCount").GetInt32());
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("VolunteerStatusChanged") && l.Contains(id.ToString()));
    }

    [Fact]
    public async Task An_unknown_status_is_rejected()
    {
        var id = await RegisterAsync("Ushering");
        var response = await _admin.PutAsJsonAsync($"{Admin}/{id}/status", new { status = 9 });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Detail_includes_the_other_team_answer()
    {
        var id = await RegisterAsync("Other");
        var body = await (await _admin.GetAsync($"{Admin}/{id}")).ReadJsonAsync();
        Assert.Equal("Anything", body.GetProperty("otherDepartmentDetails").GetString());
        Assert.Equal("Other", body.GetProperty("departmentName").GetString());
    }

    [Fact]
    public async Task Csv_export_escapes_formulas_respects_filters_and_is_logged()
    {
        await RegisterAsync("Media", f => { f["firstName"] = "=HYPERLINK(\"http://evil\")"; f["city"] = "Ijebu-Ode"; });
        await RegisterAsync("Protocol");

        var response = await _admin.GetAsync($"{Admin}/export.csv?editionId={_edition.Id}&departmentId={_edition.Team("Media")}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith(".csv", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(Encoding.UTF8.Preamble.ToArray(), bytes[..3]);   // BOM, for Excel
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("First name,Last name,Gender,Email,WhatsApp number,Team", lines[0]);
        Assert.Equal(2, lines.Length);                                // header + the one Media volunteer
        Assert.StartsWith("\"'=HYPERLINK(", lines[1]);                 // shown as text, never run as a formula
        Assert.Contains("Ijebu-Ode", lines[1]);                       // a hyphen inside text is untouched

        Assert.Contains(api.AdminActions.Lines, l => l.Contains("VolunteersExported") && l.Contains(_edition.Id.ToString()));
    }

    [Fact]
    public async Task Missing_edition_id_is_400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync(Admin)).StatusCode);
    }
}

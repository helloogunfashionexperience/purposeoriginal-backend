using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Auth;

/// <summary>The keys that sign session cookies live in the database, so a restart or a second copy of the API keeps staff signed in.</summary>
[Collection(ApiCollection.Name)]
public class SessionKeysTests(ApiFactory api)
{
    [Fact]
    public async Task A_session_from_one_copy_of_the_api_works_on_a_freshly_started_copy()
    {
        api.Clock.Reset();
        var email = await api.CreateStaffAsync();
        var options = new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false };

        var login = await api.CreateClient(options).PostAsJsonAsync("/api/auth/login", new { email, password = ApiFactory.StaffPassword });
        login.EnsureSuccessStatusCode();
        var cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("po_session=")).Split(';')[0];

        await api.WithDbAsync(async db => Assert.True(await db.DataProtectionKeys.AnyAsync()));

        // A second app instance: new service provider, nothing shared in memory with the first, same database.
        await using var restarted = api.WithWebHostBuilder(_ => { });
        var client = restarted.CreateClient(options);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Add("Cookie", cookie);

        var me = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }
}

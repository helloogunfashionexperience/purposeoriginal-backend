using System.Net;
using System.Net.Http.Json;
using PurposeOriginal.Api.Domain.Users;
using PurposeOriginal.Api.Features.Auth;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Auth;

[Collection(ApiCollection.Name)]
public class AuthTests(ApiFactory api)
{
    private const string AdminEndpoint = "/api/admin/ofe/editions";

    [Fact]
    public async Task Wrong_password_and_unknown_email_get_the_same_generic_401()
    {
        var email = await api.CreateStaffAsync();
        var browser = api.CreateBrowser();

        var wrongPassword = await browser.PostAsJsonAsync("/api/auth/login", new { email, password = "not-the-password" });
        var unknownEmail = await browser.PostAsJsonAsync("/api/auth/login", new { email = "nobody@test.local", password = "whatever-123" });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(AuthService.InvalidCredentials, (await wrongPassword.ReadJsonAsync()).GetProperty("title").GetString());
        Assert.Equal(AuthService.InvalidCredentials, (await unknownEmail.ReadJsonAsync()).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        var email = await api.CreateStaffAsync();
        var browser = api.CreateBrowser();

        for (var i = 0; i < 5; i++)
            await browser.PostAsJsonAsync("/api/auth/login", new { email, password = "wrong-password-x" });

        var correct = await browser.PostAsJsonAsync("/api/auth/login", new { email, password = ApiFactory.StaffPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
    }

    [Fact]
    public async Task Login_is_case_insensitive_on_email_and_returns_the_user()
    {
        var email = await api.CreateStaffAsync(Roles.Admin);
        var browser = api.CreateBrowser();

        var response = await browser.PostAsJsonAsync("/api/auth/login", new { email = email.ToUpperInvariant(), password = ApiFactory.StaffPassword });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.ReadJsonAsync();
        Assert.Equal(email, json.GetProperty("email").GetString());
        Assert.Equal(Roles.Admin, json.GetProperty("roles")[0].GetString());
        Assert.False(json.GetProperty("mustChangePassword").GetBoolean());
    }

    [Fact]
    public async Task Admin_endpoint_without_a_session_returns_401()
    {
        var response = await api.CreateBrowser().GetAsync(AdminEndpoint);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Seeded_super_admin_must_change_the_temporary_password_first()
    {
        var browser = api.CreateBrowser();
        var login = await browser.PostAsJsonAsync("/api/auth/login",
            new { email = ApiFactory.SeedAdminEmail, password = ApiFactory.SeedAdminPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True((await login.ReadJsonAsync()).GetProperty("mustChangePassword").GetBoolean());

        var blocked = await browser.GetAsync(AdminEndpoint);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("password_change_required", (await blocked.ReadJsonAsync()).GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/auth/me")).StatusCode);

        var change = await browser.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = ApiFactory.SeedAdminPassword, newPassword = "a-brand-new-long-password" });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(AdminEndpoint)).StatusCode);
        var me = await (await browser.GetAsync("/api/auth/me")).ReadJsonAsync();
        Assert.False(me.GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(Roles.SuperAdmin, me.GetProperty("roles")[0].GetString());
    }

    [Fact]
    public async Task Change_password_rejects_a_wrong_current_password_and_a_short_new_one()
    {
        var browser = await api.CreateSignedInBrowserAsync();

        var wrongCurrent = await browser.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = "not-my-password", newPassword = "another-long-password" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrent.StatusCode);
        Assert.NotEmpty(await wrongCurrent.FieldErrorsAsync("currentPassword"));

        var tooShort = await browser.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = ApiFactory.StaffPassword, newPassword = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
    }

    [Fact]
    public async Task A_deactivated_user_cannot_sign_in()
    {
        var email = await api.CreateStaffAsync(isActive: false);
        var response = await api.CreateBrowser().PostAsJsonAsync("/api/auth/login", new { email, password = ApiFactory.StaffPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var browser = await api.CreateSignedInBrowserAsync();
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(AdminEndpoint)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsync("/api/auth/logout", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync(AdminEndpoint)).StatusCode);
    }

    [Fact]
    public async Task Session_cookie_is_httponly_secure_and_samesite_strict()
    {
        var email = await api.CreateStaffAsync();
        var response = await api.CreateBrowser().PostAsJsonAsync("/api/auth/login", new { email, password = ApiFactory.StaffPassword });

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("po_session=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Health_check_is_public()
    {
        var response = await api.CreateBrowser().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Admin_endpoints_are_only_in_the_admin_api_document()
    {
        var browser = api.CreateBrowser();
        var publicDoc = await browser.GetStringAsync("/openapi/public.json");
        var adminDoc = await browser.GetStringAsync("/openapi/admin.json");

        Assert.DoesNotContain("/api/admin/", publicDoc);
        Assert.DoesNotContain("/api/auth/", publicDoc);
        Assert.Contains("/api/ofe/current", publicDoc);
        Assert.Contains("/api/admin/ofe/editions", adminDoc);
        Assert.Contains("/api/auth/login", adminDoc);
    }
}

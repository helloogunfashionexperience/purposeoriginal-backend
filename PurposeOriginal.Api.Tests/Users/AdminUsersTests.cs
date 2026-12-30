using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Domain.Users;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Users;

[Collection(ApiCollection.Name)]
public class AdminUsersTests(ApiFactory api) : IAsyncLifetime
{
    private const string Users = "/api/admin/users";
    private const string TempPassword = "temporary-password-123";
    private HttpClient _super = null!;
    private Guid _superId;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _super = await api.CreateSignedInBrowserAsync(Roles.SuperAdmin);
        _superId = (await (await _super.GetAsync("/api/auth/me")).ReadJsonAsync()).GetProperty("id").GetGuid();
    }

    public ValueTask DisposeAsync() { api.Clock.Reset(); return ValueTask.CompletedTask; }

    private Task<Guid> IdOfAsync(string email) =>
        api.QueryAsync(db => db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync());

    private async Task<HttpClient> SignInAsync(string email, string password = ApiFactory.StaffPassword)
    {
        var browser = api.CreateBrowser();
        var response = await browser.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return browser;
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        api.CreateBrowser().PostAsJsonAsync("/api/auth/login", new { email, password });

    /// <summary>Sessions are re-checked against the database once a minute.</summary>
    private void WaitForSessionCheck() => api.Clock.Set(api.Clock.GetUtcNow().AddMinutes(2));

    private static object Create(string email, string role = Roles.Admin, string password = TempPassword) =>
        new { firstName = "Kemi", lastName = "Bello", email, role, temporaryPassword = password };

    [Fact]
    public async Task Only_a_super_admin_can_manage_users()
    {
        var admin = await api.CreateSignedInBrowserAsync(Roles.Admin);

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(Users)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(Users, Create($"x-{Guid.NewGuid():N}@test.local"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateBrowser().GetAsync(Users)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _super.GetAsync(Users)).StatusCode);
    }

    [Fact]
    public async Task A_new_staff_member_signs_in_with_the_temporary_password_and_must_change_it()
    {
        var email = $"kemi-{Guid.NewGuid():N}@test.local";

        var created = await _super.PostAsJsonAsync(Users, Create(email));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.ReadJsonAsync();
        Assert.Equal("Admin", body.GetProperty("role").GetString());
        Assert.True(body.GetProperty("mustChangePassword").GetBoolean());
        Assert.True(body.GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("lastLoginAt").ValueKind);
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("UserCreated") && l.Contains(body.GetProperty("id").GetString()!));
        Assert.DoesNotContain(api.AdminActions.Lines, l => l.Contains(TempPassword));

        var kemi = await SignInAsync(email, TempPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await kemi.GetAsync("/api/admin/ofe/editions")).StatusCode);

        var listed = (await (await _super.GetAsync(Users)).ReadJsonAsync()).EnumerateArray()
            .Single(u => u.GetProperty("email").GetString() == email);
        Assert.NotEqual(JsonValueKind.Null, listed.GetProperty("lastLoginAt").ValueKind);
    }

    [Fact]
    public async Task Creating_checks_the_email_role_and_password()
    {
        var email = $"dup-{Guid.NewGuid():N}@test.local";
        Assert.Equal(HttpStatusCode.Created, (await _super.PostAsJsonAsync(Users, Create(email))).StatusCode);

        var duplicate = await _super.PostAsJsonAsync(Users, Create(email.ToUpperInvariant()));
        var badRole = await _super.PostAsJsonAsync(Users, Create($"r-{Guid.NewGuid():N}@test.local", role: "Owner"));
        var shortPassword = await _super.PostAsJsonAsync(Users, Create($"p-{Guid.NewGuid():N}@test.local", password: "short"));

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
        Assert.NotEmpty(await badRole.FieldErrorsAsync("role"));
        Assert.Equal(HttpStatusCode.BadRequest, shortPassword.StatusCode);
        Assert.NotEmpty(await shortPassword.FieldErrorsAsync("temporaryPassword"));
    }

    [Fact]
    public async Task Changing_a_role_signs_the_person_out_and_their_next_sign_in_has_the_new_role()
    {
        var email = await api.CreateStaffAsync(Roles.Admin);
        var id = await IdOfAsync(email);
        var session = await SignInAsync(email);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.GetAsync(Users)).StatusCode);

        var updated = await _super.PutAsJsonAsync($"{Users}/{id}", new { firstName = "Tunde", lastName = "Ade", role = Roles.SuperAdmin });

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var body = await updated.ReadJsonAsync();
        Assert.Equal("SuperAdmin", body.GetProperty("role").GetString());
        Assert.Equal("Tunde", body.GetProperty("firstName").GetString());
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("UserRoleChanged") && l.Contains(id.ToString()));

        WaitForSessionCheck();
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await SignInAsync(email)).GetAsync(Users)).StatusCode);
    }

    [Fact]
    public async Task A_name_change_alone_keeps_the_session()
    {
        var email = await api.CreateStaffAsync(Roles.Admin);
        var session = await SignInAsync(email);

        await _super.PutAsJsonAsync($"{Users}/{await IdOfAsync(email)}", new { firstName = "New", lastName = "Name", role = Roles.Admin });

        WaitForSessionCheck();
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Deactivating_ends_sessions_and_blocks_sign_in_until_reactivated()
    {
        var email = await api.CreateStaffAsync(Roles.Admin);
        var id = await IdOfAsync(email);
        var session = await SignInAsync(email);

        var deactivated = await _super.PostAsync($"{Users}/{id}/deactivate", null);

        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await deactivated.ReadJsonAsync()).GetProperty("isActive").GetBoolean());
        WaitForSessionCheck();
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, ApiFactory.StaffPassword)).StatusCode);
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("UserDeactivated") && l.Contains(id.ToString()));

        Assert.Equal(HttpStatusCode.OK, (await _super.PostAsync($"{Users}/{id}/reactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, ApiFactory.StaffPassword)).StatusCode);
    }

    [Fact]
    public async Task Nobody_can_deactivate_or_reset_their_own_account_here()
    {
        var deactivate = await _super.PostAsync($"{Users}/{_superId}/deactivate", null);
        var reset = await _super.PostAsJsonAsync($"{Users}/{_superId}/reset-password", new { temporaryPassword = TempPassword });

        Assert.Equal(HttpStatusCode.Conflict, deactivate.StatusCode);
        Assert.Equal("own_account", (await deactivate.ReadJsonAsync()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, reset.StatusCode);
    }

    [Fact]
    public async Task The_last_active_super_admin_cannot_be_demoted()
    {
        // Make this test's Super admin the only active one, then put everyone back.
        var others = await api.QueryAsync(db => db.Users
            .Where(u => u.Id != _superId && u.IsActive &&
                db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.SuperAdmin)))
            .Select(u => u.Id).ToListAsync());
        await api.WithDbAsync(db => db.Users.Where(u => others.Contains(u.Id)).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));
        try
        {
            var demote = await _super.PutAsJsonAsync($"{Users}/{_superId}", new { firstName = "Only", lastName = "One", role = Roles.Admin });

            Assert.Equal(HttpStatusCode.Conflict, demote.StatusCode);
            Assert.Equal("last_super_admin", (await demote.ReadJsonAsync()).GetProperty("code").GetString());
            Assert.Equal("SuperAdmin", (await (await _super.GetAsync($"{Users}/{_superId}")).ReadJsonAsync()).GetProperty("role").GetString());
        }
        finally
        {
            await api.WithDbAsync(db => db.Users.Where(u => others.Contains(u.Id)).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, true)));
        }

        // With another Super admin around, one of them can step down.
        var second = await IdOfAsync(await api.CreateStaffAsync(Roles.SuperAdmin));
        var stepDown = await _super.PutAsJsonAsync($"{Users}/{second}", new { firstName = "Former", lastName = "Super", role = Roles.Admin });
        Assert.Equal(HttpStatusCode.OK, stepDown.StatusCode);
    }

    [Fact]
    public async Task A_password_reset_unlocks_the_account_and_forces_a_change()
    {
        var email = await api.CreateStaffAsync(Roles.Admin);
        var id = await IdOfAsync(email);
        for (var i = 0; i < 5; i++) await LoginAsync(email, "wrong-password-123");
        Assert.True((await (await _super.GetAsync($"{Users}/{id}")).ReadJsonAsync()).GetProperty("isLockedOut").GetBoolean());

        var reset = await _super.PostAsJsonAsync($"{Users}/{id}/reset-password", new { temporaryPassword = TempPassword });

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        var body = await reset.ReadJsonAsync();
        Assert.False(body.GetProperty("isLockedOut").GetBoolean());
        Assert.True(body.GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, ApiFactory.StaffPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, TempPassword)).StatusCode);
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("UserPasswordReset") && l.Contains(id.ToString()));

        var tooShort = await _super.PostAsJsonAsync($"{Users}/{id}/reset-password", new { temporaryPassword = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
    }

    [Fact]
    public async Task Unknown_users_are_404()
    {
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await _super.GetAsync($"{Users}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _super.PostAsync($"{Users}/{id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _super.PostAsync($"{Users}/{id}/reactivate", null)).StatusCode);
    }
}

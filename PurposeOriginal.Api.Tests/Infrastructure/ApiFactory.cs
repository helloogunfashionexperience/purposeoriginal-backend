using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Users;
using PurposeOriginal.Api.Infrastructure.Email;
using PurposeOriginal.Api.Infrastructure.Payments;
using Testcontainers.PostgreSql;

namespace PurposeOriginal.Api.Tests.Infrastructure;

/// <summary>
/// The real API against a throwaway PostgreSQL in Docker. One per test collection; tests use unique data
/// (slugs, emails) instead of resetting the database.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SeedAdminEmail = "superadmin@test.local";
    public const string SeedAdminPassword = "seeded-temporary-password";
    public const string StaffPassword = "staff-password-1234";

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public TestClock Clock { get; } = new();
    public TestEmailSender Email { get; } = new();
    public FakePaystack Paystack { get; } = new();

    public const string PaystackSecretKey = "sk_test_purpose_original";
    public const string PaystackSigningSecret = "whsec_purpose_original_test";
    public const string ConfirmationPageBaseUrl = "https://ofe.test/tickets";
    public TestLogs AdminActions { get; } = new("AdminAction");

    /// <summary>Uploaded files for this test run; deleted with the factory.</summary>
    public string UploadsPath { get; } = Path.Combine(Path.GetTempPath(), $"po-tests-uploads-{Guid.NewGuid():N}");

    /// <summary>Public images (logos, photos, gallery) for this test run, served at /media; deleted with the factory.</summary>
    public string PublicMediaPath { get; } = Path.Combine(Path.GetTempPath(), $"po-tests-media-{Guid.NewGuid():N}");

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();
        _ = Services;   // start the app now: runs migrations and the seed once
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _db.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Seed:AdminEmail", SeedAdminEmail);
        builder.UseSetting("Seed:AdminPassword", SeedAdminPassword);
        builder.UseSetting("Seed:SampleData", "false");
        builder.UseSetting("Turnstile:Enabled", "false");
        builder.UseSetting("OpenApi:Enabled", "true");
        builder.UseSetting("RateLimits:LoginPerMinute", "100000");
        builder.UseSetting("RateLimits:PublicFormPerMinute", "100000");
        builder.UseSetting("RateLimits:PerEmailPer10Minutes", "100000");
        builder.UseSetting("Jobs:Enabled", "false");   // tests run the email processor and cleanup directly
        builder.UseSetting("Storage:Provider", "Local");
        builder.UseSetting("Storage:Local:RootPath", UploadsPath);
        builder.UseSetting("Storage:Public:LocalRootPath", PublicMediaPath);
        builder.UseSetting("Paystack:SecretKey", PaystackSecretKey);
        builder.UseSetting("Paystack:WebhookSigningSecret", PaystackSigningSecret);
        builder.UseSetting("Tickets:ConfirmationPageBaseUrl", ConfirmationPageBaseUrl);

        builder.ConfigureLogging(logging => logging.AddProvider(AdminActions));

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IEmailSender>(Email);
            services.RemoveAll<IPaystackClient>();
            services.AddSingleton<IPaystackClient>(Paystack);
        });
    }

    /// <summary>A client with its own cookie jar (its own session). HTTPS because the session cookie is Secure.</summary>
    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false,
    });

    /// <summary>Creates a staff account directly (the Users &amp; roles endpoints come in milestone 5).</summary>
    public async Task<string> CreateStaffAsync(string role = Roles.Admin, bool mustChangePassword = false, bool isActive = true)
    {
        await using var scope = Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var email = $"staff-{Guid.NewGuid():N}@test.local";
        var user = new User
        {
            UserName = email, Email = email, EmailConfirmed = true,
            FirstName = "Test", LastName = role,
            MustChangePassword = mustChangePassword, IsActive = isActive,
        };
        var created = await users.CreateAsync(user, StaffPassword);
        if (!created.Succeeded) throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, role);
        return email;
    }

    /// <summary>A signed-in browser for a new staff account.</summary>
    public async Task<HttpClient> CreateSignedInBrowserAsync(string role = Roles.Admin)
    {
        var email = await CreateStaffAsync(role);
        var browser = CreateBrowser();
        var response = await browser.PostAsJsonAsync("/api/auth/login", new { email, password = StaffPassword });
        response.EnsureSuccessStatusCode();
        return browser;
    }

    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
        if (Directory.Exists(UploadsPath)) Directory.Delete(UploadsPath, recursive: true);
        if (Directory.Exists(PublicMediaPath)) Directory.Delete(PublicMediaPath, recursive: true);
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}

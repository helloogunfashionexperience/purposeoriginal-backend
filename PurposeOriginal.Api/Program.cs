using System.Net;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Data.Seed;
using PurposeOriginal.Api.Domain.Users;
using PurposeOriginal.Api.Features.Auth;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Emails;
using PurposeOriginal.Api.Features.Ofe.Content;
using PurposeOriginal.Api.Features.Ofe.Events;
using PurposeOriginal.Api.Features.Ofe.Models;
using PurposeOriginal.Api.Features.Ofe.Tickets;
using PurposeOriginal.Api.Features.Partners;
using PurposeOriginal.Api.Features.Payments;
using PurposeOriginal.Api.Features.Ofe.Volunteers;
using PurposeOriginal.Api.Features.Subscribers;
using PurposeOriginal.Api.Features.Users;
using PurposeOriginal.Api.Infrastructure.Abuse;
using PurposeOriginal.Api.Infrastructure.Auth;
using PurposeOriginal.Api.Infrastructure.Common;
using PurposeOriginal.Api.Infrastructure.Email;
using PurposeOriginal.Api.Infrastructure.Jobs;
using PurposeOriginal.Api.Infrastructure.Payments;
using PurposeOriginal.Api.Infrastructure.Storage;
using PurposeOriginal.Api.Options;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ---------- Settings ----------
builder.Services.Configure<SeedOptions>(config.GetSection(SeedOptions.Section));
builder.Services.Configure<TurnstileOptions>(config.GetSection(TurnstileOptions.Section));
builder.Services.Configure<StorageOptions>(config.GetSection(StorageOptions.Section));
builder.Services.Configure<PaystackOptions>(config.GetSection(PaystackOptions.Section));
builder.Services.Configure<TicketOptions>(config.GetSection(TicketOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);

// ---------- Database ----------
var connectionString = config.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default is not set.");
builder.Services.AddDbContext<AppDbContext>(o => o
    .UseNpgsql(connectionString)
    .UseSnakeCaseNamingConvention());

// ---------- Accounts (ASP.NET Identity, our own endpoints; no MapIdentityApi, which exposes a public /register) ----------
builder.Services
    .AddIdentity<User, Role>(o =>
    {
        o.Password.RequiredLength = 12;          // length over complexity rules
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequiredUniqueChars = 4;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
        o.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "po_session";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;   // dashboard and API must be on the same site (e.g. admin. and api. subdomains)
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = false;
    // An API answers 401/403; it never redirects to a login page.
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});

// Sessions end within a minute of a password change, role change or deactivation (each rotates the security stamp).
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

// The keys that sign the session cookie live in the database, not inside the container: otherwise every redeploy
// would sign all staff out, and a second copy of the API couldn't read the first one's cookies.
// A fixed application name keeps keys shared whatever folder the app runs from.
builder.Services.AddDataProtection()
    .SetApplicationName("purposeoriginal-api")
    .PersistKeysToDbContext<AppDbContext>();

builder.Services.AddAuthorization(AuthPolicies.Configure);
builder.Services.AddSingleton<IAuthorizationHandler, PasswordChangedHandler>();
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAuthorizationResultHandler>();

// ---------- API ----------
builder.Services
    .AddControllers(o =>
        // Validation errors use the JSON names (firstName, not FirstName), matching the services' own field errors.
        o.ModelMetadataDetailsProviders.Add(new Microsoft.AspNetCore.Mvc.ModelBinding.Metadata.SystemTextJsonValidationMetadataProvider()))
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();

// Two API documents: Public (for the public site) and Admin (dashboard: /api/admin/... plus /api/auth/...).
static bool IsAdminApi(string? path) =>
    path is not null && (path.StartsWith("api/admin", StringComparison.OrdinalIgnoreCase)
                         || path.StartsWith("api/auth", StringComparison.OrdinalIgnoreCase));
builder.Services.AddOpenApi("public", o => o.ShouldInclude = d => !IsAdminApi(d.RelativePath));
builder.Services.AddOpenApi("admin", o => o.ShouldInclude = d => IsAdminApi(d.RelativePath));

// ---------- Abuse protection ----------
builder.Services.AddRateLimiter(o => RateLimitPolicies.Configure(o, config));
builder.Services.AddHttpClient<IHumanCheck, TurnstileHumanCheck>(c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<EmailRateLimiter>();

// Real visitor IPs behind the host's proxy, so rate limits apply per visitor.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var ip in config.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
        o.KnownProxies.Add(IPAddress.Parse(ip));
});

// The public site and the admin dashboard; credentials allowed so the session cookie is sent.
var corsOrigins = config.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(corsOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

// ---------- Feature services ----------
builder.Services.AddScoped<IAdminActionLog, AdminActionLog>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<EventService>();
builder.Services.AddScoped<DepartmentService>();
builder.Services.AddScoped<VolunteerService>();
builder.Services.AddScoped<SubscriberService>();
builder.Services.AddScoped<FileUploadService>();
builder.Services.AddScoped<CastingService>();
builder.Services.AddScoped<ModelApplicationService>();
builder.Services.AddScoped<TicketIssuer>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<TicketOrderService>();
builder.Services.AddScoped<TicketTypeService>();
builder.Services.AddScoped<AdminTicketOrderService>();
builder.Services.AddScoped<CheckInService>();
builder.Services.AddScoped<AdminEmailService>();
builder.Services.AddScoped<AdminMailingListService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<PublicImageService>();
builder.Services.AddScoped<EditionContentService>();
builder.Services.AddScoped<AnnouncementService>();
builder.Services.AddScoped<GalleryService>();
builder.Services.AddScoped<PartnerEnquiryService>();

// ---------- Payments ----------
builder.Services.AddHttpClient<IPaystackClient, PaystackClient>(c => c.Timeout = TimeSpan.FromSeconds(20));

// ---------- File storage ----------
// Local disk in development and tests; a private Cloudflare R2 bucket everywhere else.
var storage = config.GetSection(StorageOptions.Section).Get<StorageOptions>() ?? new StorageOptions();
if (storage.IsLocal)
{
    if (builder.Environment.IsProduction())
        throw new InvalidOperationException("Storage:Provider Local is for development and tests only; use R2 in production.");
    builder.Services.AddSingleton<LocalDiskFileStorage>();
    builder.Services.AddSingleton<IFileStorage>(sp => sp.GetRequiredService<LocalDiskFileStorage>());
    builder.Services.AddSingleton<LocalPublicFileStorage>();
    builder.Services.AddSingleton<IPublicFileStorage>(sp => sp.GetRequiredService<LocalPublicFileStorage>());
}
else
{
    // Fail at startup, not on the first upload.
    if (builder.Environment.IsProduction() && !storage.R2.IsConfigured)
        throw new InvalidOperationException("Storage:R2:AccountId, AccessKeyId, SecretAccessKey and Bucket must be set in production.");
    if (builder.Environment.IsProduction() && !storage.Public.IsConfiguredFor(storage.R2))
        throw new InvalidOperationException("Storage:Public:Bucket and Storage:Public:BaseUrl must be set in production (public images).");
    builder.Services.AddSingleton<IFileStorage, R2FileStorage>();
    builder.Services.AddSingleton<IPublicFileStorage, R2PublicFileStorage>();
}

// ---------- Email queue ----------
// No provider is chosen yet (needed before the model call opens). Development logs emails instead of sending them.
// Without a sender the jobs don't run and queued emails stay Pending: never marked Sent by a logger.
builder.Services.AddScoped<EmailQueue>();
builder.Services.AddScoped<OutboundEmailProcessor>();
if (builder.Environment.IsDevelopment())
    builder.Services.AddSingleton<IEmailSender, LoggingEmailSender>();
var hasEmailSender = builder.Services.Any(d => d.ServiceType == typeof(IEmailSender));
if (hasEmailSender && config.GetValue("Jobs:Enabled", true))
{
    builder.Services.AddHostedService<SendOutboundEmailsJob>();
    builder.Services.AddHostedService<DeleteOldSentEmailsJob>();
}
if (config.GetValue("Jobs:Enabled", true))
{
    builder.Services.AddHostedService<CleanupPendingFilesJob>();
    builder.Services.AddHostedService<ExpireReservationsJob>();
}

var app = builder.Build();

if (!hasEmailSender)
    app.Logger.LogWarning("No email provider is configured: queued emails stay Pending until one is connected.");
if (!app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PaystackOptions>>().Value.IsConfigured)
    app.Logger.LogWarning("Paystack:SecretKey is not set: paid tickets can't be sold (free ones still work).");

// ---------- Pipeline ----------
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
    app.UseHsts();
app.UseHttpsRedirection();

// Development and tests: public images from the local folder (production serves them from the public bucket).
if (storage.IsLocal)
{
    var media = app.Services.GetRequiredService<LocalPublicFileStorage>().Root;
    Directory.CreateDirectory(media);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(media),
        RequestPath = LocalPublicFileStorage.RequestPath,
    });
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();
if (storage.IsLocal)
    app.MapGet(LocalDiskFileStorage.LinkPath, (string? token, LocalDiskFileStorage files) => files.Serve(token))
        .AllowAnonymous()
        .ExcludeFromDescription();

if (config.GetValue("OpenApi:Enabled", app.Environment.IsDevelopment()))
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference("/scalar", o => o
        .WithTitle("Purpose Original API")
        .AddDocument("public", "Public API", isDefault: true)
        .AddDocument("admin", "Admin API"))
        .AllowAnonymous();
}

// ---------- Database setup ----------
await using (var scope = app.Services.CreateAsyncScope())
{
    var services = scope.ServiceProvider;
    if (config.GetValue("Database:MigrateOnStartup", app.Environment.IsDevelopment()))
        await services.GetRequiredService<AppDbContext>().Database.MigrateAsync();

    await IdentitySeed.RunAsync(services);

    if (config.GetValue<bool>("Seed:SampleData"))
        await OfeSeed.RunAsync(services.GetRequiredService<AppDbContext>());
}

app.Run();

/// <summary>Exposed for WebApplicationFactory in the tests.</summary>
public partial class Program;

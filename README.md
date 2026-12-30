# Purpose Original backend

The API behind Purpose Original. Phase 1 launches OFE (Ogun Fashion Experience), Purpose Original's events side: editions, volunteers, model casting and tickets, plus the Purpose Original admin dashboard with OFE as one section.

ASP.NET Core (.NET 10, controllers), PostgreSQL with EF Core, ASP.NET Identity (our own endpoints), Docker-ready.

## Run it locally

Prerequisites: .NET 10 SDK and Docker Desktop.

```bash
# 1. Start PostgreSQL
docker compose up -d db

# 2. Set the first Super admin (stored outside the repo, in user-secrets)
dotnet user-secrets --project PurposeOriginal.Api set "Seed:AdminEmail" "you@example.com"
dotnet user-secrets --project PurposeOriginal.Api set "Seed:AdminPassword" "a-temporary-password"

# 3. Run the API (HTTPS, because the session cookie is Secure)
dotnet run --project PurposeOriginal.Api --launch-profile https
```

In Development, the API migrates the database, creates the roles and the first Super admin, and adds a sample Draft edition (OFE 2027 with placeholder dates).

- API docs (Scalar): https://localhost:7230/scalar. It has two documents: **Public API** (for the public site) and **Admin API** (dashboard, `/api/admin/...` and `/api/auth/...`).
- Sample requests for every endpoint: [PurposeOriginal.Api/PurposeOriginal.Api.http](PurposeOriginal.Api/PurposeOriginal.Api.http).
- The first sign-in with the seeded password must be followed by `POST /api/auth/change-password`. Until then, admin endpoints return 403 with `"code": "password_change_required"`.

**Dashboard development.** The session cookie is `SameSite=Strict` and `Secure`. Run the dashboard dev server with a proxy to the API (for example Vite's `server.proxy`), so the browser sees one site.

## Tests

```bash
dotnet test
```

Integration tests start a throwaway PostgreSQL in Docker (Testcontainers), so Docker must be running. Tests use xUnit v3 on Microsoft.Testing.Platform; `global.json` opts `dotnet test` into it.

## Database migrations

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project PurposeOriginal.Api --output-dir Data/Migrations
```

Development applies migrations on startup. Production does not (`Database:MigrateOnStartup` is false). The deploy runs a migration bundle first:

```bash
dotnet ef migrations bundle --project PurposeOriginal.Api -o efbundle
./efbundle --connection "<production connection string>"
```

## Settings

In development, use user-secrets. In production, use environment variables (`__` separates levels).

| Setting | Purpose |
| --- | --- |
| `ConnectionStrings__Default` | PostgreSQL connection string |
| `Seed__AdminEmail`, `Seed__AdminPassword` | Creates the first Super admin if none exists (must change password on first sign-in) |
| `Seed__ResetAdminPassword` | `true` for one restart resets that account's password to `Seed__AdminPassword`. Recovery route while there is no "forgot password" email; turn it off again |
| `Seed__SampleData` | Adds a sample Draft edition with its five volunteer teams switched on (placeholder WhatsApp links). Development only |
| `Cors__Origins__0`, `__1`, … | Public site and admin dashboard origins (credentials allowed) |
| `ForwardedHeaders__KnownProxies__0`, … | IP of the host's reverse proxy, so rate limits see real visitor IPs |
| `Turnstile__Enabled`, `Turnstile__SecretKey` | Cloudflare Turnstile on public forms. Must be on in production |
| `RateLimits__LoginPerMinute`, `RateLimits__PublicFormPerMinute` | Per-IP limits (defaults 10 and 20) |
| `RateLimits__PerEmailPer10Minutes` | Per-email limit on public forms (default 5), on top of the per-IP limit |
| `Jobs__Enabled` | Background jobs: email sending and old-email cleanup (only when an email sender exists), and the hourly cleanup of unused uploads. On by default |
| `Storage__Provider` | `R2` (default) or `Local`. `Local` keeps files in a folder and is refused in Production |
| `Storage__R2__AccountId`, `__AccessKeyId`, `__SecretAccessKey`, `__Bucket` | Cloudflare R2 bucket for uploads (private). Required in Production; the API won't start without them |
| `Storage__Local__RootPath` | Folder for `Local` (default `App_Data/uploads`, ignored by git) |
| `Storage__ViewLinkMinutes` | How long staff links to photos and videos work (default 15) |
| `Database__MigrateOnStartup` | Apply migrations at startup (Development only by default) |
| `OpenApi__Enabled` | Serve `/openapi/*.json` and `/scalar` (Development and staging) |

Later milestones add `Paystack__*`, `Tickets__HoldMinutes` and the email provider settings.

## House rules

`PurposeOriginal.Api.Tests/ArchitectureTests.cs` enforces these on every build, in CI too:

1. **Locked unless marked public.** The fallback policy requires a signed-in user with a staff role and no pending password change. Public endpoints opt out with `[AllowAnonymous]`, and each one must be on the approved list in the test. A forgotten attribute shows up as a 401, not an open admin endpoint.
2. **Admin controllers live in their feature, under `/api/admin/{section}/...`.** They are named `Admin…Controller` and inherit `AdminControllerBase`.
3. **Entities never cross the API boundary.** Controllers take and return DTOs only. Map explicitly with `ToResponse()` next to the response record; no AutoMapper.
4. **Controllers don't touch the database.** Only services take `AppDbContext`.

**DTOs.** One file per feature (`Features/.../Dtos/XxxDtos.cs`), `sealed record`s named after the action:

- `Create…Request` / `Update…Request` / `…Response`, or action names like `RegisterVolunteerRequest`.
- Requests use `required` init properties.
- JSON uses string enums, ISO 8601 dates (UTC out; any offset in), and money in kobo.
- Errors are ProblemDetails, with per-field validation errors under `errors` (keyed by the JSON field name, e.g. `firstName`).
- A 403 from a public form carries a `code`: `form_not_open` (with `state`, `opensAt`, `closesAt`) or `human_check_failed`. Admin endpoints return `password_change_required` while a temporary password is in use.

## Project layout

```
PurposeOriginal.Api/
  Domain/          entities and enums (Users, Ofe/Events, ...)
  Data/            AppDbContext, entity configurations, migrations, seeds
  Features/        one folder per feature, public and admin endpoints together
    Common/        AdminControllerBase, ServiceResult
    Auth/          /api/auth: login, logout, me, change-password
    Ofe/Events/    /api/ofe (public) and /api/admin/ofe/editions
    Ofe/Volunteers/ /api/ofe/{slug}/volunteers, /api/admin/ofe/departments, /api/admin/ofe/volunteers
    Subscribers/   /api/subscribers (mailing list: subscribe, unsubscribe)
    Locations/     /api/locations/states
  Infrastructure/  auth policies, rate limits, Turnstile, admin action log, email queue, jobs, reference lists
  Options/         typed settings
PurposeOriginal.Api.Tests/
  ArchitectureTests.cs, Unit/, Auth/, Ofe/, Subscribers/, Emails/, Locations/
```

## Accounts and sessions

- There is one Purpose Original sign-in. Phase 1 has staff accounts only, with no public register endpoint. The roles are `SuperAdmin` and `Admin`.
- The session is an HttpOnly, Secure, SameSite=Strict cookie (`po_session`) that lasts 8 hours. The dashboard and API must be on the same site (for example `admin.` and `api.` subdomains of one domain).
- 5 wrong passwords lock an account for 15 minutes. Every failure says "Email or password is incorrect."
- A password change ends other sessions within a minute.
- The keys that sign the session cookie are stored in the database (`data_protection_keys`), so restarts, redeploys and extra copies of the API keep staff signed in. Run the migrations before starting a new version: production doesn't migrate at startup, and without the table sessions break.
- Important admin actions are written to the logs as `AdminAction ...` lines. That is the MVP's audit trail, so keep logs at least 90 days in production.

## Email queue

- Forms that promise an email add an `OutboundEmail` row in the same save as their data (`EmailQueue.Enqueue` never saves on its own), so a failed form never sends anything. Volunteers get no email in the MVP.
- The rendered subject and body are stored on the row, so changing a template later never changes an email already promised.
- `SendOutboundEmailsJob` runs every minute. It takes due rows with `FOR UPDATE SKIP LOCKED`, so two copies of the API never send the same email. After a failure it retries after 1 min, 5 min, 30 min, 2 h and 12 h; the 6th failure marks the row `Failed`.
- `DeleteOldSentEmailsJob` deletes sent rows older than 30 days, because they hold personal data.
- **No provider is connected yet.** In Development, `LoggingEmailSender` writes emails to the log. Anywhere else, without a provider the jobs don't run and emails stay `Pending` (a warning is logged at startup). They are never marked Sent by a logger. A provider must be connected before the model call opens.

## Model uploads

- **One file per request**, through the API (`POST /api/ofe/{slug}/files`), each with a fresh Turnstile token. Uploads are accepted only while the edition's model call is open.
- **Limits:** photos (Polaroid, Headshot, FullBody) are JPG, PNG or HEIC up to 10 MB; the walk video is MP4 or MOV up to 100 MB. The request limit on this endpoint is 110 MB, so the host or proxy in front of the API must accept bodies that large (Cloudflare's free proxy stops at 100 MB).
- **The real type comes from the file's first bytes**, never its name or the browser's content type.
- **Photos are cleaned before storing:** rotated upright, converted to sRGB, all metadata removed (EXIF, including GPS location), and re-encoded (JPEG and HEIC become JPEG at quality 92; PNG stays PNG). At most two photos are processed at once, and images over 12,000 px a side are refused. Videos are type- and size-checked only (the 60-second cap is not enforced).
- **Submit is two-phase.** Checks first (answers and the four files), then one save: the application, the files marked Attached, the mailing-list entry if ticked, and the "Application received" email. A failed submit saves nothing and the files stay Pending, so the applicant fixes the answer and resubmits without uploading again. Submit accepts uploads up to 23 hours old.
- **Cleanup:** `CleanupPendingFilesJob` runs hourly and deletes Pending files older than 24 hours (stored file first, then the row). Attached files are never deleted.
- **Viewing:** staff get links that work for 15 minutes, made fresh on each request. With `Local` storage they point at `/dev-files?token=…` (signed, expiring); with R2 they are presigned R2 links.
- **R2 setup (before the model call opens):** a private bucket and an API token limited to it (Object Read & Write). Not yet tested against a real account.

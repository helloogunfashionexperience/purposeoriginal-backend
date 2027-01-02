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
| `Jobs__Enabled` | Background jobs: email sending and old-email cleanup (only when an email sender exists), the hourly cleanup of unused uploads, and expiring unpaid ticket holds (every minute). On by default |
| `Storage__Provider` | `R2` (default) or `Local`. `Local` keeps files in a folder and is refused in Production |
| `Storage__R2__AccountId`, `__AccessKeyId`, `__SecretAccessKey`, `__Bucket` | Cloudflare R2 bucket for uploads (private). Required in Production; the API won't start without them |
| `Storage__Local__RootPath` | Folder for `Local` (default `App_Data/uploads`, ignored by git) |
| `Storage__ViewLinkMinutes` | How long staff links to photos and videos work (default 15) |
| `Storage__Public__Bucket`, `Storage__Public__BaseUrl` | Second R2 bucket, public, for images anyone may see (covers, people, sponsor logos, updates, gallery), and its public address (custom domain or `r2.dev`). Uses the same R2 account and keys. Required in Production with `R2` |
| `Storage__Public__LocalRootPath` | Folder for public images with `Local` (default `App_Data/public-media`), served at `/media`. Set `Storage__Public__BaseUrl` too if the site reads images from another address |
| `Database__MigrateOnStartup` | Apply migrations at startup (Development only by default) |
| `OpenApi__Enabled` | Serve `/openapi/*.json` and `/scalar` (Development and staging) |
| `Paystack__SecretKey` | Paystack secret key (`sk_test_…` while testing, `sk_live_…` for real sales). Without it, paid tickets return 503; free ones still work |
| `Paystack__WebhookSigningSecret` | Paystack's webhook signing secret (`whsec_…`), for the newer `Paystack-Signature` header. Optional: without it, webhooks are checked with the legacy `x-paystack-signature` header and the secret key |
| `Tickets__ConfirmationPageBaseUrl` | The frontend's confirmation page, e.g. `https://ofe.example/tickets`. Paystack sends buyers back to `{this}/{orderReference}`, and the ticket email links there. Required for paid tickets |
| `Tickets__HoldMinutes` | How long a paid booking holds its places while the buyer pays (default 15) |

The email provider settings come with the provider.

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
    Common/        AdminControllerBase, ServiceResult, PublicImageService
    Auth/          /api/auth: login, logout, me, change-password
    Ofe/Events/    /api/ofe (public) and /api/admin/ofe/editions
    Ofe/Volunteers/ /api/ofe/{slug}/volunteers, /api/admin/ofe/departments, /api/admin/ofe/volunteers
    Ofe/Models/    /api/ofe/{slug}/files, /api/ofe/{slug}/model-applications, /api/admin/ofe/castings, /api/admin/ofe/model-applications
    Ofe/Tickets/   /api/ofe/{slug}/ticket-orders, /api/ticket-orders/{reference}, /api/admin/ofe/ticket-types, ticket-orders, check-in, guest-list.csv
    Ofe/Content/   edition page content (text, cover, programme, people, sponsors), updates, gallery: /api/ofe/editions, /api/ofe/announcements, /api/ofe/{slug}/gallery and /api/admin/ofe/...
    Partners/      /api/partner-enquiries, /api/admin/partner-enquiries
    Payments/      /api/payments/paystack/webhook, PaymentService (records payments, issues tickets)
    Subscribers/   /api/subscribers (subscribe, unsubscribe), /api/admin/mailing-list
    Emails/        /api/admin/emails (failed emails, retry)
    Users/         /api/admin/users (Super admin only)
    Locations/     /api/locations/states
  Infrastructure/  auth policies, rate limits, Turnstile, admin action log, email queue, jobs, reference lists
  Options/         typed settings
PurposeOriginal.Api.Tests/
  ArchitectureTests.cs, Unit/, Auth/, Ofe/, Subscribers/, Emails/, Locations/, Users/, Partners/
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

## Tickets and payments

- **Stock:** places are taken with one atomic update (`allocated + q <= quantity`), so parallel bookings never oversell. "Allocated" counts paid tickets and active holds; "sold" counts paid ones.
- **Free types:** one place per email per type (a unique index enforces it), issued at once with the attendee's name, and the ticket email is queued in the same save. Booking again with the same email returns `alreadyBooked: true` with no reference and sends the ticket email again, so typing someone's email never shows their QR codes.
- **Paid types:** up to the type's maximum per order (VIP 5) and 10 paid tickets per email per edition. The order is `Reserved` for `Tickets__HoldMinutes`, then the API starts a Paystack checkout and returns `authorizationUrl`. Each attempt is its own `Payment` row with its own reference (`PO-…`); the order reference stays the same and is what the confirmation page uses. If Paystack can't start, the order is cancelled, its places are released and the API returns 503.
- **Getting paid:** tickets are issued when the webhook arrives or when the confirmation page loads and Paystack's verify says the payment succeeded, whichever comes first. The order row is locked while a payment is recorded, so each payment issues tickets once. A payment for the wrong amount or currency issues nothing and flags the order.
- **Try again:** `POST /api/ticket-orders/{reference}/pay` checks the last attempt first (409 `already_paid` if it went through), then starts a new one. Earlier attempts are still honoured if they succeed later.
- **Holds ending:** `ExpireReservationsJob` (every minute) expires unpaid holds and puts their places back on sale. Money arriving after that is still honoured: places are added back even if that oversells, and the order is flagged for review. A second successful payment on a paid order is flagged too, so staff can refund it in Paystack.
- **QR codes:** each ticket has a random 32-character token; the confirmation page draws it as a QR code. The ticket email links to the confirmation page rather than embedding QR images.
- **Check-in:** by scanned token or by picking a ticket from the search; each ticket gets in once (one atomic update), and a second scan says when and by whom. `guest-list.csv` lists every issued ticket for printing in case the venue's internet fails. Exports are logged.
- **Paystack setup (before ticket sales open):** set the webhook URL to `https://{api host}/api/payments/paystack/webhook` in the Paystack dashboard (Settings → API Keys & Webhooks), set `Paystack__SecretKey`, `Paystack__WebhookSigningSecret` and `Tickets__ConfirmationPageBaseUrl`, then buy a test ticket with a Paystack test card. Locally, a tunnel (for example `cloudflared tunnel --url https://localhost:7230`) lets Paystack reach the webhook; without one, the confirmation page's verify still marks orders paid.
- **Refunds:** the money is refunded in the Paystack dashboard; then staff record it with `POST /api/admin/ofe/ticket-orders/{id}/refund`. The order becomes `Refunded` (who and when are saved), its tickets become `Void` (the door refuses them) and the places go back on sale. Paid orders only, and not once a ticket has been checked in. A double payment is different: refund the extra payment in Paystack and clear the review flag; the order stays paid.
- **Not decided yet:** who pays the Paystack fee (the amount sent is price × quantity).

## Mailing list

- `GET /api/admin/mailing-list` lists **subscribed** people only (unsubscribed people never appear). Narrow it with `editionId` and `audience`: `Volunteers`, `Models` or `Attendees` (paid, not refunded) are matched by email against those tables; `Everyone` with an edition means anyone who took part in it in any of those ways.
- `export.csv` gives the same audience for a mailing tool. Each export is logged. Sending from the API comes later.

## Failed emails

- `GET /api/admin/emails` lists Failed emails by default (6 failed tries), with the last error but never the message body. `status=Pending` shows what is waiting, which is everything while no provider is connected.
- `POST /api/admin/emails/{id}/retry` puts one Failed email back in the queue with a fresh set of tries; `POST /api/admin/emails/retry-failed` does it for all of them (for example after the provider was down). Both are logged.

## Users and roles

- `/api/admin/users` is for the Super admin only. They can create staff accounts with a temporary password, which the person must change on first sign-in. They can also change a name or role, deactivate, reactivate, and reset a password. A reset sets a new temporary password and clears a lockout.
- Accounts are never deleted, only deactivated, so "checked in by" and "refunded by" keep their names.
- A role change, deactivation or password reset ends that person's sessions within a minute; they sign in again with the new role.
- The last active Super admin can't be demoted or deactivated. Nobody can deactivate or reset their own account here; they use Change password instead. If every Super admin is locked out anyway, `Seed__ResetAdminPassword` is the way back in.

## Edition pages, updates and gallery

- **What an edition page shows** comes with `GET /api/ofe/{slug}` (and `/api/ofe/current`): theme, description, highlights, a video link, the cover image, the programme (by start time), people (speakers, designers, performers, mentors) and sponsors (in the order staff set, with a free-text tier such as "Headline" or "Gold"). Staff edit these under `/api/admin/ofe/editions/{id}/…`, on Draft and Published editions alike. Text is plain; blank lines separate paragraphs.
- **Archive:** `GET /api/ofe/editions` lists Published editions that have ended, newest first, with their number of gallery albums.
- **Updates** (`Announcement` in code): general or about one edition. `publishedAt` null is a draft; a future time schedules it. The public sees an update once its time has passed and, if it's about an edition, once that edition is Published. `GET /api/ofe/announcements?edition={slug}` lists them newest first, with a short excerpt.
- **Gallery:** albums per edition with a category (Runway, Models, Designers, …). Albums start hidden, so staff can upload first, then publish. The public sees published albums that have photos; the photo with the lowest sort order is the cover. Deleting an album deletes its photos and their files; ask for confirmation first.
- **Images:** one per request (multipart field `file`), JPG, PNG or HEIC up to 10 MB. Each is cleaned like the model photos (upright, all metadata including GPS removed, HEIC to JPEG) and shrunk: covers, update images and gallery photos to 2400 px on the longest side, people's photos to 1200 px, logos to 800 px. PNG stays PNG, so logos keep transparent backgrounds. Responses give `{ url, width, height }`; reserve the width and height on the page so it doesn't jump. Each upload gets a new random name, so files can be cached forever; replacing or removing an image deletes the old file.
- **Where images live:** a second R2 bucket with public access, separate from the private uploads bucket. In Development they go to `App_Data/public-media` and are served at `/media`.
- **Public bucket setup (before the content pages go live):** create a second bucket, turn on public access (a custom domain such as `media.{domain}` is better than `r2.dev`, which is rate-limited), give the existing API token access to it, and set `Storage__Public__Bucket` and `Storage__Public__BaseUrl`. Not yet tested against a real account.

## Partner enquiries

- `POST /api/partner-enquiries` is the "Become a partner" form (name, organisation, email, optional phone, message, optional `editionSlug`), with Turnstile and the usual per-IP and per-email limits. It saves the enquiry and sends no email.
- Staff see them at `/api/admin/partner-enquiries` (newest first; filter by status or edition; search name, organisation or email) and mark each `New`, `Contacted` or `Closed`. Who changed it and when are saved and logged.

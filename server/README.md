# Portfolio.API — ASP.NET Core (.NET 10) Backend

Backend Web API powering the portfolio's content (edited from the admin home page editor), members, telemetry, and contact leads for Adnan Bin Farook.

## Architecture

- **Runtime**: .NET 10 (C# 13)
- **Design**: Feature-Layered (Vertical Slice) architecture across these domains:
  - `Admin`: System health, sessions, audit log queries
  - `Auth`: ASP.NET Core Identity with HttpOnly cookies and sliding session management
  - `Blog`: Blog posts (API only; the website has no blog pages and the admin hub cannot edit posts)
  - `Credentials`: Education entries and certifications
  - `Contact`: Contact messages and repo access requests (saved, then emailed), email wording, rate limiting
  - `Experience`: Career timeline and accomplishments
  - `Homepage`: The editable home page content (draft and published)
  - `Health`: Real-time database latency and uptime telemetry
  - `Media`: Uploads stored on local disk in `Storage__LocalPath` (default `uploads/` under the API's content root, git-ignored) and read back from the same folder; served through `/api/media/{id}`. Each kind of file has its own folder, created on its first upload: `cv` (PDF only), `photos` and `projects` (images: PNG, JPG, WEBP, GIF). SVG is refused, because an SVG file can carry script. An upload with any other category, or a file that does not suit its folder, is refused with 400. A file is served as the type its extension says, whatever type the browser claimed when uploading, with `X-Content-Type-Options: nosniff`; an SVG uploaded before this rule is served with scripts switched off. The admin hub shrinks photos (to 600px wide) and project images (to 1600px wide) and converts them to WebP in the browser before uploading. Files uploaded before this rule keep working where they are. Who may see a file depends on its access policy: `Public` files are open to everyone, `AdminOnly` files to admins. An `Inherit` file in the `projects` category (a project image) is public only while a published project uses it as its image; until then, and again if that project goes back to draft, only admins see it, and caches keep it for five minutes only. A file uploaded in the `cv` category is always saved and downloaded as `Adnan CV <upload date>.pdf` (the date is the owner's day: `Media__CvUtcOffsetHours`, 3 for Kuwait)
  - `Projects`: Portfolio case studies, live links, and metrics; `POST /api/projects/{slug}/access-requests` for private repositories
  - `Skills`: Skills grouped by category (no percentages)
  - `Users`: The members panel and account management
  - `Telemetry`: Page visits and labelled CV downloads with location and device, owner alerts, and analytics
- **Database**: PostgreSQL with Entity Framework Core migrations
- **Caching**: ASP.NET Core Output Caching with tag-based invalidation
- **Security & Resilience**:
  - Client IP comes from `Connection.RemoteIpAddress`, rewritten by `UseForwardedHeaders` only for trusted proxies (`ForwardedHeaders:KnownNetworks`: loopback and Docker private ranges). Traefik (Coolify) is the only edge proxy; Cloudflare is DNS-only. Forwarded headers from any other source are ignored.
  - IP-partitioned rate limiting for login, contact submissions, and telemetry
  - RFC 7807 `ProblemDetails` with .NET 10 `IExceptionHandler`

## Email (Resend)

Shared sending lives in `Infrastructure/Email` (`IEmailSender`, `ResendEmailSender`); the wording of the emails lives with the feature in `Features/Contact/ContactEmailTemplates.cs`.

- **Contact form** (`POST /api/contact`): the message is saved, then the API emails the owner (Reply-To is the visitor) and sends the visitor a short fixed acknowledgement.
- **Repo access request** (`POST /api/projects/{slug}/access-requests`): only for published projects marked private (`IsRepoPrivate`). Saved in the same inbox table with `Type = repo_request` and the project, then the same two emails with repo-request wording.
- A failed email is logged and never fails the request; the message is already saved and visible in the admin inbox.
- **CV downloaded** (`Features/Telemetry/CvDownloadEmailTemplates.cs`): a CV download that looks like a person (see the activity log below) emails `OwnerEmail` from `NotifyFromAddress` with the time, place (city, region, country), IP, which button was used, the referrer, the device and model, the browser, the system and the full `User-Agent`. It is sent after the file has gone out, so the download never waits for it. The same person (address and browser) causes at most one every `CvDownloads:AlertRepeatMinutes` (default 10), and at most `CvDownloads:AlertDailyLimit` are sent a day (UTC, default 10, counted from the emails really sent, the `AlertSent` column); `0` turns these emails off. A failed email is written to the system log.
- Settings are in the `Resend` section (see `.env.example`). Outside Development the API refuses to start without `Resend:ApiKey`, `FromAddress`, `NotifyFromAddress` and `OwnerEmail` (`FromName`, `SendAutoReply` and `SubjectPrefix` are optional). In Development with no key, emails are written to the log instead of being sent.

## Admin inbox API

Messages and repo requests are managed through admin-only endpoints on `/api/contact`:

- `GET /api/contact/inquiries`: one page of the inbox. Query options: `search` (name, email, subject or message, case-insensitive), `status` (`unread`, `read`, `replied`, `archived`; empty means everything except archived), `type` (`contact`, `repo_request`), `from` (inclusive) and `to` (exclusive) as ISO instants, `page` (from 1) and `pageSize` (10, 20, 30 or 50, default 10). Returns `items`, `totalCount`, `page`, `pageSize` and `unreadCount` (all unread messages, whatever the filters).
- `GET /api/admin/activity`: one page of the activity log. Query options: `search` (action, summary, user email or entity type), `action`, `entityType` (exact), `from` (inclusive) and `to` (exclusive) as ISO instants, `page` (from 1) and `pageSize` (10, 20, 30 or 50, default 10). Returns `items`, `totalCount`, `page`, `pageSize`, plus `actions` and `entityTypes` (every value in the log, for filter dropdowns).
- `GET /api/admin/system-logs`: one page of the error log. Query options: `search` (message, path or exception), `level` (`Error`, `Warning`, `Information`), `from`, `to`, `page`, `pageSize` as above. Returns `items`, `totalCount`, `page`, `pageSize` and `errorCount`, `warningCount`, `informationCount` (whatever the filters).
- `PUT /api/contact/inquiries/{id}/status`: sets one status (body is the status as a JSON string). Unknown statuses are rejected.
- `POST /api/contact/inquiries/bulk-status`: body `{ "ids": [...], "status": "archived" }`, up to 100 ids. Returns `{ "updated": n }`.

## Activity log

Admin changes, sign-ins and a few visitor actions are written to the activity log (`/api/admin/activity`). Each entry has the actor, the action, what it was about, the IP and the device (browser, system and model, from the `User-Agent` and client hints; see Visitor details below). The admin page expands an entry to show all of it, including its `detailsJson`.

- Visitors who are not signed in appear as the actor `visitor` (or their email for a contact message): failed sign-ins (`LOGIN_FAILED`, at most one per address and account every 5 minutes; the password is never recorded, and for an account that does not exist the typed text is kept only if it looks like an email) and CV downloads (`CV_DOWNLOAD`; `CV_DOWNLOAD_BOT` with the actor `bot`).
- A CV download is logged by the API when the CV file is served (`/api/media/{id}` or `/download` for a file in the `cv` category), in the `CvDownloads` table (label, source, place, device, browser, system, `User-Agent`, whether an alert was sent) and in the activity log, whose `detailsJson` has `label`, `source`, `country`, `countryName`, `region`, `city`, `deviceType`, `deviceModel`, `browser`, `os`, `referrer`, `userAgent`, `alertSent` and `file`. Each download is also one line in the console log. The label is one of:
  - `bot`: the `User-Agent` is missing or names a crawler, link preview (WhatsApp, Slack, Telegram, ...), headless browser or HTTP tool or library (`curl`, `wget`, Python, Go, axios, ...). Logged as `CV_DOWNLOAD_BOT`, left out of the dashboard total, no email.
  - `likely-human`: an ordinary browser that came from a click on a CV button on the site. The buttons add `?via=home` or `?via=command-palette` to the link when clicked; other values are ignored. Sends the owner an email.
  - `unsure`: an ordinary browser opening the file directly (a shared or bookmarked link), or a script posing as one. Downloads recorded before labels existed are `unsure`.
  - The labels are an estimate: they rely on what the request says about itself, and a script that copies a browser and the marker passes as a person.
  - Every download is logged, from any address or device. Not logged: the owner's own preview (an admin signed in), the later parts of a ranged request (a PDF viewer reading the file in pieces), and the same request again from the same address and browser within `CvDownloads:DuplicateWindowSeconds` (default 5; one click can fetch the file twice, and iPhone Safari first asks for two bytes).
- Download limits, applied once the file is known to be the CV: `CvDownloads:PersonLimit` downloads per person (address and browser) every `CvDownloads:PersonWindowMinutes` (default 20 in 10 minutes), and `CvDownloads:NetworkLimitPerHour` per address whatever the browser (default 200, against a script that changes its `User-Agent`). Two people on the same network have different browsers, so one does not use up the other's. Every request counts, including a browser's quick second fetch for one click. Over a limit the visitor gets `429` with `Retry-After`. The first refusal from an address in a window is logged once (per address, so a script changing its `User-Agent` cannot flood the logs) as `CV_DOWNLOAD_THROTTLED`, as a warning in the system log and in the console. `0` turns a limit off.
- The CV file is served with `X-Robots-Tag: noindex, nofollow`, so search engines do not list it, and `Cache-Control: no-cache`, so a browser asks again each time it opens it and every download is counted.
- `GET /api/telemetry/summary` returns `totalCvDownloads` (likely human plus unsure) and `cvDownloadsLikelyHuman`, `cvDownloadsUnsure` and `cvDownloadsBot`, and `totalPageViews` (page views by people).
- Uploading and deleting media (`MEDIA_UPLOAD`, `MEDIA_DELETE`) and revoking sessions (`SESSION_REVOKE`, `USER_SESSIONS_REVOKE_ALL`, which name the member, the device and how many sessions) are logged. A member's history (`GET /api/admin/users/{id}/activity`) lists what they did and what was done to their account.
- The website's server forwards the visitor's IP chain and `User-Agent` for the contact form, so the log shows the visitor's device rather than the server's.

## Members and accounts

There are three roles. **SuperAdmin** is the owner: the one account whose email is the configured `Admin:Email`. It cannot be edited, turned off, deleted or demoted, and no one else can hold the role (at startup anyone else with it drops to Admin). **Admin** can use the admin area but not the members panel. **Member** is a signed-in visitor with no admin access. A member's status is worked out in this order: deleted, inactive, pending (email not confirmed), active.

Members panel (SuperAdmin only), under `/api/admin/users`:

- `GET /api/admin/users`: one page of members. Query options: `search` (name, email or username), `role`, `status` (`active`, `pending`, `inactive`, `deleted`; empty means everyone except deleted), `page`, `pageSize` as above. Returns `items`, `totalCount`, `page`, `pageSize` and `stats` (total users, counts per status and role, and `loggedInLast30Days`, whatever the filters).
- `POST /api/admin/users` adds a member and sends an invite email; `PUT /{id}` edits name, email and role (Admin or Member). Changing the role or email signs the member out.
- `POST /{id}/activate` and `/deactivate`, `DELETE /{id}` (soft delete) and `POST /{id}/restore`. Deactivating or deleting ends all of the member's sessions.
- `DELETE /{id}/erase` with `{ "confirmEmail": "..." }` removes the account for good. In one transaction it replaces the member's name, email, IP and device in the activity log (rows they wrote, rows about them, and other rows that mention their email), in contact inquiries sent from their email, and in system log messages and exceptions, and it clears who uploaded any media. It does not touch database backups or logs kept outside the database (for example your hosting provider's).
- `POST /{id}/resend-invite` and `POST /{id}/reset-password` send an email. Both return `{ "emailSent": bool }`.
- `GET /{id}/sessions` (`includeEnded=true` to include ended ones), `DELETE /{id}/sessions/{sessionId}`, `POST /{id}/sessions/revoke-all`, and `GET /{id}/activity` (that member's activity log entries, paged).
- Safety rules answer `409`: nobody can act on their own account or the SuperAdmin, and the last active admin cannot be removed.

Public account endpoints under `/api/auth` (rate limited; they never reveal whether an email has an account):

- `POST register` (sign-up; see the bot traps below), `POST verify-email`, `POST accept-invite`, `POST forgot-password`, `POST reset-password`, `POST resend-verification`.
- Signed in: `PUT profile`, `POST change-password`, plus the existing `GET sessions`, `DELETE sessions/{id}` and `POST sessions/revoke-all`.
- Sign-in answers `403` with `code` `email_not_verified` or `account_disabled`, but only after the password was correct.
- Email links point to `App__PublicBaseUrl` and work for 3 days. It must be set outside Development: the API refuses to start without it.
- Sign-up and sign-in bot traps use `contact_pref_url` (hidden field) and `fillTimeMs` (milliseconds the form was open, at least 3000). A second forgot-password or resend-verification for the same address within 2 minutes sends nothing.
- If the owner email in `Admin__Email` changes, the previous owner keeps SuperAdmin and a warning is logged. Set `Admin__DemoteFormerOwners=true` for one start to demote them to Admin.

## Home page content

Everything on the public home page that is plain content (name, photo, CV, titles, links, availability, location, About cards, section order and headings, search title and description) is one JSON document with two copies: a **draft** and the **published** version. Visitors only ever see the published one.

- `GET /api/site-content` (public, cached): the published content.
- `GET /api/admin/site-content`: the draft, with `hasUnpublishedChanges`, who saved it and when.
- `PUT /api/admin/site-content`: saves the draft. Links and images must start with `https://`, `mailto:`, `tel:` or `/`, lists have size limits, links and About cards need their own ids, and every section (about, experience, education, skills, projects, certifications, contact) appears exactly once.
- `POST /api/admin/site-content/publish` copies the draft to the published version and clears the cache. `POST /api/admin/site-content/discard` resets the draft to the published version.

Experience, education, skills, projects and certifications keep their own endpoints (`/api/experience`, `/api/education`, `/api/skills`, `/api/projects`, `/api/certifications`) and save immediately. `GET` on these lists only returns hidden items (or unpublished projects) for admins who add `?includeHidden=true` (`includeDrafts=true` for projects). `PUT .../order` on each list takes `{ "ids": [...] }` in the new display order; ids you leave out follow after the ones you list.

Addresses are checked when they are saved. Links (project live site and repository, social links, credential links) must start with `https://`, `mailto:`, `tel:` or `/`, so `javascript:` and similar are refused. Pictures and the CV (project image, profile photo, CV file) must be files on this site: an upload (`/api/media/...`) or one of the site's own files (`/og-image.png`). A link to another site is refused with "Upload the file here instead of linking to another site."

A new site starts with the owner's CV as its home page data (`CvSeedData`, `HomepageContentDefaults`; phone number and visa details are not included). This happens once: on the first start, each empty list (projects, experience, education, skills, certifications) and the home page text are filled in, and the database records that it was done (the `content_seed_version` setting). Every later start leaves the content alone, so the admin hub owns it from then on, and changing those two files has no effect on an existing site.

## Site visits

The website reports each public page a visitor opens (`POST /api/telemetry/visit` with `{ "path": "/projects/x", "referrer": "..." }`, rate limited per IP). It sends one when a page loads and one for each move to another page inside the site; scrolling to a section is not a page. Only the first page carries the referrer.

- Saved in `VisitorAnalytics`: page, referrer, IP, place, device, model, browser and version, system, full `User-Agent`, and a label: `bot` when the `User-Agent` names a crawler or tool (some crawlers run pages), otherwise `likely-human`.
- Not saved: views by a signed-in admin, any `/admin` page, and the same page again from the same address and browser within 30 seconds (a reload). A path that is not a page on this site (it must start with a single `/`) gets 400.
- Visits are not written to the activity log, which would bury real actions.
- `GET /api/telemetry/visits` (admin) lists visits newest first. Query: `search` (page, referrer, place, device, browser, system or IP), `label` (`likely-human` or `bot`), `from`, `to`, `page`, `pageSize` (10, 20, 30 or 50). Its `summary` covers the dates and search, not `label`: `views`, `humanViews`, `botViews`, `uniqueVisitors` (people counted once per address and browser), and people-only top lists `topPages`, `topCountries`, `topReferrers`, `devices` and `browsers`.

## Visitor details

Location and device are read the same way for visits, CV downloads and the activity log (`Infrastructure/Visitors`).

- **Place** comes from the visitor's IP in a local copy of DB-IP's free "IP to City Lite" database (CC BY 4.0, no account or key), so no visitor address is sent to another company. The API keeps the file in `geo/` inside the uploads folder (`Storage:LocalPath`, the persistent volume), not in the image. `GeoIpDatabaseUpdater` downloads it in the background when it is missing and a new one when it is 30 days old (checked at startup and daily, this month's file with last month's as the fallback). A download is unpacked to a temporary file and checked before it replaces the current one, so a failed or broken download keeps the working file; a failure is written to the system log. Until the first download finishes, places are empty and everything else works. The API needs outbound internet for this; `GeoIp:AutoUpdate=false` turns it off and `GeoIp:DatabasePath` points elsewhere. Nothing serves the uploads folder by path (files are only reachable through their media record), so the file cannot be fetched from outside. Private and local addresses have no place. City-level results are rough, especially on mobile networks. Pages that show places credit DB-IP, as its licence asks.
- **Referrers** are stored as scheme, host and path only: a query can carry a one-time token (a password reset link). For visits, only referrers from other sites are kept.
- **Device** comes from the `User-Agent` (UAParser), improved by client hints: the website asks Chrome and Edge (`Accept-CH`) for `Sec-CH-UA-Model` (the phone model) and `Sec-CH-UA-Platform-Version` (Windows 11 versus 10, the real Android version). Firefox and Safari send no hints, and an iPhone only says "iPhone". There is no device name or fixed device id: browsers do not send one.

## Configuration

Every setting, with an explanation, is listed in `.env.example` (deployment, as environment variables) and `Portfolio.API/appsettings.json` (defaults). Required outside Development: `ConnectionStrings__DefaultConnection`, `Admin__Email`, `Admin__Password`, `App__PublicBaseUrl` and the four required `Resend__*` values. Outside Development, uploaded files live in `Storage__LocalPath` (default `uploads` inside the container), which must be a persistent volume.

Sessions use an encrypted cookie. The keys are stored in the database, so restoring a database from another place signs everyone out. Passwords are stored only as salted hashes (ASP.NET Core Identity).

## Running Locally

```powershell
cd server/Portfolio.API
dotnet run
```

For local settings, create `Portfolio.API/appsettings.Development.json` (git-ignored, so passwords and keys never get committed) and override what you need from `appsettings.json`: the database connection, `Admin` (the owner account) and `Resend`. Leave the Resend `ApiKey` empty to just log emails to the console instead of sending them.

To send real emails locally, put your own local-only Resend API key in that file:

```json
{
  "Resend": {
    "ApiKey": "re_...",
    "FromAddress": "hello@yourdomain.com",
    "NotifyFromAddress": "contact@yourdomain.com",
    "OwnerEmail": "you@example.com",
    "FromName": "Your Name"
  }
}
```

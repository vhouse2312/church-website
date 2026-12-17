# Church Website â Project Guide for Claude Code

Generic church website. First deployment: Yorktown Missionary Baptist Church. Full design doc: https://claude.ai/artifact/V9dKEdFgLmaU4CkRavkfjt

## Golden rules
- NOTHING church-specific in code. Name, logo, colors, address, service times, time zone, social links, YouTube channel, feature switches â SiteSettings table, edited on screen.
- Mobile-first Bootstrap 5.3 (served locally from wwwroot/lib, no CDNs). Design for 375px wide first, then md/lg breakpoints. Touch targets â¥ 44px.
- Every edit form gets the field-change tracker (see "Editing UX"). No exceptions.
- No duplicates, no lost updates: enforce in SQL Server (unique indexes + rowversion), not just in C#.
- Small, reviewable changes. One phase = one branch = PRs per feature.

## Stack
- .NET 10, ASP.NET Core Razor Pages, C# with nullable enabled, warnings as errors.
- EF Core 10 + SQL Server (code-first migrations). ASP.NET Core Identity for accounts.
- Chart.js 4 (local copy in wwwroot/lib/chartjs, drawn by wwwroot/js/charts.js from a data-chart JSON attribute) for charts. Every chart also gets a table view. SkiaSharp for image resizing (MIT license).
- No jQuery. Plain JS modules in wwwroot/js. No inline `<script>` or `style=""` (strict CSP).
- Hosting: SmarterASP.NET (Windows Server 2022, IIS, SQL Server). Shared host: the app may be idled, so background jobs must also be able to run "on demand" when data is stale.
- IDE: Visual Studio 2026 Insiders.

## Solution layout
- src/Church.Web â Razor Pages, Areas: Public (root), Members, Finance, Content (news, events, scripture), Site, Admin.
- src/Church.Core â entities, permission constants, business rules, image slot list.
- src/Church.Data â DbContext, configurations, migrations, seed data.
- tests/Church.Tests â xUnit tests (role-grant rules, duplicate checks, formatters).

## Roles and permissions
Users can hold several roles. Pages authorize on PERMISSIONS (policies), never role names. Roles: Guest (default at registration), Member, AttendanceRecorder (optional, ushers), Finance, SuperUser, Pastor, Administrator.

| Permission | Roles |
|---|---|
| ViewMembersArea (directory, prayer, sick & shut-in, members-only items) | Member, Finance, SuperUser, Pastor, Admin |
| ViewFinancialDisclosure, ViewAttendanceTrends | Member, Finance, SuperUser, Pastor, Admin |
| EnterAttendance | AttendanceRecorder, SuperUser, Pastor, Admin |
| ManageContent (news, events, scripture, sick & shut-in) | SuperUser, Pastor, Admin |
| ManageSite (pages, images, branding, YouTube settings) | SuperUser, Pastor, Admin |
| ManageFinancialDisclosure (enter + publish months) | Finance, Admin |
| ManageGiving (individual gifts, statements) | Finance, Pastor, Admin |
| ManageUsers (approve accounts, change roles) | SuperUser (limited), Pastor, Admin |
| ViewAuditLog (full change history) | Pastor, Admin |
| ManageSystemSettings | Admin |
| ViewPastorPrayerRequests (prayer requests sent to the pastor only) | Pastor |

Role-grant rules (enforce in Core service + unit tests):
- Admin grants any role. Pastor grants Guest, Member, AttendanceRecorder, Finance, SuperUser. SuperUser can only promote Guest â Member.
- Nobody changes their own roles. The last Administrator cannot be removed or demoted.
- Every role change â audit log (actor, target, old roles, new roles, UTC time).

## Accounts and security
- Register with email â confirm email â Guest â appears in leaders' approval queue.
- Passwords â¥ 12 chars; reject known-breached passwords; lockout after repeated failures.
- 2FA (authenticator app) is OPTIONAL for every account (turned on in Account â Two-factor). Not required for any role: many members are older or not tech-savvy. Revisit email-code 2FA once an email provider is chosen.
- Rate-limit register/login/contact forms (built-in RateLimiter).
- Security headers: strict CSP (self only; frame-src youtube-nocookie.com; img-src self data: i.ytimg.com), HSTS, nosniff, Referrer-Policy, frame-ancestors none. Antiforgery on all POSTs.
- Generic error pages; no stack traces outside Development. Secrets (connection string, YouTube API key, SMTP) never in source control â user-secrets locally, server-only config on SmarterASP.NET.
- Email: SmtpEmailSender (any SMTP server; settings Email:Host, Port, UseSsl, UserName, Password, FromAddress, FromName in server config) when Email:Host is set; otherwise FolderEmailSender writes to App_Data/mail. Failed sends are logged, not shown to visitors.
- Data protection keys persist to App_Data/keys (shared host idles and restarts the app). Errors are also written to App_Data/logs (FileErrorLoggerProvider) and listed on Admin â System check (/admin/system), the go-live readiness page.

## Profile photos
Optional on profile. Accept JPEG/PNG/WebP only (check magic bytes), â¤ 5 MB. Crop square, save 600Ã600 + thumbnail as WebP, strip EXIF/GPS. Store outside wwwroot; serve through an authorized endpoint (members only). Guest photos hidden from others until approved. Leaders can remove any photo.

## Images and placeholders
All image spots are defined in one ImageSlots list (name, width, height, usage). Missing image â site-generated SVG placeholder showing "<Slot name> â W Ã H". Slots: Home hero desktop 1920Ã800; Home hero phone 800Ã1000; Logo 400Ã120; Pastor portrait 800Ã1000; Staff photo 600Ã600; Profile photo 600Ã600; Event/ministry/news card 1200Ã675; Sermon series art 1280Ã720; Social share 1200Ã630; App icon 512Ã512; Video (YouTube placeholder) 1280Ã720; Gallery photo 1200Ã900. Uploads validated for minimum size, resized, converted to WebP. SuperUser area has an "Image sizes" page listing all slots.

## Features by phase
- **Foundation:** solution, Identity, roles/permissions, registration + approval queue, user management with grant rules, profiles + photos, SiteSettings screen, audit log, layout (navbar, footer, mobile-first), public home page shell with placeholders.
- **Content:** news (draft, pinned, publish/expire, Public/Members), two-week events (agenda list on phones, 2Ã7 grid on desktop, recurring events, .ics download, church time zone), scripture card (KJV, daily or weekly setting, scheduled verses, built-in rotation fallback), image slots + uploads, home page sections.
- **Pages + visitors:** leader-written pages in the About / Ministries / Connect menus (/about/our-pastor), Plan your visit page and form, Contact form, leaders' Messages inbox (no email needed), Watch page (placeholder until YouTube), calls to action on every page, SEO: per-page descriptions, canonical lower-case URLs, sitemap.xml, robots.txt, schema.org Church data.
- **Home page extras:** About the pastor text (Site Settings; sample text until written), member count with the service times (Site Settings, hidden when empty), photo gallery under the pastor section (Manage â Photo gallery: upload several photos at once, captions, position; 4 shown, the rest behind "Show more photos").
- **Church history:** Manage → Church history (/site/history, ManageSite): founding year + short story (SiteSettings.FoundedYear, HistorySummary), timeline events (year, title, details) and people (Founders / Pastors through the years / Other; unique name per list; initials, no photos). Public /about/our-story (slug reserved for leader pages) and an Our story section on the home page, both hidden until something is entered; schema.org foundingDate. PageQueries adds the Our story link to the About menu and sitemap.
- **Weekly program:** public /program (next published Sunday, else latest), /program/yyyy-mm-dd, /program/archive. Typed order of service ("Item: detail" per line) + announcements and/or the paper copy as a PDF (magic bytes %PDF-, â¤ 15 MB, stored outside wwwroot, served by /program/pdf/{id}; drafts only for ManageContent). One program per date. Print button.
- **YouTube:** YouTube Data API v3 (key in server config). Map playlists â categories (Services, Sermons, Bible Study, Special Events). Cache videos in SQL (VideoId unique), refresh every 15â30 min AND on demand when stale. Watch Live banner, Latest Service card, Sermons page (filter by series/preacher/scripture). Thumbnail-first, load player on tap, youtube-nocookie.com. Never call search.list in normal refreshes.
- **Members area:** directory (opt-in in the profile: listed, show phone, show email; approved accounts only), prayer requests (church or pastor-only; only the writer edits; pastor-only words never copied into the audit log via IPrivateAuditValues), sick & shut-in cards (members only; photo or initials; entries may be non-users; optional "send cards to" + note; NO health details; review date; one active entry per person), attendance entry (Attendance area, EnterAttendance; services listed one per line in Site settings; one per service per date) + public "last Sunday" card (Site Settings toggle), member trend charts.
- **Finance:** (part 1 built: Finance area /finance for months, categories, bank accounts, CSV import; members' report /members/finance. Figure changes are audited against the month as "Electric (Utilities): actual".) disclosure dashboard (members+): summary cards, account balances (NO account numbers), charts (12-month cash, expenses by category, budget vs actual, income vs expenses), category table with drill-down (Utilities â Electric, Water, Gas), salaries BY POSITION only (never names), View-as-table + print. Monthly Draft â Publish; corrections logged + "Revised"; one entry per category per month; CSV import. Giving records (built: Giving area /giving, ManageGiving): funds, givers (envelope number unique when set, mailing address), deposits with one row per gift (blank rows carry a one-time RequestId so a resend adds nothing; every add/change/remove is audited on the deposit; slip total check; Close locks the gifts), year-end statements per giver + print all. Individual gifts never appear in the Members area. Online giving provider NOT CHOSEN â "Give" link hidden until set in SiteSettings.
- **Sample content:** Admin â Sample content (/admin/sample-content, ManageSystemSettings) loads Lorem ipsum text and made-up figures into every section (Core/Content/SampleContent.cs) and removes exactly those records again (listed in SampleRecords). Samples that would clash with real content are skipped; sample members have no password. Remove before going live.
- **Hardening + deploy** to SmarterASP.NET; seed Yorktown settings.

## Data integrity (apply everywhere)
- Unique indexes for natural keys (emails, VideoId, attendance service+date, finance category+month, one active sick list entry per person).
- Create forms include a hidden one-time RequestId (Guid) with a unique index â a double-submit returns the existing record instead of a duplicate.
- Catch SqlException 2601/2627 â friendly field-level validation message.
- Every editable entity has `[Timestamp] byte[] RowVersion`. On DbUpdateConcurrencyException, re-show the form with the user's values, the current DB values, and the other user's name.
- Audit table for field-level changes: entity, key, field, old, new, user, UTC time.

## Editing UX â field-change tracker (every edit form)
- A tag helper adds data-original-value (and, when present, data-last-change and data-conflict-value) to every input/select/textarea bound with asp-for.
- wwwroot/js/field-change-tracker.js (no jQuery):
  - On input/change, compare to original (normalize numbers, trim strings; handle checkbox, radio groups, selects using option text).
  - Changed field â .field-changed style + Bootstrap tooltip "Changed â was: X".
  - Unchanged field with audit info â tooltip "Last changed <date> by <user>".
  - Conflict â warning style + tooltip "Saved by <user> at <time>: Y".
  - Counter "N unsaved changes" in a sticky action bar (fixed bottom on phones), Reset button, beforeunload warning, submit button disables + spinner on submit.
  - Tooltip text via textContent only (html: false). Accessible: aria-describedby + aria-live summary.

## Code-behind conventions
- PageModels stay thin: bind a dedicated InputModel (no entity binding / overposting), call a service in Core/Data, map results to ModelState. Post-Redirect-Get on success.
- Async everywhere with CancellationToken. Reads use AsNoTracking + projection to DTOs. Page lists with OFFSET/FETCH. No N+1 queries.
- Use TimeProvider for "now" (testable). Store UTC; display in church time zone.

## Configuration and secrets
- Connection string key: `ConnectionStrings:ChurchDb`. NEVER put a real connection string in appsettings.json, appsettings.Development.json, web.config or any committed file.
- Local development: LocalDB (`Server=(localdb)\MSSQLLocalDB;Database=ChurchSite;Trusted_Connection=True;`) via user-secrets: `dotnet user-secrets set "ConnectionStrings:ChurchDb" "<value>" --project src/Church.Web`.
- Production (SmarterASP.NET, SQL Server on site4now.net): a server-only appsettings.Production.json uploaded by hand, listed in .gitignore, never committed.
- Production schema changes: generate an idempotent script and review it before running: `dotnet ef migrations script --idempotent -p src/Church.Data -s src/Church.Web -o migrate.sql`. Do NOT call Database.Migrate() at app startup.
- Same pattern for YouTube:ApiKey and future Email:* settings.
- First Administrator: set `Bootstrap:AdminEmail` (user-secrets locally, server config in production). While no Administrator exists, the confirmed account with that email becomes Administrator (audited as "System"); once any Administrator exists the setting does nothing.
- Dev email: until a provider is chosen, emails are written as .html files to `App_Data/mail` (git-ignored). Uploads go to `App_Data/uploads` (outside wwwroot).
- `dotnet-ef` is a local tool: run `dotnet tool restore` once.
- Deploying: deploy/DEPLOY.md (steps), deploy/publish.ps1 (publish + idempotent migrate.sql into artifacts/), deploy/appsettings.Production.example.json (blanks only). src/Church.Web/web.config hides server headers and sets the 30 MB upload cap.

## Commands
- Build: `dotnet build -warnaserror`
- Test: `dotnet test`
- Migration: `dotnet ef migrations add <Name> -p src/Church.Data -s src/Church.Web`
- Update DB: `dotnet ef database update -p src/Church.Data -s src/Church.Web`
- Run: `dotnet run --project src/Church.Web`

## Definition of done (each feature)
Builds with no warnings, tests pass, works at 375px and desktop widths, every edit form has the change tracker, permissions checked server-side, duplicates/concurrency handled, audit entries written, no secrets committed.

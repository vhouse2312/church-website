# Deploying to SmarterASP.NET

The site runs on any Windows IIS host with SQL Server; these steps use SmarterASP.NET's control panel.
Nothing church-specific is in the code: names, address, times and links are entered on screen afterwards.

## One-time setup

1. **Website.** In the control panel, create the site and pick the newest .NET (Core) version offered.
   If .NET 10 isn't listed yet, publish with `-SelfContained` (below); it brings its own runtime.
2. **Database.** Create a SQL Server database and note the server, database name, user and password.
3. **HTTPS.** Turn on the free SSL certificate (Let's Encrypt) for the domain, and "force HTTPS".
4. **Email.** Create a mailbox for the site to send from (for example `noreply@yourchurch.org`) and note
   the mail server name, port (587) and password. Without email nobody can confirm an account or reset a password.
5. **Permissions.** Give the site's application pool **write** permission on the `App_Data` folder
   (File Manager → folder permissions). Uploads, sign-in keys and error logs are kept there.
6. **Server settings.** Copy `deploy/appsettings.Production.example.json` to `appsettings.Production.json`,
   fill in the blanks, and upload it next to `Church.Web.dll`. It holds the secrets; it is never committed.
   Leave out the `Email` section only if you are testing and don't need emails yet.
   `AllowedHosts` lists every address the site answers to; include the temporary SmarterASP address
   (for example `yourname-001-site1.xtempurl.com`) while you test, or use `*`.

## Every release

1. Run `.\deploy\publish.ps1` (or `.\deploy\publish.ps1 -SelfContained`). It creates:
   - `artifacts\publish` - the files to upload.
   - `artifacts\migrate.sql` - the database changes, safe to run more than once.
2. **Review `migrate.sql`**, then run it against the production database (the control panel's SQL tool,
   SQL Server Management Studio, or `dotnet ef database update` with the production connection string
   in user-secrets). The app never changes the database by itself.
3. Upload the contents of `artifacts\publish` over FTP or Web Deploy.
   - **Never delete** the server's `App_Data` folder or `appsettings.Production.json`.
   - Optional: upload an `app_offline.htm` first to show a "back soon" page, and delete it when done.
4. Open the site, sign in as an Administrator, and go to **Manage → System check**. Fix anything marked
   Problem (database updates, email, HTTPS, folder permissions).

## First launch

1. Register with the email in `Bootstrap:AdminEmail`, confirm it from the email, and sign in: that account
   becomes the first Administrator. Then remove `Bootstrap:AdminEmail` from the server settings.
2. **Site settings:** church name, tagline, address, phone, email, service times, time zone, colors,
   social links, pastor's name and About text, search description, attendance services.
3. **Images:** logo, home hero pictures and pastor portrait (Manage → Images; sizes on Manage → Image sizes).
4. Optional: **Manage → Sample content** to show the whole site with placeholder content.
   Remove it before announcing the site.
5. Give a second trusted person the Administrator role (System check reminds you).
6. Check on a phone: home page, Plan your visit, Contact, Events, Program, Watch, sign-in, register.

## Troubleshooting

| What you see | What to do |
|---|---|
| HTTP Error 500.19 | The host locked an IIS section: delete the `<security>` block in `web.config`. |
| HTTP Error 500.30 / 500.31 | The app didn't start. Set `stdoutLogEnabled="true"` in `web.config`, reload, read `logs\stdout_*.log`, then set it back to `false`. Usually the connection string or a missing .NET version (publish `-SelfContained`). |
| Everyone gets signed out often | Check System check → Sign-in keys; `App_Data` must be writable. |
| No emails arrive | Check System check → Email and Recent errors; confirm the mailbox password and port 587. |
| "Database updates" problem | Run the newest `migrate.sql`. |

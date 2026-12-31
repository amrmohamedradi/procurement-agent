# The public demo

| Part | Where | Cost |
|---|---|---|
| Website and API, one Docker image | Render, free plan, Frankfurt | 0 |
| PostgreSQL | Neon, free plan, Frankfurt | 0 |
| Tables, demo data, nightly reset | GitHub Actions (`demo.yml`) | 0 |

Render's own free database is deleted after 30 days, so the database is on Neon.

## What happens on a push to `main`

1. CI runs the tests, then builds the image and starts it the way the host does.
2. `demo.yml` empties the demo database, creates the tables and adds fresh data.
3. Render sees that all checks passed, and builds and starts the new version.

`demo.yml` also runs every night, because demo quotes expire after a few days.

## Who knows which secret

| Secret | GitHub Actions | Website |
|---|---|---|
| Database owner (`DEMO_OWNER_CONNECTION`) | Yes | **No** |
| Limited database login (`DEMO_APP_CONNECTION`) | Yes, to create it | Yes |
| Gemini key | No | Yes |

So a break-in through the website still cannot switch off row-level security or change a past decision. `--reset-demo` refuses to run unless `PublicDemo` is `true`.

## What `PublicDemo` changes

- The sign-in page offers the three accounts with one click.
- Nobody can add or deactivate users.
- Signing out ends only your own session, because visitors share the accounts.

## Set it up again

1. Neon: create a project in Frankfurt with PostgreSQL 17. Copy the **direct** connection, not the pooled one: the app sets the contractor on the connection, and a shared pool can hand that connection to another request.
2. GitHub: add the two secrets as .NET connection strings (`Host=...;Database=...;Username=...;Password=...;SSL Mode=VerifyFull;GSS Encryption Mode=Disable`). For the app login choose a new name and a long random password. Set the variable `DEMO_ENABLED` to `true`, then run "Demo database".
3. Render: New > Blueprint, choose this repository. It asks for `ConnectionStrings__App` and `Gemini__ApiKey`.

## Limits

- After 15 quiet minutes the site sleeps. The next visit waits about a minute.
- All visitors share one free Gemini key. When it is busy, a person fills in the form, as designed.
- Visitors see what others write or upload until the nightly reset.
- GitHub stops scheduled jobs after 60 days without a commit. Start "Demo database" by hand to wake it.
- The keys behind the sign-in cookie are in the database, readable by the website's login and the owner.
- The licence of Thmanyah Sans does not allow it in this repository, so the demo uses IBM Plex Sans Arabic.

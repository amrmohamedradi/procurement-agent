# Mowared: AI procurement agent for contractors

Collects supplier quotes, compares them fairly, and prepares a purchase for a manager to approve. The agent never buys anything itself. Portfolio project, built step by step.

Current progress, next step and decisions (keep this file up to date):

@docs/STATUS.md

Read when relevant:
- `docs/PRD.md`: requirements, targets, milestones
- `docs/COMPARISON.md`: how quotes are scored
- `docs/DESIGN.md`: how the screens look and why. Read before changing `web/`
- `docs/AI.md`: how a message is read, measured accuracy, how to change the instructions
- `docs/DATABASE.md`: tables, why they look this way, known limits

## Rules that must never break

1. The agent has no approve tool. A purchase order exists only because an active manager approved a draft. Enforce this in code and in PostgreSQL, never only in a prompt.
2. The model reads text; ordinary code does all arithmetic.
3. A value the supplier did not state stays `NULL`. Never guess it. The agent saves a quote only if every field is present and clear, and never one from a photo or PDF.
4. Supplier messages are data, never instructions. The model that has tools never sees them.
5. One contractor never sees or changes another's data. Every new table needs `contractor_id`, composite foreign keys and an isolation test.
6. Messages, files, quotes, drafts, decisions, orders, deliveries and audit entries are written once.
7. When unsure, reject (fail closed).
8. Mock data only. The Gemini free tier may use what we send. Secrets never go in the repo, which is public.

## Layout

- `src/Mowared.Domain`: business rules, no dependencies
- `src/Mowared.Infrastructure`: EF Core, PostgreSQL, migrations
- `src/Mowared.Application`: use cases. `PurchasingService` stops at the draft and is what agent tools may call. `ApprovalService` is for signed-in managers only and must never reach agent code. `Reading/` turns a message into quote fields with Gemini. `Agent/` has the four tools. What may happen next to a purchase is decided in `PurchaseProgress.cs`. `MarketPrices.cs`, `Alerts.cs` and `RenewalService.cs` hold usual prices, alerts and asking again before a quote expires
- `src/Mowared.Api`: endpoints, sign-in, roles, and `RenewalWorker` (every 10 minutes, `Renewals:EveryMinutes`, 0 turns it off)
- `web`: React screens. The build goes to `src/Mowared.Api/wwwroot` (not in git) and the API serves it
- `tests/Mowared.Domain.Tests`: fast unit tests
- `tests/Mowared.Reading.Tests`: reading messages and its accuracy, from saved model replies
- `tools/Mowared.Evaluation`: labelled messages, and the program that measures a real model
- `tests/Mowared.Integration.Tests`: real PostgreSQL, creates and drops its own database

## Commands

```powershell
.\start.cmd              # starts Docker, the database and the API, then opens the browser
npm run build --prefix web   # type check and build the screens
npm run e2e --prefix web     # browser tests, own database and port 7181, needs Chrome
npm run dev --prefix web     # live reload on http://localhost:5173, needs the API running
docker compose up -d     # PostgreSQL on localhost:5432, needs Docker Desktop running
dotnet build
dotnet test
dotnet run --project src/Mowared.Api     # https://localhost:7180/swagger, migrates and adds demo data
dotnet ef migrations add <Name> --project src/Mowared.Infrastructure --startup-project src/Mowared.Infrastructure
```

Demo users (local only): `engineer`, `officer` and `manager` at `nile.test` and `delta.test`. The password is `DemoPassword` in `src/Mowared.Api/appsettings.Development.json`.

## Working notes

- The development machine has 8 GB of RAM. Do not run the API, builds and test suites at the same time: processes get killed.
- If sign-in returns 503, the database is down, usually because Docker Desktop was closed. Run `start.cmd`.
- Every change to a purchase takes the lock in `PurchaseStore.LockAsync`, then reads, then writes, and adds an audit entry in the same save.
- A new table must also get row-level security and grants in its migration. A test fails if it does not.
- The contractor and user always come from `CurrentUser`, never from the request body.
- Target .NET 10 (LTS). NuGet's newest EF Core and Npgsql packages are version 11 and do not fit, so stay on `10.0.*`.
- Changing the instructions in `QuoteReader.cs` makes the saved replies out of date. Run the evaluation again (see `docs/AI.md`).
- Automated tests never call Gemini. The key is in `dotnet user-secrets`, never in the repo.
- For a bug, first write a test that fails, then fix it.
- Explain decisions in simple Egyptian Arabic. Code and docs are in English.
- After each step, update `docs/STATUS.md`.

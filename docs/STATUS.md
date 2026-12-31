# Status

Last updated: 2026-12-31

## Now

- **Done:** milestone 1. Domain model, database, approval rule, API, cookie sign-in, roles, user management, row-level security. 71 tests pass (23 unit, 48 on PostgreSQL 17).
- **Next:** milestone 2, step 1. API for sites, materials, suppliers and material requests. Then manual quotes, comparison, approval and orders, then the React screens.

## Milestones

- [x] 1. Foundation: database, sign-in, roles, contractor isolation
- [ ] 2. Full flow without AI: request, manual quotes, comparison, approval, order, audit log
- [ ] 3. AI: text extraction, agent tools, 50+ quote test set, malicious-quote tests
- [ ] 4. Expansion: images and PDFs, price history, expiry and alerts
- [ ] 5. Launch: deployment, README with measured results, demo video

## Decisions

| Decision | Why |
|---|---|
| ASP.NET Core, React, PostgreSQL, Hangfire | Builds on existing .NET skills and adds PostgreSQL |
| One modular application, no microservices | No benefit at this size |
| Gemini free tier, behind an interface | No cost. Exact model is chosen later by our test set |
| Full flow before any AI | Cost and approval must be reliable code first |
| Draft, decision and order are separate tables | A wrong status update cannot approve a purchase |
| A draft copies the price from the quote | What the manager approved never changes |
| HttpOnly cookie sign-in, not JWT | Access can be revoked at once, and JavaScript cannot read it |
| Signing out ends the user's sessions on every device | Makes a copied cookie useless without a sessions table |
| Two database logins, owner and app | The running app cannot switch off its own protections |
| Score weights: cost 60%, reliability 25%, delivery 15% | Agreed in the PRD, not built yet |

## Open problems

- MediatR is in the PRD but not used yet. Newer versions have a commercial licence, so check the terms before adding it.
- Before deployment: store ASP.NET data-protection keys permanently, or every restart signs everyone out. Behind a proxy, configure forwarded headers, or the sign-in limit counts all users as one address.
- A manager can create and deactivate users, but not reactivate them or reset a password.

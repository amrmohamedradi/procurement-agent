# Status

Last updated: 2026-12-31

## Now

- **Done:** milestones 1 and 2. The whole purchase works in the browser without AI: request, supplier rounds, manual quotes, comparison, manager's decision, order, delivery and history, in Arabic and English. Tests: 30 unit, 65 on PostgreSQL 17, 6 in a real browser.
- **Next:** milestone 3, starting with reading a supplier's text message into quote fields (Gemini, behind an interface), with a test set to measure it.

## Milestones

- [x] 1. Foundation: database, sign-in, roles, contractor isolation
- [x] 2. Full flow without AI: request, manual quotes, comparison, approval, order, audit log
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
| Approval lives in its own `ApprovalService` | Agent tools will only get `PurchasingService`, which has no approve method |
| Changes to one purchase run one at a time (lock) | A newer price cannot slip in while the manager approves |
| A quote is never edited, a correction is a new quote | Full history. The newest from each supplier counts |
| An overdue, undelivered order counts as late | Never delivering must not beat delivering late |
| Score weights: cost 60%, reliability 25%, delivery 15% | See `docs/COMPARISON.md`. Reliability turned out strong: review with real buyers |
| The API serves the built React app | One address, so the strict cookie works and no CORS is needed |
| Yellow means "recommended" only | See `docs/DESIGN.md` |
| A button stays busy until the page has fresh data | A browser test caught a click on a quote that was just replaced |

## Open problems

- MediatR is in the PRD but not used yet. Newer versions have a commercial licence, so check the terms before adding it.
- Before deployment: store ASP.NET data-protection keys permanently, or every restart signs everyone out. Behind a proxy, configure forwarded headers, or the sign-in limit counts all users as one address.
- A manager can create and deactivate users, but not reactivate them or reset a password.
- Before deployment: ask ask@thmanyah.com whether serving Thmanyah Sans from a public site is fine. The licence allows websites, but also forbids letting visitors extract the font file.
- The one-minute decision target in the PRD has not been measured with real people yet.

# Status

Last updated: 2026-12-31

## Now

- **Done:** milestones 1 to 4. The agent asks suppliers, saves clear quotes, leaves unclear ones to a person, and prepares a draft for the manager. Photos and PDFs fill in the form for a person. Prices far from the usual are marked, expiring quotes are asked for again, and alerts are on the first page. Accuracy on what we wrote ourselves: 99.4% of fields in 36 messages, 98.5% in 13 files (`docs/AI.md`). Tests: 49 unit, 114 for reading, 100 on PostgreSQL 17, 11 in a real browser.
- **Next:** milestone 5, deployment, README with measured results, demo video.

## Milestones

- [x] 1. Foundation: database, sign-in, roles, contractor isolation
- [x] 2. Full flow without AI: request, manual quotes, comparison, approval, order, audit log
- [x] 3. AI: text extraction, 50+ quote test set, agent with four tools, malicious-quote tests for both
- [x] 4. Expansion: images and PDFs, price history, expiry and alerts
- [ ] 5. Launch: deployment, README with measured results, demo video

## Decisions

| Decision | Why |
|---|---|
| ASP.NET Core, React, PostgreSQL | Builds on existing .NET skills and adds PostgreSQL |
| One modular application, no microservices | No benefit at this size |
| Gemini free tier, `gemini-3.5-flash-lite`, behind an interface | No cost. Chosen by our test set: it accepted no planted values |
| The model quotes its evidence, and code checks it | A model that is wrong often still says it is sure |
| The agent saves a clear quote alone, a person handles the rest | The owner's choice. The manager sees the original message and a warning before approving |
| The model with tools never sees supplier text | A malicious message then has nobody to talk to |
| A quote from a photo or PDF always needs a person | Code cannot check the copied text against the picture, and the test found a misread digit |
| Files are kept in PostgreSQL | One backup and the same isolation. Move to object storage if there are many |
| A small background worker, not Hangfire | One repeating job, and all it needs to know is in the data. Running it twice is harmless |
| A price more than 10% from the 30-day median is a warning, not a score | A person decides. The agent does not draft it. See `docs/COMPARISON.md` |
| Alerts are worked out on each visit, not stored | An alert cannot outlive its reason |
| A newer message blocks approving that supplier's older price | The price may have changed |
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

- The test messages for the AI are ours. Collect real ones, with names removed and permission, before claiming real-world accuracy.
- Reading a message can take up to about 40 seconds when Gemini is slow, and an agent run up to 100. The user waits on the page. Move runs to the background later.
- When the same number means two things in a message ("10 tonnes ... valid 10 hours"), the quantity goes to a person even though it is clear. Safe, but it costs time. Using the unit next to the number would fix it.
- Alerts are only inside the app. Nobody gets an email.
- "Sending" a request to suppliers only records it, and officers paste the answers. No email or WhatsApp yet.
- A supplier's "thank you" counts as a new message. An officer has to save the quote again to clear it.
- MediatR is in the PRD but not used yet. Newer versions have a commercial licence, so check the terms before adding it.
- Before deployment: store ASP.NET data-protection keys permanently, or every restart signs everyone out. Behind a proxy, configure forwarded headers, or the sign-in limit counts all users as one address.
- A manager can create and deactivate users, but not reactivate them or reset a password.
- Before deployment: ask ask@thmanyah.com whether serving Thmanyah Sans from a public site is fine. The licence allows websites, but also forbids letting visitors extract the font file.
- The one-minute decision target in the PRD has not been measured with real people yet.

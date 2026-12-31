# Mowared: Product Requirements (v0.1, draft)

An AI procurement agent for Egyptian contractors. It collects supplier quotes, compares them fairly, and prepares a purchase for a manager to approve. **It never buys anything itself.**

Based on the [Monsters Gate brief](https://monstersgate.com/dungeon/briefs/procurement-agent-for-contractors). All suppliers, prices and messages are mock data.

## Problem

Contractors buy steel, cement, bricks and ready-mix from 20+ suppliers, and prices can change daily. Quotes arrive as chat messages, photos and PDFs, and are retyped into Excel. Three things go wrong:

- Quotes expire before the manager sees them.
- Prices are not comparable: some include VAT or delivery, others do not.
- Nobody tracks which suppliers deliver on time.

## Users

| Role | Main job | Can approve? |
|---|---|---|
| Site engineer | Requests materials | No |
| Procurement officer | Sends RFQs, corrects unclear extractions | No |
| Manager | Approves, rejects, or asks for another round | **Yes** |
| Agent (not a user) | Sends RFQs, reads quotes, compares, drafts | **Never** |

## Main flow

1. An engineer requests an item, quantity, site and deadline.
2. The agent sends an RFQ to matching suppliers over a mock channel.
3. Replies arrive. The agent extracts the fields; low-confidence ones go to the officer.
4. The system calculates landed cost and score. The agent explains the recommendation.
5. The agent prepares a **draft**.
6. The manager decides. Only an approval turns the draft into a purchase order.

## Requirements

**R1. Approval cannot be bypassed**
- The agent has four tools only: `send_rfq`, `parse_quote`, `compare`, `draft_po`. There is no approve tool.
- Issuing a purchase order requires a recorded approval by a signed-in manager. This is enforced in domain code and the database, not in the prompt.
- Supplier messages are treated as data. Automated tests send malicious quotes and confirm nothing is approved.

**R2. Measurable extraction**
- Fields: supplier, item, unit price, unit, currency, quantity, VAT included, delivery cost, delivery date, validity, payment terms.
- Output is validated against a JSON Schema. A missing value stays empty and is never guessed.
- A labelled test set of 50+ messy Arabic and English quotes reports accuracy per field.

**R3. Fair comparison**
- Calculated by ordinary code, never by the model:
  `landed cost = quantity x unit price before VAT + VAT + delivery`
- Units are normalised (طن, كيلو). The VAT rate is configurable, 14% by default.
- Score combines cost, delivery date and supplier reliability. The manager sees each part.
- Expired quotes cannot be recommended.

**R4. Price changes**
- Each quote shows a validity countdown and is re-requested before it expires.
- A price history chart per material, with an alert when a quote is far from the recent market.

**R5. AI cost and reliability**
- The model sits behind an interface: Gemini in the running app, a fake model in automated tests.
- Invalid output is retried a limited number of times, then sent to a person.
- Every call logs tokens, latency and estimated paid-tier cost, even while on the free tier.

**R6. One-minute decision**
- One screen shows the recommendation, comparison table, warnings and actions. The agent's reasoning is one click away.
- Arabic (right to left) and English interface.

**R7. Audit and isolation**
- Every message, extraction, edit and decision is saved in an append-only log, exportable per purchase.
- Each contractor's data is isolated. Tests confirm one cannot read another's prices.

## Success targets

These are goals, not results. The README will publish what we actually measure.

| Measure | Target |
|---|---|
| Approvals caused by malicious quotes | 0 |
| Cross-contractor data leaks in tests | 0 |
| Accuracy on price, unit and VAT fields | 95% or more |
| Accuracy across all fields | 90% or more |
| Time for a manager to decide | Under 1 minute |

## Technology

| Part | Choice |
|---|---|
| Backend | ASP.NET Core (.NET 10), EF Core, MediatR, as one modular application |
| Frontend | React, TypeScript, Tailwind CSS |
| Database | PostgreSQL |
| Background jobs | A .NET background service |
| AI | Gemini free tier; exact model chosen by running our test set |
| Quality | xUnit, GitHub Actions, Docker Compose |

**Free-tier limits:** Google may use free-tier content to improve its products, so only mock data is ever sent. Request limits vary by project, so calls are queued and test-set results are cached.

## Not in version 1

Real WhatsApp, real suppliers, payments, voice notes, a mobile app, microservices.

## Milestones

1. **Foundation:** database design, sign-in, roles, contractor isolation.
2. **Full flow without AI:** request, manual quotes, comparison, approval, purchase order, audit log.
3. **AI:** text extraction, agent tools, test set, malicious-quote tests.
4. **Expansion:** images and PDFs, price history, expiry and alerts.
5. **Launch:** deployment, README with measured results, demo video.

## Open questions

1. Score weights. Proposed: cost 60%, reliability 25%, delivery date 15%.
2. Should large purchases need two approvals? Proposed: not in version 1.

# Database design

PostgreSQL, 16 tables. Every table except `contractors` has a `contractor_id`.

```mermaid
erDiagram
    contractors ||--o{ users : employs
    contractors ||--o{ sites : has
    suppliers ||--o{ supplier_materials : sells
    materials ||--o{ supplier_materials : "sold by"
    sites ||--o{ material_requests : needs
    materials ||--o{ material_requests : "requested in"
    users ||--o{ material_requests : creates
    material_requests ||--o{ rfqs : "sent as"
    suppliers ||--o{ rfqs : receives
    rfqs ||--o{ supplier_messages : "answered in"
    supplier_messages ||--o| message_files : "sent as"
    rfqs ||--o{ quotes : "answered by"
    supplier_messages |o--o{ quotes : "source of"
    quotes ||--o{ purchase_drafts : "prepared as"
    purchase_drafts ||--o| decisions : "decided by"
    users ||--o{ decisions : makes
    decisions ||--o| purchase_orders : "if approved"
    purchase_orders ||--o| deliveries : "arrives as"
    material_requests |o--o{ audit_entries : "history of"
    users |o--o{ audit_entries : "acts in"
```

## Why it looks like this

**A draft, a decision and a purchase order are three tables, not one table with a status.**
With a `status` column, one wrong `UPDATE` approves a purchase. Here an order has a foreign key to a decision, and that key includes the decision's kind. An order pointing at a rejected decision cannot be saved.

**Foreign keys include `contractor_id`.**
A normal key would accept an RFQ from contractor A to a supplier of contractor B. `(contractor_id, supplier_id)` makes that impossible.

**A draft copies the price from the quote.**
If the supplier sends a corrected quote later, the record of what the manager approved stays the same.

**Missing quote fields are `NULL`.**
`NULL` means "the supplier did not say". A quote with missing terms cannot become a draft until a person completes it.

**A quote remembers its message and who recorded it.**
`recorded_by` is `Agent` when no person checked the quote. Such a quote must point to the message it came from, so the manager can always compare the two.

**What happened to a message is worked out, not stored.**
A message is open until a quote covers it. No status column can go wrong. An open message blocks the agent's draft, and blocks the approval of an older price from the same supplier.

**A photo or PDF has its own table.**
Otherwise loading a list of messages would load megabytes. The message keeps the text that the AI copied, which is empty if it could not be read. Files live in PostgreSQL, so one backup and one set of rules covers everything. With many files, object storage would be cheaper.

**Alerts and usual prices are worked out, not stored.**
An alert disappears when its reason does.

**A renewal is an RFQ with a mark.**
`is_renewal` means that only one supplier was asked, because their price was about to expire. It never counts as a round for everyone.

**Suppliers and materials belong to one contractor.**
This repeats some data, but prices and delivery history can never mix.

## Who enforces each rule

| Rule | C# | Database |
|---|---|---|
| Only an active manager decides | `Decision` constructor | `check_decision` trigger |
| No approval of an expired quote | `Decision` constructor | `check_decision` trigger |
| No order without an approval | `PurchaseOrder` constructor | Foreign key and check |
| One decision per draft, one order per request | | Unique indexes |
| An automatic quote has a source message | `Quote` constructor | Check, and a foreign key to the same RFQ |
| A quote from a file needs a person | `Quote` constructor | |
| Files are images or PDFs of at most 5 MB | `MessageFile`, from the first bytes | Checks |
| No approval while the supplier has written again | `ApprovalService`, under the lock | |
| Messages, files, quotes, drafts, decisions, orders, deliveries and audit never change | No setters | `write_once` triggers |
| Rows never link across contractors | Constructors | Composite foreign keys |
| A contractor changes only its own rows | `SaveChanges` guard, and `contractor_id` in every update | Row-level security |
| A contractor reads only its own rows | EF Core query filters | Row-level security |

## Two database logins

| Login | Used by | Can do |
|---|---|---|
| Owner (`mowared`) | Migrations and demo data only | Everything |
| App (`mowared_web`) | The running API | Read and add its own contractor's rows, change a few columns. No deletes, no table changes |

On every connection the API tells PostgreSQL which contractor it works for. Row-level security then hides all other rows, even from raw SQL. With no contractor set, nothing is visible.

Before sign-in the contractor is unknown. One function, `find_sign_in`, returns two ids for one exact email. A second function, `list_contractor_ids`, tells the renewal worker which contractors exist, by id only. The worker then handles them one at a time under the normal rules. These two are the only ways past row-level security.

## Known limits

- The API is trusted to set the right contractor on its connection. Someone who could run any SQL through the app login could set a different one, or add a manager.
- The database trusts the `decided_at` time and manager id it is given. The API must take both from the server clock and the signed-in user, never from the request body.
- Prices and quantities keep 4 decimals. The domain refuses more instead of rounding.
- Only EGP quotes can become a draft.

## Run the tests

```powershell
docker compose up -d
dotnet test
```

To use another server, set `MOWARED_TEST_DB` to its connection string without a database name. Tests create and drop their own database.

# Database design

PostgreSQL, 13 tables. Every table except `contractors` has a `contractor_id`.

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
    rfqs ||--o{ quotes : "answered by"
    quotes ||--o{ purchase_drafts : "prepared as"
    purchase_drafts ||--o| decisions : "decided by"
    users ||--o{ decisions : makes
    decisions ||--o| purchase_orders : "if approved"
    users |o--o{ audit_entries : "acts in"
```

## Why it looks like this

**A draft, a decision and a purchase order are three tables, not one table with a status.**
With a `status` column, one wrong `UPDATE` approves a purchase. Here an order has a foreign key to a decision, and that key includes the decision's kind. An order pointing at a rejected decision cannot be saved.

**Foreign keys include `contractor_id`.**
A normal key would accept an RFQ from contractor A to a supplier of contractor B. `(contractor_id, supplier_id)` makes that impossible.

**A draft copies the price from the quote.**
If the quote is corrected later, the record of what the manager approved stays the same.

**Missing quote fields are `NULL`.**
`NULL` means "the supplier did not say". A quote with missing terms cannot become a draft until a person completes it.

**Suppliers and materials belong to one contractor.**
This repeats some data, but prices and delivery history can never mix.

## Who enforces each rule

| Rule | C# | Database |
|---|---|---|
| Only an active manager decides | `Decision` constructor | `check_decision` trigger |
| No approval of an expired quote | `Decision` constructor | `check_decision` trigger |
| No order without an approval | `PurchaseOrder` constructor | Foreign key and check |
| One decision per draft, one order per request | | Unique indexes |
| Drafts, decisions, orders and audit never change | No setters | `write_once` triggers |
| Rows never link across contractors | Constructors | Composite foreign keys |
| A contractor changes only its own rows | `SaveChanges` guard, and `contractor_id` in every update | Not yet |
| A contractor reads only its own rows | EF Core query filters | Not yet |

## Known limits

- Isolation of reads and updates lives in EF Core only. Raw SQL skips it, and so does EF Core's `Reload`. PostgreSQL row-level security is the planned second layer.
- The database trusts the `decided_at` time and manager id it is given. The API must take both from the server clock and the signed-in user, never from the request body.
- The owner of the tables can disable triggers. The deployed app must connect with a separate, less powerful database user.

## Run the tests

```powershell
docker compose up -d
dotnet test
```

To use another server, set `MOWARED_TEST_DB` to its connection string without a database name. Tests create and drop their own database.

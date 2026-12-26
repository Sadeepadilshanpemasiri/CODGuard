# Database schema

SQLite version 7. Migration files [001 through 007](CODGuard.Infrastructure/Migrations/) define the schema, with entity mappings in [GuardDbContext.cs](CODGuard.Infrastructure/GuardDbContext.cs).

Tables have integer primary keys. Version-1 entities have CreatedUtc and UpdatedUtc, status histories record CreatedUtc, and shipment lines link to their timestamped shipments. Foreign keys restrict deletion. Inventory and status history have nullable links where applicable. Unique indexes protect business identifiers. Money uses exact INTEGER minor units, with nonnegative checks for ordinary amounts and signed storage for reported adjustments and expected corrections. LKR 2,990.99 is stored as 299099.

| Table | Purpose / relationships |
|---|---|
| BusinessProfiles | Business and owner contact details |
| Users | Local owner metadata, references BusinessProfiles |
| Settings | Unique per business, language/theme/currency/timezone/backup path |
| Customers | Customer identity/contact |
| Products | Unique SKU, unit cost and price |
| InventoryTransactions | Product quantity movement |
| Orders | Customer, unique order number, status |
| OrderItems | Order and product, quantity, price and cost snapshots |
| CourierCompanies | Unique courier name, contact |
| CourierRateRules | Courier, region and fee |
| Shipments | Order, courier, courier/tracking unique pair, COD amount/status |
| ReconciliationBatches | Courier, unique courier/reference pair |
| ReconciliationRecords | Batch and shipment, unique pair, reported COD and fees |
| SettlementPayments | Courier, unique courier/reference pair and amount |
| SettlementAllocations | Payment and shipment, unique pair and allocated amount |
| Returns | Shipment, reason and return fee |
| Expenses | Category, description and amount |
| AuditLogs | Event, entity type and entity ID |
| SchemaVersions | Unique applied migration version |

One order can have many shipments. A shipment can have many settlement allocations and a payment can cover many shipments. Shipment lifecycle validation is provided by Phase 2. Matching courier identity and allocation caps are part of Phase 3 reconciliation. Initial real setup writes profile, user, settings and optional courier records, plus a local audit event. Sample records are created only by explicit demo setup.

## Version 2 additions

| Table | Fields and behavior |
|---|---|
| Customers | Normalized phone, alternate phone and normalized alternate phone, district, city, notes |
| Products | Category, variant, supplier, reorder level, active flag, image BLOB |
| Orders | Business date, customer/delivery snapshots, channel, payment method, discount, delivery and actual courier charges, advance, notes, unique nonempty import reference, managed flag |
| OrderItems | SKU, name and variant snapshots, existing unit cost and price snapshots |
| InventoryTransactions | StockDelta, ReservedDelta, nullable order and shipment links |
| CourierCompanies | Delivery/return/COD fee, settlement days, notes |
| Shipments | Settlement status, fee overrides, dispatch/delivery/return timestamps, expected settlement date |
| ShipmentLines | Links allocated quantity to shipment and order item |
| StatusHistories | Order, optional shipment, kind, previous/current status, note and UTC timestamp |

Settlement payments and allocations are protected against update and deletion by database triggers. Status history and ledger entries are saved with the business transactions. Duplicate detection uses normalized phone and case-insensitive SKU comparison.

The migration backfills version-1 customer and product snapshots, derives the order date from creation time, and maps old ledger quantity to stock delta. It retains existing statuses and marks version-1 records as historical using Managed=false because they have no recorded allocation history.

Version 3 adds CustomerAddresses with a unique named address per customer, delivery address, district, city and UTC timestamps. The existing profile address retains its role as the primary address.

## Version 4 — Statement and bank ledgers

| Table | Purpose |
|---|---|
| StatementMappings | Unique courier/name/type, header-name mapping JSON, CSV date format |
| StatementBatches | Courier/type, SHA-256 file fingerprint (unique), filename, size, source headers, mapping, import UTC |
| StatementRecords | Original row number, source values JSON, tracking/waybill/order identifiers, dates/status, separate nullable monetary fields, duplicate hashes, immutable matching proposal, review state and approved shipment |
| StatementDecisions | Timestamped transition, verified shipment and reviewer reason |
| BankReceipts | Explicit confirmation, courier, positive minor-unit credited amount, bank reference, credited date, evidence and confirmation time |
| BankAllocations | Positive portion of confirmed receipt assigned to shipment and reason |
| BankReceiptReversals | Unique original receipt link and reversal reason/time |
| BankAllocationReversals | Unique original allocation link and reversal reason/time |
| ExpectedAdjustments | Signed minor-unit adjustment to a shipment, reason/time and unique optional reversal link |

CourierCompanies gain DeductDeliveryFee, DeductReturnFee, DeductCodFee and SettlementToleranceMinor. Shipments gain corresponding deduction snapshot flags. Migration defaults are deducted and zero tolerance for existing records. Actual fee values are unchanged.

Database triggers protect source fields, batch metadata, decisions, bank receipt/allocation history, and expected adjustments from update/deletion. Statement state is updated in the same transaction as its append-only decision. Filtered unique approval keys prevent the same transaction reference/type/shipment from being approved twice. Bank allocation triggers enforce same courier, active receipt and available funds. Receipt reversal requires active allocations to be reversed. Active bank reference uniqueness allows a corrected replacement after the original receipt is reversed.

The original ReconciliationBatches, ReconciliationRecords, SettlementPayments and SettlementAllocations remain in place. The Phase 3 ledger does not infer bank confirmation from legacy values. Legacy allocation amounts are displayed separately for review.

## Version 5 financial management

- `Expenses` adds economic and payment dates, optional order and shipment links, a reference, local attachment data (up to 10 MB), recorded-cost payment classification and reversal status. The migration derives the local expense date from the original creation timestamp and leaves payment unconfirmed.
- `Returns` adds return and refund dates, tracking, actual forward fee, packaging, refund, repair, assessment and dispute notes. Earlier return dates and disposition are read from shipment timestamps and existing inventory movements when available.
- `ReturnLineInspections` stores each shipment product's sellable, damaged, lost, pending and unsellable quantities. The application validates their total against shipped quantities. Changes to available stock append to `InventoryTransactions` in the same write transaction.
- `FinanceRevisions` stores before/after snapshots and reasons for saved expense and return changes. SQLite protects revisions from updates and deletion. Attachment revisions retain names and fingerprints. The current attachment bytes are held on the expense row.

## Version 6 commercial preferences

`CommercialSettings` has one row per workspace, storing optional logo bytes, thermal width, date/number display formats, default courier, backup interval and retention, report logo preference, and optional salted lock verifier. License and trial state are installation-local files outside SQLite. Backup snapshots include the full database and its attachments. [Migration](CODGuard.Infrastructure/Migrations/006_Commercial.sql)

The initializer obtains a SQLite write transaction, applies migrations 1 through 4 as required and records each applied version atomically. Successive startups skip recorded migrations. Both fresh and upgraded workspaces are covered by tests.


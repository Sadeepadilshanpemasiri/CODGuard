# Architecture

## Projects

| Project | Responsibility |
|---|---|
| CODGuard.Core | Entities and exact LKR money conversion |
| CODGuard.Application | Workspace and logging contracts, profile validation and dashboard summary |
| CODGuard.Infrastructure | EF Core SQLite context, transactional versioned migrations, workspace persistence, local diagnostic logs |
| CODGuard.Desktop | WPF shell, view model, commands, localized resources and dependency composition |
| CODGuard.Tests | xUnit foundation integration and domain tests |

References flow Desktop → Infrastructure → Application → Core. Desktop composes dependencies using Microsoft.Extensions.DependencyInjection. The presentation layer binds WPF controls to observable view model state and commands. Persistence uses a short-lived EF context per operation.

## Decisions

- ADR 001 — .NET 10 LTS and WPF target Windows x64. Native controls support keyboard input and offline use.
- ADR 002 — One business workspace per local Windows user. Separate SQLite files isolate demo and real records. A marker selects the demo file. A named mutex prevents two UI instances in the same Windows session.
- ADR 003 — Money uses decimal at calculation boundaries and signed 64-bit minor units in storage. The conversion rejects fractional cents and overflow.
- ADR 004 — Schema changes are ordered embedded SQL migrations executed through the EF SQLite connection in a transaction with a write lock and recorded in SchemaVersions. Version 1 contains explicit SQLite constraints. Add a new immutable migration for future changes and update EF mapping together with the migration. Databases with newer schema versions are rejected. EF uses explicit table names and foreign key mappings.
- ADR 005 — Setup and demo seed are transactional. Settings and audit entries save together. Business settings persist in the selected workspace. The demo marker is written after the demo transaction commits.
- ADR 006 — Local structured JSON-lines logs record event, timestamp, level and exception type/stack frames. Avoid PII and SQL values in logs. The dispatcher closes the application on an unexpected fatal error.
- ADR 007 — Localization uses neutral English and Sinhala/Tamil satellite resource files. UI text is refreshed through WPF dynamic resources. The saved language and theme are restored at startup. Language translation quality and font coverage require native-speaker review.
- ADR 008 — ClosedXML is used for Phase 2 Excel processing. Phase 4 renders analytics with native WPF.
- ADR 009 — Pin SQLitePCLRaw.bundle_e_sqlite3 3.0.5 to resolve a patched native SQLite version after NuGet audit flagged the default transitive version. Verified native SQLite 3.53.4 and an audit with no vulnerable packages.
- ADR 010 — Version 2 adds order/customer snapshots, shipment and settlement state, status history, courier overrides, and stock/reservation deltas. All mutations use the active workspace and EF transactions. Existing version-1 orders without inventory allocations remain historical.
- ADR 011 — Inventory is an append-only movement ledger. Reservation updates reserved stock, dispatch changes both stock and reservation, and quality disposition controls returned sellable stock. Validated transitions and transactions prevent repeated deductions.
- ADR 012 — CSV and ClosedXML XLSX share mapped import validation. Preview executes the same commands in a transaction that is rolled back. Each record or multi-line order group uses a savepoint. Formula cells and formula-like CSV values are rejected, and exports escape formula prefixes.
- ADR 013 — Phase 2 WPF module view models reuse the existing shell and theme resources. DataGrid virtualization and 50-row order pages limit UI rendering costs. Native WPF FlowDocuments use the Windows print dialog.
- ADR 014 — New fulfillment currently reserves and dispatches the entire saved order in a shipment. Shipment-line allocations and the existing relational schema permit future split shipments. Legacy shipments remain visible without invented stock movements.
- ADR 015 — Version 3 adds separate named customer delivery addresses. A saved order continues to use its delivery snapshot if the customer later edits an address.
- ADR 016 — Version 4 separates statement batches/records and match decisions from new explicitly confirmed bank receipts/allocations and reversals. Existing Phase 1/2 settlement tables remain immutable historical data with no inferred bank confirmation. Shipment settlement state now derives from confirmed bank allocations and expected net.
- ADR 017 — Courier defaults capture deduction treatment individually for delivery, returns and COD fees. Shipment flags snapshot those terms. Expected balance corrections and their reversals are append-only. Shipment fee-treatment corrections record before/after values and reasons in status history.
- ADR 018 — Statement source SHA-256 fingerprints prevent repeated file import. Normalized record hashes and transaction/shipment keys prevent duplicate active remittances. Raw fields and original metadata are immutable. Approved/reversed/rejected matches use a timestamped decision history. Batch approval revalidates current matches inside a write transaction.
- ADR 019 — Bank confirmations require explicit evidence, credited date and a unique active bank reference. The same-courier allocation cap is validated in the service and SQLite. Immutable reversal rows restore available balances without deleting original receipts or allocations. Expected remittance, reported net and confirmed allocations use separate aggregation paths.
- ADR 020 — The Phase 3 importer reuses the bounded CSV/XLSX parser, runs file reading, preview and import on background tasks under a modal WPF window, and returns results through the owning dispatcher. Preview performs no financial mutations. Recovery aggregates sources by shipment in a coherent SQLite transaction, without per-shipment database queries.
- ADR 021 — Phase 4 extends existing expense and return tables and stores attachments in SQLite. Expense edits and reversals, return cost corrections and inspection revisions commit with their audit history. Stock corrections append movements and must preserve available inventory.
- ADR 022 — Profitability and cash transactions use separate event dates in a single analytics read transaction. Recovery is reused for current COD balances. The dashboard uses native WPF drawing and controls with the existing theme resources. [Financial model](FINANCIAL_MODEL.md)
- ADR 023 — Report definitions feed Excel and WPF-based PDF rendering. Native WPF text shapes locally installed script fonts before page rasterization. Reports and print previews use the same dates and financial sources as the underlying modules.
- ADR 024 — SQLite online snapshots are validated against a clean migration schema. Restore migrates a staged database, creates a safety copy, then applies the staged snapshot. An encrypted backup uses .NET AES-GCM and PBKDF2. The user supplies its password.
- ADR 025 — The desktop app receives a public verification key at build time. RSA-PSS verification, Windows current-user-protected trial state and backend business-write checks protect commercial access while preserving read operations. The issuer CLI has no reference from the customer project. [Commercial operations](COMMERCIAL_OPERATIONS.md)

All record timestamps are UTC; the configured business timezone is Asia/Colombo. Future time-based workflows should convert UTC timestamps to the business timezone at presentation and reporting boundaries.


# Development progress

## Phase 1 — Foundation

**Implemented and verified on Windows 11 x64 with .NET 10.0.100.**

- Five projects and .NET 10 solution.
- EF Core mapping, 19-table SQLite schema, versioned transactional migration runner.
- Native WPF navigation, two-step onboarding, settings, theme and resource switching.
- Local database-backed dashboard, optional isolated sample data and exit-demo behavior.
- Local structured logs and error handling.
- Initial xUnit tests and all seven requested documentation files.

## Verification

| Check | Result |
|---|---|
| Dependency restore | Successful for all five projects |
| Release solution build | Successful, zero warnings and zero errors |
| xUnit suite | 7 passed, 0 failed, 0 skipped |
| SQLite initial schema | 19 tables, integrity and foreign key checks passed |
| Native SQLite | 3.53.4 |
| Native WPF integration | Window construction and layout at 1366×768 and 800×560, onboarding, validation, courier, dashboard, localization, dark theme, future-phase navigation and demo exit passed |
| Settings after process restart | Profile, language and theme restored in a second native .NET 10 process |
| Normal executable startup | ApplicationStarted logged and empty version-1 business database initialized with integrity OK |
| NuGet vulnerability audit | No vulnerable packages reported for any project |
| Dependency licenses | 44 distinct NuGet packages inventoried from resolved package metadata |

Initial SDK download attempts timed out or reset. The SDK archive was subsequently fetched in validated segments, checked against Microsoft's content checksum and extracted into the ignored `.sdk` directory. Initial restore flagged an affected SQLite native dependency. The project now explicitly references SQLitePCLRaw.bundle_e_sqlite3 3.0.5, which resolves SQLite 3.53.4 and passes the restore audit.

Native smoke checks used a temporary harness referencing the actual desktop project and real persistence services, with isolated test data. The built Windows executable also started successfully using the workspace-local runtime and initialized an empty business database in the normal local application directory. Manual interactive visual inspection, high-DPI behavior, native-speaker translation review, Windows 10 verification and low-end device performance benchmarking remain pending.

## Phase 2 — Core business operations (0.2.0)

Implemented:

- Orders with generated numbers, local business dates, customer/address snapshots, multi-product lines, price/cost snapshots, discounts, delivery charges, courier charges, advances, payment methods and COD or credit balances. Saved drafts are editable and searchable with date, status, courier and sales-channel filters. Order table pages contain 50 records.
- Customer creation, editing and search, normalized Sri Lankan telephone numbers, duplicate detection, alternate phone, primary and reusable named delivery addresses, local order history, delivered/returned counts, returned-order review alerts and outstanding credit balances.
- Products with unique SKU per variant, category, image, price, supplier, reorder level and active state. Inventory uses stock/reservation movement deltas, transactional reservation/release and dispatch, purchase and adjustment records, and explicit whole-shipment or per-product return-quality dispositions.
- Editable courier profiles, name-only templates and rates from the business, per-shipment charge overrides and pending shipment corrections. Separate order, shipment and settlement statuses, timestamped history and immutable settlement payment/allocation triggers.
- Mapped CSV/XLSX import with template download, preview using rollback, per-record or grouped-order savepoints, duplicate detection, rejected row reasons and results. CSV/XLSX exports neutralize formula prefixes.
- Native invoice, packing slip and dispatch manifest documents through Windows printing. The dashboard reads saved operational counts.
- Phase 1 settings, themes, localization and isolated demo workspaces retained. Future modules remain marked by phase.

| Verification | Result |
|---|---|
| .NET 10 restore and Release build | Successful, 0 warnings and 0 errors |
| Automated tests | 23 passed, 0 failed, 0 skipped |
| Database upgrades | Version 1 to 3 and fresh initialization tested |
| SQL and resource checks | 22 tables, integrity and foreign keys passed; 71 matching keys in each language |
| NuGet vulnerability audit | No vulnerable packages reported |
| Third-party license inventory | 52 resolved packages reviewed |
| WPF integration | All five Phase 2 views constructed and exercised with real SQLite persistence, theme/language switching and layout at 1366×768 and 800×560 |
| Printable documents | Invoice, packing slip and manifest content and WPF pagination checked in the temporary native smoke harness |

## Known limits

- New managed fulfillment uses one active shipment for the full order. The relational model supports multiple shipments, and partial fulfillment is a future workflow. Version-1 records without stock history remain historical.
- Credit balances show unpaid amounts based on stored order advances. Subsequent credit collections and courier settlement reconciliation have separate future workflows.
- Primary customer fields and product metadata/stock are supported by the spreadsheet formats. Additional addresses and product image files are maintained through the module screens.
- Spreadsheet imports read the first worksheet of XLSX files and limit source files to 25 MB, 10,000 data rows and 100 columns.
- The original translated shell and preferences remain localized. New Phase 2 detailed forms, status/error text and print documents currently use English. Translation review remains planned.
- Physical printer output, interactive file selection, Windows 10, high-DPI and low-spec performance tests require further manual verification.

Phase 2 uses version-3 schema migrations. No commercial installer or final release has been produced.

## Phase 3 — Courier COD reconciliation and settlement recovery (0.3.0)

Implemented:

- Generic CSV/XLSX courier statement import, selectable courier/type/date format, persistent named header mappings, SHA-256 source fingerprints, original row metadata and preview of exact, verified-reference, suggested, unmatched, duplicate, invalid and ambiguous records.
- Same-courier deterministic tracking and verified external reference matching, manual review and reasoned approval, transactional batch approval and audit history, statement reversals without altering bank receipts. Negative remittance rows are independently reviewed as adjustments.
- Expected net calculations using shipment COD and fee-treatment snapshots, separate withheld/paid-separately fees, comparison tolerance, auditable expected-net and fee-policy corrections.
- Independent user-confirmed bank receipts with reference, credited date and evidence, same-courier multi-shipment allocation, overpayment visibility and append-only receipt/allocation reversals. Legacy allocations remain visible as unverified history.
- Dedicated recovery dashboard with expected, reported, confirmed allocated, outstanding, overdue, partial and review amounts, courier totals, aging, filters, bank receipt scope and unallocated balances. Printable and exportable neutral courier payment inquiries.
- Optional demo-only synthetic acceptance fixture and clearly labeled generic synthetic statement samples. Existing Phase 1 and 2 navigation, data, themes and workspace isolation remain.

| Synthetic acceptance scenario | Expected (LKR) | Confirmed (LKR) | Outstanding (LKR) |
|---|---:|---:|---:|
| Shipment A | 4,700.00 | 4,700.00 | 0.00 |
| Shipment B | 2,850.00 | 2,500.00 | 350.00 |
| Shipment C | 5,600.00 | 0.00 | 5,600.00 |
| Total | 13,150.00 | 7,200.00 | 5,950.00 |

The synthetic fixture and exact amounts were verified by xUnit and the native WPF recovery screen. Additional migration, malformed-file, matching, allocation, overpayment, reversal and performance results are recorded in TESTING.md.

| Verification | Result |
|---|---|
| .NET 10 dependency restore and Release build | Passed, 0 warnings and 0 errors |
| Automated tests | 40 passed, 0 failed, 0 skipped (23 existing and 17 new) |
| Database and resource checks | 31 tables, integrity and foreign keys passed; 72 matching labels per language |
| Upgrade | Version 1 to 4 and version 3 to 4, including legacy payment preservation |
| Native WPF | Recovery, statement history, asynchronous mapped preview, match decisions, receipt allocations, synthetic dashboard and inquiry pagination passed |
| 10,000 CSV rows | Preview 1.031 s, atomic import 3.620 s, batch approval 2.192 s, recovery 0.354 s |
| 2,000 XLSX rows | Preview 4.340 s, atomic import 1.682 s |
| NuGet vulnerability audit | No vulnerable packages reported |

## Phase 3 scope limits

- Courier and bank connections are offline manual records/imports. Actual proprietary courier-specific formats require supplied sample files; current templates are generic.
- Bank confirmation means the user's explicit verification against their own bank evidence. Original Phase 1/2 settlement amounts lack such evidence and are separate unverified records.
- Expected fees use shipment snapshots and jurisdiction-neutral deductions. Courier fees that exceed collectible COD are displayed as a separate fee liability. Expense accounting, return-loss analysis and profitability remain Phase 4.
- Statement source metadata and parsed row values are retained rather than copying the source file itself. Exact duplicate files remain blocked after reversal; correct a reviewed match or enter a separately referenced adjustment. Preview mapping must be reviewed before committing.
- XLSX imports use the first worksheet; both formats have the existing bounded import limits. The preview and import run in the background. Bulk approval is transactional and may briefly block the page for a large batch.
- Phase 3 detailed screens and reports currently use English. Existing localized shell and preferences remain active. Native print document construction/pagination was tested; physical printing, native file-dialog interaction, Windows 10 and high-DPI/low-end devices still require manual verification.

Phase 3 introduced schema version 4. See README.md for upgrade instructions.

## Phase 3 follow-up verification

- Recovery now tracks whether a shipment requires investigation independently of its monetary exposure. Fully paid shipments with conflicting delivery status remain visible in the investigation filter and courier payment inquiry, with exact balances preserved.
- Regression coverage now includes 41 passing automated tests. The Release build passed with 0 warnings and 0 errors, the NuGet vulnerability audit was clear, and the native WPF smoke passed including the zero-balance conflict inquiry and the synthetic LKR 13,150 / 7,200 / 5,950 acceptance totals.
- The 10,000-row CSV and 2,000-row XLSX performance tests passed again. Latest measurements are recorded in TESTING.md.

This follow-up remains within Phase 3 and uses the existing version-4 schema.

## Phase 4 — Profit analytics, expenses and return loss (0.4.0)

- Expense categories, dated payments, optional order/shipment links, local evidence attachments, duplicate detection, audited corrections and reversals.
- Return tracking, actual costs, dated refunds, loss preview, per-product inventory inspection and auditable stock corrections. Damaged and pending units stay out of available stock while awaiting disposition.
- Profit, recorded cash, COD aging, courier cohorts, product and channel contribution, linked advertising ratios, transaction drill-down and deterministic offline alerts. [Financial model](FINANCIAL_MODEL.md)
- Schema version 5 extends the existing expense and return tables. Upgrade coverage includes versions 1, 3 and 4. The application retains earlier order, stock and reconciliation records.

The Release build passed with zero warnings and errors. All 54 automated cases passed, including the earlier 41. The exact return loss examples were LKR 500 for inspected sellable stock and LKR 1,400 for unsellable stock. [Verification](TESTING.md)

Phase 4 analytics use current records grouped by event date. Historical as-of reconstruction, complete bank balances and advertising attribution beyond explicit order links are outside this model.

## Phase 5 — Reporting, data protection and commercial tools (0.5.0)

- Fourteen report types with date filtering, previews, PDF and Excel exports. Added thermal receipts and 4 × 6 labels alongside A4 invoices, packing slips and dispatch manifests. Print jobs use Windows printer selection.
- Manual, scheduled and encrypted backups, automatic rotation, staged restore with validated schema and safety copy, protected data export, deliberate workspace deletion, workspace lock and privacy-safe diagnostics.
- Separate license generator, build-time public-key provisioning, signed license import, optional installation binding and 30-day trial. Expired or invalid licensing keeps historical views, exports and backups available.
- Added offline help, copyable WhatsApp templates, and English, Sinhala and Tamil resources for static labels and selected runtime messages. Remaining English fallbacks and native-speaker review are documented. [Commercial operations](COMMERCIAL_OPERATIONS.md)
- Schema version 6 adds commercial settings. Earlier operational and financial workflow tests remain in the regression suite. [Verification](TESTING.md)

Production activation requires the issuer’s public key. Physical printers, Windows 10 and high-DPI testing remain pending. Phase 6 verification is recorded below.

## Phase 6 — Version 1.0.0 release candidate

- Added background processing and cancellation in both import dialogs, XLSX decompressed size validation, schema version 7 query indexes, and original product icon.
- Ran the isolated large-workspace test and the entire regression suite. All 62 tests passed. Release build: zero warnings and errors. No vulnerable dependencies reported. [Measured verification](TESTING.md)
- Created self-contained x64 publishing and installer scripts, searchable English user manuals, release notes and owner-review legal drafts. Production signing and issuer-key provisioning remain owner-dependent.
- Generated `artifacts/CODGuard_LK_v1.0.0` with the 1.0.0 installer, portable ZIP, source ZIP, documentation and SHA-256 manifest. Verified isolated installation, same-version reinstall and uninstall. Native self-contained smoke and archive CRC checks passed.

Release status: pilot candidate with pending production gates. [Known limitations](KNOWN_LIMITATIONS.md)

## 1.1.0 — Device approval and update channel

The desktop now requires a device-specific signed business license. The owner tool provisions a Windows-protected signing key outside the repository, issues licenses and records approvals. The client checks the specified GitHub Releases feed and verifies signed update manifests and installer hashes. The WPF dashboard and shared control styles have been refreshed. [Owner guide](DEVICE_APPROVAL_AND_UPDATES.md)


# Testing

## Automated suite

Run with .NET 10 and restored packages.

```powershell
dotnet test CODGuard.slnx -c Release
```

The seven xUnit tests cover:
- Exact decimal-to-minor-unit conversion, fraction rejection and overflow.
- Idempotent database creation and empty summary.
- Business settings, language and appearance persistence on reopening a workspace.
- Explicit demo isolation and persistence of exit-demo state, including reopening demo mode without duplicate seed records.
- Invalid onboarding validation.
- SQLite foreign key enforcement.
- Multiple shipments and settlement allocations with exact integer storage.

Tests create temporary databases and do not use the user's application data.

## Actual results

Environment: Windows 11 x64 (10.0.26100) and workspace-local .NET SDK 10.0.100.

```powershell
& .\.sdk\dotnet.exe restore CODGuard.slnx
& .\.sdk\dotnet.exe build CODGuard.slnx -c Release --no-restore
& .\.sdk\dotnet.exe test CODGuard.slnx -c Release --no-build --no-restore
& .\.sdk\dotnet.exe list CODGuard.slnx package --vulnerable --include-transitive
```

- Restore succeeded with NuGet auditing enabled after upgrading the SQLite bundle from the vulnerable transitive version.
- Release build succeeded with **0 warnings, 0 errors**.
- xUnit: **7 passed, 0 failed, 0 skipped** (2 seconds reported by VSTest).
- Vulnerability audit reported no vulnerable packages for all five projects.
- Python SQLite independently executed the embedded SQL, confirmed 19 tables, and passed integrity and foreign key checks. It also verified two shipments per order, two payments allocated to one shipment, exact integer sum, and rejection of a missing foreign key, fractional minor units and a blank business name.
- XML parsing and resource-key parity succeeded for the WPF markup and all 66 localized labels in each language.

## Native Windows integration smoke

An isolated .NET 10 STA harness referenced the real desktop assembly and initialized the WPF application resources, main window, view model, SQLite workspace and logging. It used temporary database files and two separate process invocations.

Passed in the first process:
- First-launch wizard and required-name validation.
- Onboarding step progression and empty workspace creation with initial courier.
- Dashboard counts, saving dark theme and Tamil resource selection, and Sinhala resource selection.
- Navigation to every future-phase module and availability status.
- Window measurement and layout at 1366 × 768 and 800 × 560 device-independent units.
- Demo workspace creation and exit with real persistence.

Passed in the second process:
- Business profile, Tamil language and dark theme restored from the first process.
- Native engine returned SQLite 3.53.4.

The normal Release executable was also launched with the local SDK runtime selected. It recorded ApplicationStarted and created the real workspace at the normal local application data location. Independent inspection confirmed schema version 1, zero business profiles, zero orders, no demo marker and a successful SQLite integrity check. The startup test process was then stopped, leaving the workspace ready for first-launch onboarding.

## Remaining manual Windows checks

- Visually inspect the interface in an interactive session.
- Confirm keyboard navigation, focus indicators, scrolling, text clipping and actual display at 100%/125%/150% scaling.
- Exercise the native folder picker interactively and verify the layout on supported Windows 10 editions.
- Review Sinhala/Tamil translations with native speakers and measure startup/memory use on low-end machines.
- Exercise unexpected startup failure messaging using a disposable workspace with an invalid or newer schema.

These interactive and device-specific checks remain pending. Commercial release testing is scheduled for Phase 6.

## Phase 2 automated verification

Environment: Windows 11 x64, workspace-local .NET SDK 10.0.100, SQLite 3.53.4.

Commands:

```powershell
& .\.sdk\dotnet.exe restore CODGuard.slnx
& .\.sdk\dotnet.exe build CODGuard.slnx -c Release --no-restore
& .\.sdk\dotnet.exe test CODGuard.slnx -c Release --no-build --no-restore
& .\.sdk\dotnet.exe list CODGuard.slnx package --vulnerable --include-transitive
```

Results: restore successful, Release build successful with 0 warnings and 0 errors, xUnit **23 passed / 0 failed / 0 skipped**, vulnerability audit clear for all five projects.

Phase 1 regression coverage remains included. Additional tests cover:

- Exact subtotal, cost, discount, delivery, advance, COD and payment-method validation.
- Multi-item order creation, edited draft snapshot and historical price/cost preservation.
- Reservation, release, re-reservation, dispatch, invalid transitions, duplicate deductions and stock adjustment limits.
- Restocked, damaged and mixed per-product returns, required quality checks and atomic rollback of an invalid return group.
- Pending shipment overrides, distinct settlement status, dispute and immutable historical settlement records.
- Atomic failed multi-product reservation, concurrent reservations that cannot oversell, and failed bulk dispatch.
- Phone normalization and duplicate customer detection plus reusable delivery addresses and independent order snapshots.
- Customer duplicate detection during import preview and commit, rejection of formulas, XLSX numeric handling, safe CSV export, grouped order imports and rejected group rollback.
- Fresh schema initialization and version-1 upgrade to version 3 preserving old customer data.

## Phase 2 native WPF smoke

A temporary STA harness referenced the actual Release desktop project and used isolated database files. It showed the window off screen and exercised onboarding, customer and address saving, product and inventory saving, courier profile editing, order creation and address snapshot, actual COD totals, shipment status display, dashboard counts, future-phase navigation, light/dark themes, language switching and window layout at 1366×768 and 800×560. It instantiated the import window and per-product return quality editor. The harness checked all three printable FlowDocument types for order content and nonempty pagination.

The first visual run identified a TwoWay checkbox binding on a read-only stock property, which was corrected and the native smoke passed on rerun. A genuine rendered order-screen image from the isolated smoke was inspected, and date formatting, order-detail navigation and theme contrast were refined.

Independent SQLite execution of all three migration scripts confirmed 22 tables, a successful integrity check and no foreign-key violations. Both WPF markup and all three localization files parsed successfully, with 71 resource keys in each language.

Physical printer output, interactive native dialogs, manual keyboard/accessibility checks, supported Windows 10 devices and high-DPI/low-spec performance tests remain pending. Detailed new business forms use English; existing localized shell and preferences are retained.

## Phase 3 automated verification

Windows 11 x64, workspace-local .NET SDK 10.0.100, SQLite 3.53.4. The suite covers 23 Phase 1/2 regression tests and 17 Phase 3 tests.

```powershell
& .\.sdk\dotnet.exe restore CODGuard.slnx
& .\.sdk\dotnet.exe build CODGuard.slnx -c Release --no-restore
& .\.sdk\dotnet.exe test CODGuard.slnx -c Release --no-build --no-restore --logger 'console;verbosity=detailed'
& .\.sdk\dotnet.exe list CODGuard.slnx package --vulnerable --include-transitive
```

Actual final results: restore succeeded; Release build succeeded with **0 warnings and 0 errors**; xUnit **40 passed, 0 failed, 0 skipped** (34.8 seconds reported by VSTest). Vulnerability audit reported no vulnerable packages for any of the five projects.

Phase 3 tests verify:

- Exact normalized tracking within courier scope, verified external order reference, ambiguous tracking collisions and review-only suggestions.
- Duplicate file fingerprints and record/payment keys, including signed adjustments in mixed remittance reports.
- Multiple and partial reported payments, independent confirmed bank receipts, multi-allocation and overpayment handling, allocation caps and duplicate bank references.
- Separate withheld/paid-separately fees, unexpected deductions, adjustment and comparison precision, delivery status conflict without automated status changes.
- All four overdue aging buckets and exact outstanding amounts.
- Atomic failure of batch approval on a stale match, cross-courier rejection, match and bank reversals, corrected receipt replacement, expected correction reversal and retained audit.
- Malformed XLSX and CSV, formula rejection and saved mapping profile round trip.
- Exact synthetic scenario: 1,315,000 expected minor units, 720,000 confirmed and 595,000 outstanding, with 35,000 for B and 560,000 for C.
- Version-3 upgrade with legacy settlement allocation retained and excluded from bank confirmation.

Independent SQLite execution applied migrations 1–4 and verified 31 tables, integrity OK and no foreign-key violations. WPF XML and all 72 resource keys per language parsed with key parity.

## Phase 3 measured large-file performance

Measured with isolated temporary SQLite files on the development machine (Intel Core i5-11400H, 6 cores/12 logical processors, 7.7 GiB usable RAM). Times vary with machine load. These are elapsed service-test times excluding fixture generation.

| Synthetic statement | Read + preview | Atomic import | Batch approval | Recovery aggregation |
|---|---:|---:|---:|---:|
| CSV, 10,000 rows | 1.031 s | 3.620 s | 2.192 s | 0.354 s |
| XLSX, 2,000 rows | 4.340 s | 1.682 s | — | — |

Both tests verified all rows persisted. The CSV case verified exact reported totals with zero bank-confirmed money. Preview/import run in a background task in the statement dialog. The aggregation was optimized after initial measurements to avoid large shipment-ID comparisons.

## Phase 3 native smoke and limitations

An isolated temporary .NET 10 STA harness referenced the actual Release desktop project, displayed the window off screen and exercised the synthetic acceptance dashboard, actual XLSX import and verified/manual approval, audited decisions, independent bank receipt allocations, asynchronous mapped preview, inquiry document content and pagination, Phase 2 navigation and Phase 4 availability. Layout was checked at 1366×768 and 800×560 and in dark/light themes, with Sinhala/Tamil navigation resources. A rendered recovery image from the isolated demo was visually inspected.

Initial tests exposed a malformed-XLSX source stream lock and an incorrectly constructed test fixture. The reader now owns and disposes its input stream, and the test fixture supplies its order item. The first native preview smoke also identified a dispatcher continuation problem; the asynchronous dialog now schedules UI work on its owning dispatcher. All relevant checks passed after these corrections.

Actual courier statement formats require customer-supplied samples. Physical printing, manual native file-picker interaction, comprehensive keyboard/accessibility testing, Windows 10 and low-spec/high-DPI tests remain pending. No live bank or tracking integration is used.

## Phase 3 follow-up verification

Added a regression test for a fully paid shipment with a conflicting delivery status. The shipment remains in the Requires investigation filter with zero outstanding and zero investigation amount, while a fully paid shipment without discrepancies stays outside that filter. The native WPF smoke also verified that the conflicting shipment appears in the actual inquiry selection and printable document.

The subsequent restore and Release build passed with 0 warnings and 0 errors. All **41 tests passed** (23 Phase 1/2 and 18 Phase 3) in 34.7 seconds, and the NuGet vulnerability audit remained clear. The native WPF smoke passed again, including the original exact synthetic acceptance values.

The large-file tests were rerun during the follow-up verification, with the native smoke running concurrently for part of the test run.

| Synthetic statement | Read + preview | Atomic import | Batch approval | Recovery aggregation |
|---|---:|---:|---:|---:|
| CSV, 10,000 rows | 1.354 s | 5.369 s | 4.574 s | 1.041 s |
| XLSX, 2,000 rows | 2.534 s | 1.728 s | — | — |

## Phase 4 verification

The .NET 10 Release build succeeded with **0 warnings and 0 errors**. All **54 xUnit cases passed** with zero failures or skips, including the 41 Phase 1–3 cases. The NuGet audit reported no vulnerable packages across five projects. A separate check applied all five migrations to SQLite and confirmed 33 tables, database integrity and foreign key consistency. The three shell languages have 72 matching resource keys.

- Profit tests cover historical COGS, cash versus delivered revenue, received COD reversals, linked advertising, period boundaries, and unavailable averages and ratios.
- Expense tests cover attachments, duplicate references, separate expense and payment dates, edits, reversals and payment of previously recorded courier fees. A version-4 upgrade retains the original expense amount without creating a payment.
- Returns tests cover refund treatment, pending inspection, stock correction, repairable damage, written-off inventory, and historical Phase 2 stock movements. The two requested loss examples returned exactly LKR 500 with the product recovered and LKR 1,400 with the product written off. The post-delivery return test preserved confirmed settlement evidence.
- An isolated native WPF smoke exercised expense creation and history, the return calculator and inspection save, stock changes, profitability and cash amounts, the chart, a summary-card click and transaction drill-down. It checked light/dark themes, Sinhala/Tamil shell navigation, 1366×768 and 800×560 layouts and earlier module navigation. A dependency-copy issue in the temporary harness was resolved by using the built app's dependency manifest, and the rerun passed.

Manual attachment file-dialog interaction, Windows 10, high-DPI and low-end performance are pending. Phase 4 detailed forms use English. The smoke used isolated synthetic records.

## Phase 5 verification

The final .NET 10 Release build succeeded with **0 warnings and 0 errors**. All **60 automated cases** passed, including the 54 Phase 1–4 cases. NuGet reported no vulnerable packages in the six-project solution. Independent validation applied all migrations and confirmed 34 tables, SQLite integrity and foreign key consistency.

| Check | Verified result |
|---|---|
| Excel reports | Exact numeric row and total cells. Unicode business and expense text round-tripped. Formula-like notes remained literal text. |
| Native reports | A 45-row expense report produced two PDF pages with running headings and page numbers. The displayed total was LKR 5,555.25. Native navigation and report previews passed. |
| Sinhala and Tamil | WPF rendered both scripts in the PDF business header and transaction rows. The installed Nirmala UI collection covers the test text and reports fsType 0x0008. The PDF contains raster pages and no embedded Windows font. |
| Localization resources | 72 shell keys and 579 commercial keys matched across English, Sinhala and Tamil. Native navigation and selected report/backup views were exercised at 1366 × 768 and 800 × 560. |
| WAL backup and restore | An encrypted snapshot restored expense data and attachment bytes while WAL mode was active. The prior database was preserved in a separate safety backup. Reopening preserved the business name and records. |
| Backup rejection and rotation | Wrong passwords, modified encrypted payloads, corrupt SQLite input, changed preview fingerprints and unexpected schema objects were rejected. Rotation preserved manual copies. |
| Offline license | A signed test license was accepted after expiry. Modified payload and wrong installation ID were rejected. Read-only history and backup access remained after expiry while service writes and commit imports were blocked. |
| Customer build | An isolated Desktop build embedded a test public PEM. Its output contained no private-key PEM marker, private-key file or License Generator executable. The normal development build is configured without a production issuer key. |
| Workspace lock | Incorrect password rejected. Correct password verified and allowed deliberate removal. |

The native smoke ran against an isolated workspace. Physical printer output, printer tray/cutter behavior, native-speaker review and exhaustive translation of generated messages, Windows 10 and high-DPI behavior remain pending.

## Version 1.0.0 release candidate

The Release solution build succeeded with zero warnings and errors. All 62 tests passed (30.6 seconds in the detailed full run), including the 60 earlier cases, a large synthetic workspace and cancellation rollback. NuGet reported no vulnerable packages across six projects. No production database was used.

The isolated release fixture seeded 1,000 customers, 500 products, 10,000 orders and 10,000 shipments across three couriers. It included 5,000 delivered shipments, 2,500 returns, 2,500 dispatched parcels, expenses and refunds. The test verified independent expected amounts, duplicate statement and bank-reference rejection, partial allocation, full workflow creation/reservation/dispatch/return, backup, restore and reopen. The earlier tests cover signed licensing, old schema upgrades, Unicode exports and encrypted backups.

Measured on the development Windows x64 machine, build 26100 (Windows 11 24H2), with approximately 7.7 GiB physical memory. The following service timings are from the full test suite and include concurrent test load. Initialization includes isolated setup. These are elapsed measurements, not minimum device requirements or launch-time guarantees.

| Operation | Measured |
|---|---:|
| Fresh workspace creation and setup | 3.193 s |
| Synthetic bulk seed | 17.061 s |
| Analytics calculation | 0.905 s |
| Database backup | 0.201 s |
| Validated restore | 0.547 s |
| Workspace reopen | 0.005 s |
| 10,000-row CSV preview | 0.887 s |
| 10,000-row CSV commit | 3.149 s |
| 10,000-row batch approval | 1.729 s |
| 10,000-row recovery aggregation | 0.258 s |
| 2,000-row XLSX preview / commit | 1.852 s / 2.382 s |

Cancellation is cooperative and checks before commit, allowing the import transaction to roll back accepted rows. Initial XLSX parsing and individual database calls may complete before cancellation takes effect. The application applies a 128 MiB decompressed workbook size limit and a 4,096-entry limit before opening XLSX packages.

The self-contained native STA harness used .NET 10.0.16, isolated setup and 45 synthetic expenses. It reported 5.053 seconds through setup and first rendered window, and 190 MiB process working set at that point. It verified reports, multipage PDF, Sinhala/Tamil rendering, two window sizes, new import cancellation controls and prior module navigation. No dedicated cold-start measurement of the production EXE was taken.

Inno Setup compiled the installer. A temporary-directory install, same-version reinstall and uninstall succeeded with exit code zero on Windows build 26100. The installer log confirmed per-user uninstall registration and Start Menu shortcut creation. No app launch against the production workspace was performed. Installation file version was 1.0.0. The uninstaller removed the installed QA executable. The default setup does not include a business database or a data-removal entry. Cross-version installer upgrade with an actual user's database and standard non-administrator verification on a separate account remain manual gates.

The installer is unsigned. The self-contained desktop output includes native SQLite and the English, Sinhala and Tamil resource assemblies. The portable and source ZIPs passed CRC checks and excluded database, license and private-key file types. A SHA-256 manifest covers the delivered files. Issuer production-key provisioning, certificate signing, a clean Windows 10 machine, device printing and high-DPI testing remain pending.

## 1.1.0 verification

Release build with the owner's public verification key succeeded with zero warnings and errors. All 64 automated cases passed. Additional tests reject unbound and other-device licenses, reject copying an approved license to another device, and verify signed update discovery, version checks, HTTPS requirements, tampered manifests and installer content hashes. Tests use isolated synthetic device identities and a fake HTTP feed. A real owner-generated local-device license was separately signature-verified.

An isolated WPF smoke rendered the redesigned dashboard in light and dark mode at 1366×768 and exercised navigation (Orders, Recovery, Profit, Reports and Backup) at 800×560. Actual GitHub release publication and downloading from the live release remain pending.

## 1.2.0 trial and owner portal

Release build completed without warnings or errors. All 65 tests passed. The new scenario covers owner-issued activation, a second trial rejection for the same device in the portal ledger, 14-day expiry, local date rollback after expiry, and paid upgrade on the same device. The full solution NuGet audit reported no vulnerable packages. The Windows distribution uses the existing issuer key. The portal was built and packaged separately. Live Entra sign-in, Azure Key Vault and phone approvals require a hosted deployment and production portal public key.


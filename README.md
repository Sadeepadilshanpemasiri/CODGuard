# CODGuard LK

**Know Your Profit. Recover Your Money.**

Offline Windows desktop application for Sri Lankan COD sellers. Version 1.2.0 adds owner-issued trials to device-bound activation. [Owner guide](DEVICE_APPROVAL_AND_UPDATES.md) · [Phone portal deployment](OWNER_PORTAL_DEPLOYMENT.md)

## Build and run

Install the [.NET 10 SDK for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0), or use the workspace-local SDK in `.sdk` if present. The project uses WPF and targets supported Windows 10 and Windows 11 x64 installations. Internet access is needed to acquire the SDK and restore NuGet packages for development. The application itself works locally.

From this directory in PowerShell:

```powershell
dotnet restore CODGuard.slnx
dotnet build CODGuard.slnx -c Release --no-restore
dotnet test CODGuard.slnx -c Release --no-build
dotnet run --project CODGuard.Desktop/CODGuard.Desktop.csproj -c Release
```

On the development machine, use `& .\.sdk\dotnet.exe` in place of `dotnet` to select the installed workspace-local .NET 10 SDK.

After a successful Release build the executable is in `CODGuard.Desktop/bin/Release/net10.0-windows/CODGuard LK.exe`. The framework-dependent build needs the matching .NET Desktop Runtime. With the local SDK, launch using `& .\.sdk\dotnet.exe 'CODGuard.Desktop/bin/Release/net10.0-windows/CODGuard LK.dll'`. For the self-contained pilot installer and portable package, see artifacts/CODGuard_LK_v1.0.0 and INSTALLATION_GUIDE.md.

## First launch

1. Enter your business and owner details.
2. Select language and appearance, set a backup folder and optionally enter a courier name.
3. Create an empty workspace, or explicitly check the demo option to create an isolated sample workspace.
4. Use Settings to update your profile and save changes. Exit demo to open the real workspace.

The dashboard displays counts from the active database. Reports, Messages, Backup and Restore, and Help are available from the navigation. [Phase 5 operating guide](COMMERCIAL_OPERATIONS.md)

## Core operations

1. Register customers and create product SKUs (each variant has its own SKU).
2. Record opening stock or purchases in Inventory. Configure couriers with rates from your own agreements.
3. Create an order, select or quickly register the customer, add products, calculate totals and save the draft.
4. Select the saved draft, enter courier and shipment charges, reserve stock and dispatch. Select multiple pending orders for confirmed bulk dispatch.
5. Record shipment lifecycle changes. For returns in transit, confirm quality and select restocked or damaged disposition.
6. Select saved orders for invoice or packing slip printing, or print a pending/dispatched manifest for the current filtered page.

Customer, product and order screens provide CSV/XLSX import with downloadable templates, mapping, preview, validation and results. For order imports, repeat the same reference and header values on each product row. Import creates drafts. The Orders table is paginated (50 per page). Its export includes all filtered orders, and the manifest applies to the current page.

## Courier COD reconciliation and recovery

1. In **Money recovery**, configure each courier's default fee treatment and comparison tolerance from the actual courier agreement. Checked fees reduce expected remittance; separately paid charges are shown separately. Defaults apply to new or updated pending shipments. Correct an earlier shipment's terms with an audit reason if necessary.
2. In **COD Reconciliation**, import the courier's XLSX or CSV report. Select the courier, statement type (remittance, delivery/collection or adjustment), and CSV date format. Map columns, optionally save a named mapping profile, and preview the records.
3. Import the file for review. Approve review-free exact matches as a batch or review exceptions individually with a reason. Use the manually selected same-courier shipment for ambiguous and unmatched records after verifying its reference. Approval records the courier's reported remittance only.
4. In **Money recovery**, independently check the bank record. Confirm the credited amount, bank transaction reference, date and evidence note. A bank reference must be unique among active receipts in the workspace; include an account identifier if references repeat between banks/accounts. Allocate the confirmed receipt across one or more shipments. Unallocated bank funds remain visible separately.
5. Review outstanding, partial, overdue and excess amounts. Use signed expected corrections, shipment fee-treatment corrections, or reversals with reasons. Statement reversals preserve bank confirmations; bank receipt reversals reverse their active allocations. The original records and decision history remain visible.
6. Filter the recovery list and export or print a neutral payment inquiry for one courier. Review the actual report before using it.

The Requires investigation filter and payment inquiry also include discrepancies with no monetary exposure, such as a conflicting delivery status on a fully paid shipment. These records do not increase the investigation amount.

The generic statement template and downloadable synthetic sample are deliberately format-neutral. Use supplied real courier files with the mapping editor. Store tracking and waybill identifiers as spreadsheet text to preserve leading zeros. Excel date cells and ISO dates are accepted; for delimited date text choose the configured date format. Amounts use a decimal point with up to two decimal places. Adjustment statements and negative remittance rows require manual review as signed adjustments. Imports read the first XLSX worksheet and accept up to 10,000 data rows, 100 columns and 25 MB.

To reproduce the financial acceptance example, enter the isolated demo workspace and choose **Create synthetic example (demo only)** in Money recovery. The synthetic courier has three delivered shipments, expected LKR 13,150, confirmed LKR 7,200 and outstanding LKR 5,950. The downloadable synthetic remittance contains shipments A and B; the shorter reported B remittance remains an exception to review. Demo receipts are explicitly fictitious.

## Phase 4 workflow

1. In **Expenses**, record the expense date, category and amount. Add an actual payment date if the expense has been paid, attach evidence, and link the relevant order or shipment when available. Edit or reverse a record with an audit reason. A linked payment for a separately paid courier fee uses the existing shipment cost.
2. In **Orders**, mark the parcel Return In Transit. In **Returns**, record its arrival, reason, fees, refund and inspection quantities. Use **Calculate return loss** to preview the totals. Saving adjusts stock for the inspected sellable units. Changes to an earlier assessment require an audit reason.
3. In **Profit Analytics**, select a preset or custom date range. Select a financial card to see the contributing transactions or shipment balances. Review the trend, courier cohort, product contribution and offline alerts alongside the [financial formulas](FINANCIAL_MODEL.md).

## Phase 5 workflow

1. Open **Reports** to generate PDF and Excel files for the selected date range. Preview print documents from **Orders**.
2. Open **Messages** to prepare and copy an order or courier inquiry message. Opening WhatsApp requires confirmation.
3. Open **Backup and Restore** to save branding and report preferences, create backups, preview a restore, configure the application lock, and import a signed device license. Business editing requires approval for the displayed Device ID. [Owner guide](DEVICE_APPROVAL_AND_UPDATES.md)

## Upgrade from earlier versions

Close CODGuard LK. Before upgrading, copy the existing `business.sqlite`, optional `demo.sqlite` and `demo.mode` from the local directory below to a secure folder. If SQLite sidecar files exist, include them in the closed-app backup. Build the new version and launch normally. The migration runner applies missing schema versions through version 7 transactionally on startup for the active workspace, and migrates the other workspace when selected. Existing records and preferences are retained. Version-1 shipments with no inventory allocations are available historically. Begin managed orders for new fulfillment work.

Existing fee amounts remain intact, with deduction flags initially set to deducted and comparison tolerance zero. Review migrated shipment terms against agreements. Legacy settlement payments and allocations lack explicit bank verification and appear as historical unverified allocations; confirm actual bank records independently. No legacy amount is automatically counted as a confirmed bank receipt.

Use the matching application version when restoring a pre-upgrade backup. An older build rejects newer schemas.

## Local files

- `%LOCALAPPDATA%\CODGuardLK\business.sqlite` — real workspace.
- `%LOCALAPPDATA%\CODGuardLK\demo.sqlite` — optional demo workspace.
- `%LOCALAPPDATA%\CODGuardLK\demo.mode` — active demo selector.
- `%LOCALAPPDATA%\CODGuardLK\logs\` — daily JSON-lines diagnostic logs.

The local database includes business contact information. Phase 5 provides optional encrypted backup copies, a workspace lock and offline licensing. [Commercial operations guide](COMMERCIAL_OPERATIONS.md)

See [development progress](DEVELOPMENT_PROGRESS.md), [testing](TESTING.md), [architecture](ARCHITECTURE.md), and [licenses](THIRD_PARTY_LICENSES.md) for the current verification status.


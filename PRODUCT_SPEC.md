# Product specification

CODGuard LK helps Facebook, Instagram, TikTok, WhatsApp, home-based and small e-commerce sellers in Sri Lanka identify courier settlement gaps, returns losses, operating expenses and actual profit. Target price LKR 2,990 one-time purchase.

The desktop application uses local SQLite storage and native WPF, supports LKR and Asia/Colombo as defaults, and requires no cloud account, subscription, server or paid API for core workflows. English, Sinhala and Tamil resource sets and light/dark themes are provided in Phase 1.

## Roadmap

| Phase | Scope |
|---|---|
| 1 | Foundation, local database, setup, profile/preferences, themes, localization resources, navigation and dashboard |
| 2 | Orders, customers, products, inventory, courier profiles, dispatch, operational returns, CSV/XLSX exchange and basic print documents |
| 3 | Courier COD reconciliation and settlement recovery |
| 4 | Expenses, returns, profit analytics and business intelligence |
| 5 | Reporting, printing, localization review, backup/restore, security and licensing |
| 6 | Optimization, full testing, signed installer and commercial release |

Phase 2 adds daily business operations to the initial workspace. Courier profiles use charges from the business's own agreements. The shipment workflow records operational returns and quality disposition. Phase 3 adds local COD settlement reconciliation, confirmed bank receipt tracking and money recovery. Phase 4 adds expense and return management, profitability and offline business insights. Demo mode is opt-in and uses a separate database.

## Phase 2 operating rules

- Customer phone normalization and duplicate matching use local records. Profiles support primary and additional reusable delivery addresses, and orders preserve address snapshots. Returned-order history supplies a factual review alert.
- Products have a unique SKU per variant, and saved order lines preserve cost snapshots. Stock derives from the movement ledger.
- Orders begin as editable drafts with an automatically generated identifier. Customer/delivery details and prices are snapshots. Discounts reduce the subtotal, delivery charges increase the total, and advances reduce the balance. COD and unpaid credit are separate.
- Reservation reduces available stock, dispatch reduces on-hand stock and clears the reservation, and cancellation/release frees the reservation. Returns require a documented quality check and support both restocked and damaged quantities by product.
- Order, shipment and settlement states are separate, with timestamped history. Settlement reconciliation uses confirmed bank allocations in Phase 3.
- Each newly managed shipment covers the saved order's lines. The database supports multiple shipments per order. Partial fulfillment across multiple shipments requires a further workflow.
- Customer, product and order CSV/XLSX imports have mapped previews and per-record or grouped-order validation. Formula cells are rejected.
- Invoices, packing slips and dispatch manifests are internal printable business documents.

Courier name templates are sourced from the providers' own public sites. Templates include editable names and blank/default-zero rates for user configuration: [Prompt Xpress](https://www.promptxpress.lk/AboutUs.aspx), [Domex](https://www.domex.lk/), [Koombiyo Delivery](https://koombiyodelivery.lk/), [Pronto Lanka](https://www.prontolanka.lk/), and [Sri Lanka Post](https://slpost.gov.lk/services/speed-post-courier-tracking/?lang=en).

## UI

Native resizable Windows window, scrollable side navigation and content area, compact forms, theme-aware surfaces, teal accent, accessible contrast intent and textual phase indicators. The minimum window size is 780 × 540 device-independent units. Verify actual rendering at 1366 × 768, smaller screens and high DPI before release.

## Phase 3 operating rules

- Expected net remittance, statement-reported money and bank-confirmed money are independently derived. Expected net uses saved shipment COD, applicable withheld fees, and auditable expected adjustments. Separately paid fees are shown. Return and fee liabilities with no COD receivable do not reduce another shipment automatically.
- Match by selected courier and exact normalized tracking or waybill, then by a unique stored order number/import reference. Conflicts, local tracking collisions and suffix suggestions require review. No customer-name or phone matching.
- Reported remittance or adjustment enters totals only after explicit match approval. Collection reports contain non-additive observations. A negative net remittance row is classified as an adjustment. Short, excess, conflicting or adjustment records require manual review; importing, matching or approving a statement never creates a bank receipt.
- Bank receipt confirmation is explicit, with credited date, bank reference, positive amount and evidence note. Allocations are same-courier, capped by unallocated confirmed funds, and can span multiple shipments. Overpayment is visible on the affected shipment.
- Outstanding is the sum of positive shipment balances. Excess on one shipment does not offset another. Aging uses the configured expected settlement date and Sri Lanka local date. Configurable tolerance affects comparisons while exact money remains in storage.
- Recovery includes overdue, partially outstanding, unmatched, disputed and deduction-related review indicators. A missing row in an individual statement is not evidence of nonpayment. Inquiry documents use neutral review wording.
- Investigation amount uses the maximum flagged amount per displayed shipment plus absolute unresolved unmatched statement amounts in scope, avoiding repeated addition of multiple flags on one shipment. It is a review indicator. Unallocated confirmed bank receipts are displayed in the selected courier scope, separate from shipment filters.
- The generic CSV/XLSX mapping workflow and synthetic samples operate offline, with no live courier or bank tracking integration.

## Phase 4 operating rules

- The analytics workspace uses saved sales, costs, COD allocations and independently confirmed receipts. Profit is measured by economic event date. Recorded cash movement uses receipt and payment dates.
- Expenses support optional links and local evidence attachments. Corrections and reversals retain before and after values with reasons. A payment for an already recorded linked cost contributes to cash outflows without increasing operating expense a second time.
- Returns keep commercial costs, actual refunds, potential sale value and inventory outcomes separate. Inspected sellable quantities may return to stock. Lost and unsellable quantities are written off at saved unit cost. Damaged and pending quantities remain unresolved until reviewed.
- Courier metrics identify their dispatch cohort and date availability. Advertising ratios use explicit order links. Business alerts use deterministic rules and display their evidence and review action.

See [Phase 4 financial model](FINANCIAL_MODEL.md) for formulas and date-scope rules.

## Phase 5 operating rules

- Reports use saved business data and explicit periods. PDF and Excel share report definitions and totals. Printing opens preview and a Windows driver chooser. Labels are for internal shipping use.
- Local workspace backups preserve attachments and validate the staged snapshot before restoration. A separate safety copy preserves the previous data. Password protection is available for manual backups and protected exports.
- The offline 30-day trial and signed license control business writes. The app retains history, export and backup access when write access expires. The license generator is distributed only to the issuer.
- WhatsApp messages are copied locally or opened for a single explicit user action. The assistance workspace and privacy-safe diagnostic summary work offline. [Commercial operations](COMMERCIAL_OPERATIONS.md)


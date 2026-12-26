# Known limitations and release gates

- The 1.1.0 owner-provisioned build includes the issuer public key. Device approval is offline and cannot report live usage or revoke a previously issued license remotely. Authenticode requires a valid publisher certificate. The default artifacts are unsigned and SmartScreen behavior depends on Windows and reputation.
- The signed update channel requires actual publishing to the configured GitHub repository. Earlier 1.0.0 installations require the one-time manual upgrade. Installation of downloaded updates requires user confirmation.
- Physical printer output, Windows 10 on a supported servicing channel, and representative low-end and high-DPI devices require manual verification. Native printer selection depends on the installed Windows driver. Thermal page geometry uses logical pages rather than driver-specific cut commands.
- Some generated messages and older printing text fall back to English. Sinhala and Tamil accounting and logistics language requires native-speaker review. App-exported PDFs contain rasterized pages. Excel provides selectable report data.
- COD settlement reflects imported reports and manually confirmed receipts. The software has no live courier or bank connection. Generic statement mappings require real courier samples to validate a specific format.
- Workbook parsing cooperatively checks cancellation between stages and rows. The XLSX library's initial parsing step may have to finish before cancellation takes effect. Import files use the first worksheet and existing row and size limits.
- Backups and the active workspace are local. Plain backups inherit folder access. The optional lock protects the application interface. Use a private folder and an encrypted backup for a protected portable copy.

## Pre-launch pilot checklist

- Owner approves publisher name, license and privacy drafts, terms and support contact. Provision the production issuer public key, retain the encrypted signing key outside all distributions, and test a signed paid license from a clean installation. Apply publisher signing if available and recheck checksums.
- Verify final third-party notices, tool licensing and full release packaging against the pinned dependency versions.
- Test first launch and data migration, upgrade from a prior installed version, and uninstall/data preservation on a clean standard Windows user account. Exercise supported Windows 10 and Windows 11 configurations, screen sizes and DPI scales.
- Verify actual 58/80 mm thermal printers, A4 and 4 × 6 drivers, translations with native Sinhala and Tamil speakers, and representative real courier formats with customer-approved samples.
- Pilot using a backup of representative business data in a separate test workspace. Confirm financial totals against bank and courier records, exercise backup and restore, then collect feedback before general sales.

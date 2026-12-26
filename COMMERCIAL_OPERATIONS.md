# Phase 5 commercial operations

## Reports and documents

Reports read the local business records. Select the inclusive period before exporting. Orders and customer history use the order date; completed sales use delivery dates and sales refunds use payment dates. Settlement and inquiry reports select the delivery cohort and show current balances. Imported exceptions use settlement date, delivery date, or import date when the other dates are absent. Expenses use the incurred date and show the paid date. Inventory uses the Sri Lanka local movement date.

Excel retains Unicode text, numeric totals and print page numbers. PDF reports render WPF-shaped text and business images at 144 DPI, with repeating headings, totals and numbered pages. PDF pages are raster images, so text selection and screen-reader access use the Excel counterpart. The available Windows font is used to render Sinhala and Tamil. No Windows font files are redistributed or embedded in the PDF. The installed Nirmala UI faces contain the tested Sinhala/Tamil glyphs and declare OpenType fsType 0x0008 (editable embedding). Microsoft documents system font usage and the fsType bits. [Windows font FAQ](https://learn.microsoft.com/en-us/typography/fonts/font-faq) · [OpenType embedding flags](https://learn.microsoft.com/en-us/typography/opentype/spec/os2#fstype)

Orders opens a preview for A4 invoices, packing slips and dispatch manifests, thermal receipts using the configured 58 or 80 mm width (180 mm per logical page), and 4 × 6 inch shipping labels. A dispatch manifest uses the current page of qualifying orders. The preview opens Windows printer selection and asks before using a different reported media size. A generic shipping label is for internal use alongside the courier’s official waybill. Actual printer feeds, cutter controls, margins and driver compatibility require device testing.

## Backups and privacy

In **Backup and Restore**, choose an existing private directory or create one and save preferences. Automatic backups run at startup and every ten minutes while CODGuard LK is open, taking a backup when the daily or weekly interval is due. Rotation only removes automatic copies for the active workspace. Manual, export and safety copies remain. Scheduled backups use ordinary SQLite files. Use an encrypted manual backup for a portable protected copy. Encrypted backups are limited to 256 MB per database and require the original password. Keep it separately.

Backup uses SQLite’s online backup API, including committed WAL data and attachments stored in the database. Restore stages an isolated copy, checks SQLite integrity, foreign keys and the expected schema, and requires the same preview fingerprint. Phase 5 migrations are applied to the staged copy and a separate safety backup is written before importing into the active workspace. [Microsoft.Data.Sqlite online backup](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/backup)

For a deliberate data removal, export a protected workspace copy, then confirm the typed deletion phrase. This clears the active workspace while existing exports and backups remain under your control. Active database files are stored in the Windows current-user application directory with access for that user, Administrators and SYSTEM. The optional application lock applies to the selected workspace and stores a salted password verifier. It is a local interface lock. Windows administrators and users with filesystem access may access local files. The live database has no application-level disk encryption. The support summary contains application, operating system and schema information. Review it locally before sharing.

The WhatsApp feature prepares an editable message. Copying leaves it on the Windows clipboard. Opening a chat requires confirmation and passes the selected phone number and message to WhatsApp. The user sends the message from WhatsApp. [WhatsApp Click to Chat](https://faq.whatsapp.com/5913398998672934)

## License activation and transfer

Version 1.1.0 uses mandatory device approval. Follow the current [owner guide](DEVICE_APPROVAL_AND_UPDATES.md). The following trial procedure describes the earlier 1.0.0 build.

The trial begins on first launch and lasts 30 Sri Lanka calendar days. The price target is LKR 2,990 for a perpetual version 1 Business license. In Backup and Restore, review the installation identifier and import the signed `.codguard` license file. A signed license can optionally be tied to that installation. Expiry and failed verification disable business operations that write data. Historical views, exports and backups remain available, alongside workspace recovery and preference controls.

Keep the signed file. Reinstall on the same Windows user profile with the same application state and import it again if necessary. Unbound licenses can be imported on a replacement computer under the commercial transfer terms. For a bound license, send the new installation ID and existing license ID to the issuer for a replacement. License state is stored separately from business backups. Offline installation binding is based on the local Windows user’s installation identity, not a hardware attestation. An offline build cannot immediately revoke transferred licenses or independently verify clock or operating-system state.

### Developer-only issuing

Build the generator separately and run it in an interactive terminal. Use a private storage location outside the repository and all release staging folders.

```powershell
dotnet run --project CODGuard.LicenseGenerator -- keygen D:\Private\issuer.cgkey D:\ReleaseInputs\issuer-public.pem
dotnet run --project CODGuard.LicenseGenerator -- issue D:\Private\issuer.cgkey "Business name" D:\Issued\customer.codguard unbound
dotnet build CODGuard.Desktop -c Release -p:CODGuardPublicKey=D:\ReleaseInputs\issuer-public.pem
```

Replace `unbound` with the installation GUID if binding is required. Store the encrypted signing key and its recovery copy securely. Customer deployment includes only the Desktop output and the verification public key embedded at build time. The generator and signing key stay with the issuer. The default development build works in trial mode and needs the issuer’s public key for paid activation. Test licenses use ephemeral keys. Document any issuer key change before distributing updates, because earlier licenses use the original key.

## Localization review

English, Sinhala and Tamil share shell and commercial resource catalogs. The static forms, report headings, status labels and message templates use resources where mapped. Some generated validations, discrepancy details, financial explanations, date-specific strings and older print text still fall back to English. Keep canonical stored values in English for matching and data compatibility. Add corresponding catalog entries for display or message translations and check their resource-key parity. Sinhala and Tamil strings require native-speaker review, particularly accounting and logistics terminology.


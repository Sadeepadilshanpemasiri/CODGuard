# CODGuard LK 1.2.0

Version 1.2.0 adds a free 14-day trial issued only after an owner approves the customer's Device ID. When the trial expires, business editing stops and the customer retains read-only access. A paid license restores editing on the same workspace. The separate phone approvals portal needs private hosting and the portal public key embedded in a customer build before live use. [Deployment guide](OWNER_PORTAL_DEPLOYMENT.md)

Version 1.1.0 adds required device-bound activation, an owner approval utility, a signed GitHub update channel, and a refreshed native WPF interface. The first upgrade from 1.0.0 is manual. The owner approves the Device ID and issues its signed license. [Owner guide](DEVICE_APPROVAL_AND_UPDATES.md)

This candidate includes local order and inventory operations, courier statement reconciliation, independent bank receipt confirmation, returns and profit analytics, PDF and Excel reports, backup and restore, and offline licensing. Spreadsheet imports run in the background and allow cooperative cancellation before commit. The release adds schema version 7 query indexes and self-contained x64 packaging.

See `TESTING.md` for actual QA and package verification. The bundled build configuration identifies issuer-key and signing status. Review the release gates before distributing a production installer.

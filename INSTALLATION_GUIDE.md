# CODGuard LK 1.1.0 installation guide

Use the x64 Windows installer. Check its SHA-256 against the supplied manifest and review the signature status before launching. An unsigned pilot installer can trigger Windows reputation warnings. Install only from a source you trust. The installer runs per user and offers a Start Menu shortcut and an optional desktop shortcut. The self-contained distribution includes the .NET desktop runtime and SQLite.

1. Close CODGuard LK and verify a backup before upgrading an existing workspace.
2. Run `CODGuard_LK_Setup_v1.1.0.exe` and follow the wizard. Launch from Start or the finish screen.
3. Copy the Device ID on the activation screen and send it to the owner. Import the signed license the owner supplies. Open the previous workspace or complete setup for a fresh one.

For the portable edition, extract the complete ZIP and run `CODGuard LK.exe` from the extracted folder. The portable build also uses `%LOCALAPPDATA%\CODGuardLK` for its workspace. Each Windows user has a separate workspace. Uninstall removes installed application files and shortcuts. Business data, trial state and backups are retained. Use the application’s explicit export and deletion workflow if you intend to remove active records.

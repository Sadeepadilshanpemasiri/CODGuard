# CODGuard LK device approvals and updates

For request-only trials and phone approvals introduced in 1.2.0, see [Phone approvals and request-only trials](OWNER_PORTAL_DEPLOYMENT.md).

## Approve a device

The customer installer shows a Device ID on its activation screen. Ask the customer to copy that ID and send it to you. Open the separate owner tool `CODGuard.LicenseGenerator.exe`, enter the customer/business name and Device ID, and save the signed `.codguard` license. Send only that license file to the customer. They import it in the activation screen or in Backup and Restore.

The customer build requires a device-bound license for business writes. Unapproved fresh installations stop at activation. Existing workspaces can open read-only for history, reports and backups. The approval tool lists licenses you have issued. Because approval is offline, this list records issued licenses; it does not track live usage or provide remote revocation.

Device IDs derive from the Windows installation identifier and the SMBIOS system UUID when available. Copying the license to a different device fails verification. Replacement hardware, OS reinstallation, virtual machine clones and deliberate modification can affect this identifier. Issue a replacement license for legitimate device changes. No offline licensing system can guarantee prevention of all copying or tampering.

The issuer key is stored outside the project and release archives in `%LOCALAPPDATA%\CODGuardIssuer`. Its private bytes are protected by Windows current-user data protection. Only the public PEM is used by the customer build. Preserve an encrypted recovery copy using the owner tool's CLI:

```powershell
.\CODGuard.LicenseGenerator.exe owner-export 'D:\PrivateBackup\CODGuard-recovery.cgkey'
```

Keep recovery key and password private. On recovery, the password-encrypted key can be used with the conventional `issue` and `manifest` commands. Do not send the owner tool, key or approval history to customers.

## Deliver updates

The app automatically checks the configured GitHub feed on startup and approximately every six hours while open. Users can also check from the top of the window. A newer release is offered only when the signed manifest verifies under the issuer public key. The download must match the signed byte count and SHA-256 digest. The installer is offered after verification and user confirmation. The app makes a safety backup before quitting for installation. Users may continue using the offline app if GitHub is unavailable.

The feed expects `update-manifest.json` attached to the latest published release in `Sadeepadilshanpemasiri/CODGuard`. GitHub needs an initial commit before you can tag a release. Build each new three-part version with the issuer public key trusted by installed copies. Once the phone portal is live, also pass the portal public PEM with `-PortalPublicKey` so customers can import phone-issued licenses.

```powershell
.\ReleaseTools\Publish.ps1 -PublicKey "$env:LOCALAPPDATA\CODGuardIssuer\issuer-public.pem"
```

Run the update preparation script after the installer build finishes. Use an owner-tool build with the `verify-manifest` command. For the existing 1.2.0 desktop build, supply the same public PEM used to build it with `-PublicKey`. Future builds record this PEM in `Developer_Documentation` and the script uses that copy by default.

```powershell
.\ReleaseTools\Prepare-Update.ps1 `
  -ReleaseDirectory '.\artifacts\CODGuard_LK_v1.2.0' `
  -OwnerTool '.\artifacts\CODGuard_Owner_Tool_ReleaseOps\CODGuard.LicenseGenerator.exe' `
  -PublicKey "$env:LOCALAPPDATA\CODGuardIssuer\issuer-public.pem" `
  -Notes 'Request-only 14-day trial licenses'
```

The script checks the original build checksum, signs the manifest using your Windows-protected owner key, then verifies the signature, installer hash, version and GitHub URL. For `1.2.0`, attach both files from `artifacts\CODGuard_GitHub_Update_v1.2.0` to a draft release tagged `v1.2.0`. Publish it as the latest release after both assets are attached. Check for updates from an older installation to verify the live feed. For the next release, bump the Desktop project version and repeat. Older 1.0.0 installations require a one-time manual installation of a version with updater support. [GitHub release instructions](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)

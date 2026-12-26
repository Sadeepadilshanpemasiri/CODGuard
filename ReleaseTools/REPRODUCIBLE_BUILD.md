# Rebuild CODGuard LK 1.0.0

Prerequisites are Windows x64, the .NET SDK in `global.json`, Python 3 for user PDFs, and Inno Setup 6.7.4 for the installer. The pinned self-contained runtime is 10.0.16 and is restored from NuGet. Users of the published application need only Windows. Build on a repeatable toolchain with the same source, inputs, and signing configuration. Artifact timestamps and signatures can differ across builds.

```powershell
dotnet restore CODGuard.slnx
dotnet build CODGuard.slnx -c Release --no-restore
dotnet test CODGuard.slnx -c Release --no-build --no-restore
.\ReleaseTools\Publish.ps1 -Publisher 'Your publisher name' -InnoCompiler 'C:\Path\To\ISCC.exe'
```

Use `-PortableOnly` if the compiler is unavailable. Use `-OutputRoot` for a new output location when repeating the build. Supply `-PublicKey` with the issuer's public PEM. Follow the issuing and transfer procedure in `COMMERCIAL_OPERATIONS.md`. The issuer generator builds separately and is not included in customer packages.

For authenticated production assets, supply `-SigningThumbprint` from the current user's certificate store, `-SignTool` with Windows SDK SignTool and `-TimestampUrl` from the certificate provider. The script signs the desktop executable before packaging and signs the completed installer. It verifies both signatures before writing checksums. [Microsoft SignTool documentation](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool)

Inno Setup publishes its license terms and requests a commercial license from commercial users. Confirm the publisher's tool license before production distribution. [Inno Setup licensing](https://jrsoftware.org/inno-setup/purchase)

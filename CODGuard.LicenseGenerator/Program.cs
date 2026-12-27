using System.Security.Cryptography;
using System.Text.Json;
using CODGuard.Core;

try
{
    if(args.Length==0&&OperatingSystem.IsWindows())
    {
        OwnerForm.Open();
    }
    else if(args is ["owner-init"] && OperatingSystem.IsWindows())
    {
        OwnerKeys.Initialize();Console.WriteLine(OwnerKeys.PublicPath);
    }
    else if(args is ["portal-keygen",var directory] && OperatingSystem.IsWindows())
    {
        PortalKeys.Initialize(directory);
    }
    else if(args is ["portal-copy",var kind] && OperatingSystem.IsWindows() && kind is "private" or "password" or "owner-password")
    {
        PortalKeys.CopyToClipboard(kind);
    }
    else if(args is ["portal-rotate"] && OperatingSystem.IsWindows())
    {
        PortalKeys.RotatePassword();
    }
    else if(args is ["portal-export-env",var path] && OperatingSystem.IsWindows())
    {
        PortalKeys.ExportEnvironment(path);
    }
    else if(args is [var command,var customer,var id,var destination] && command is "owner-issue" or "owner-trial" && OperatingSystem.IsWindows())
    {
        if(!Guid.TryParse(id,out var device)||device==Guid.Empty||string.IsNullOrWhiteSpace(customer)||customer.Length>200)
            throw new ArgumentException("Enter a valid business name and Device ID.");
        OwnerKeys.IssueToFile(customer,device,command=="owner-trial",destination);Console.WriteLine($"Approved device {device:D}.");
    }
    else if(args is ["owner-manifest",var releaseVersion,var setupPath,var downloadUrl,var outputManifest,..var notes] && notes.Length<=1 && OperatingSystem.IsWindows())
    {
        using var file=File.OpenRead(setupPath);
        var release=new ReleasePayload(ReleaseManifest.Product,releaseVersion,downloadUrl,file.Length,Convert.ToHexString(SHA256.HashData(file)),notes.FirstOrDefault()??"Maintenance update");
        ReleaseManifest.Validate(release);WriteNew(outputManifest,OwnerKeys.Sign(release));Console.WriteLine($"Signed update manifest for {releaseVersion}.");
    }
    else if(args is ["verify-manifest",var publicPem,var manifestPath,var installerPath,var expectedVersion,var expectedUrl])
    {
        var release=ReleaseManifest.Verify(File.ReadAllText(manifestPath),File.ReadAllText(publicPem));
        if(release.Version!=expectedVersion||release.InstallerUrl!=expectedUrl)
            throw new ArgumentException("Manifest version or installer URL differs from the expected release.");
        ReleaseManifest.VerifyInstaller(installerPath,release);
        Console.WriteLine($"Verified update {release.Version}: signature, URL, size and SHA-256.");
    }
    else if(args is ["owner-export",var recoveryPath] && OperatingSystem.IsWindows())
    {
        var password=ReadPassword("Recovery key password");
        if(password.Length<14||password!=ReadPassword("Confirm password"))throw new ArgumentException("Use a matching password of at least 14 characters.");
        using var rsa=OwnerKeys.Open();WriteNew(recoveryPath,rsa.ExportEncryptedPkcs8PrivateKeyPem(password,new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc,HashAlgorithmName.SHA256,600_000)));
        Console.WriteLine("Encrypted recovery key saved. Keep it outside all customer files.");
    }
    else if (args is ["keygen", var privatePath, var publicPath])
    {
        Console.Error.WriteLine("owner-init | owner-issue <business> <device-id> <license.codguard> | owner-manifest <version> <installer> <url> <manifest.json> [notes] | owner-export <recovery.cgkey>");
        Console.Error.WriteLine("portal-keygen <local-directory> | portal-copy <private|password|owner-password> | portal-rotate | portal-export-env <path>");
        var keyFile=Path.GetFullPath(privatePath);
        if(Path.GetExtension(keyFile)!=".cgkey" || Path.GetFullPath(publicPath).Equals(keyFile,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use a distinct .cgkey for encrypted private key storage.");
        if (File.Exists(keyFile) || File.Exists(publicPath)) throw new ArgumentException("Choose unused output paths.");
        var password=ReadPassword("New signing-key password");
        if (password.Length<14 || password!=ReadPassword("Confirm password")) throw new ArgumentException("Use at least 14 characters and confirm the same password.");
        using var rsa=RSA.Create(3072);
        var parameters=new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc,HashAlgorithmName.SHA256,600_000);
        WriteNew(keyFile,rsa.ExportEncryptedPkcs8PrivateKeyPem(password,parameters));
        WriteNew(publicPath,rsa.ExportSubjectPublicKeyInfoPem());
        Console.WriteLine("Encrypted key generated. Store the .cgkey outside the project and distribute only the public PEM.");
    }
    else if(args is ["issue", var signingPath, var name, var output, ..var options] && options.Length<=2)
    {
        if(string.IsNullOrWhiteSpace(name)||name.Length>200)throw new ArgumentException("Enter a business name of up to 200 characters.");
        if(options.Length==0||!Guid.TryParse(options[0],out var installation)||installation==Guid.Empty)
            throw new ArgumentException("Supply the customer's Device ID. Every new license must be device-bound.");
        var readOnly=options.Length==2&&options[1]=="readonly";
        if(options.Length==2&&!readOnly) throw new ArgumentException("Optional edition override is readonly.");
        var license = new LicensePayload(Guid.NewGuid(), CommercialLicense.Product, name.Trim(),readOnly?"Archive":"Business",
            DateOnly.FromDateTime(BusinessRules.BusinessDate),installation,readOnly?[]:[CommercialLicense.BusinessWrite]);
        using var rsa=RSA.Create();
        rsa.ImportFromEncryptedPem(File.ReadAllText(signingPath),ReadPassword("Signing-key password"));
        var payload=JsonSerializer.SerializeToUtf8Bytes(license);
        var signature=rsa.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
        WriteNew(output,JsonSerializer.Serialize(new SignedLicense(Convert.ToBase64String(payload),Convert.ToBase64String(signature))));
        Console.WriteLine($"Issued {license.LicenseId}");
    }
    else if(args is ["manifest",var keyPath,var version,var installer,var url,var manifest, ..var extra] && extra.Length<=1)
    {
        using var file=File.OpenRead(installer);
        var release=new ReleasePayload(ReleaseManifest.Product,version,url,file.Length,Convert.ToHexString(SHA256.HashData(file)),extra.FirstOrDefault()??"Maintenance update");
        ReleaseManifest.Validate(release);
        using var rsa=RSA.Create();rsa.ImportFromEncryptedPem(File.ReadAllText(keyPath),ReadPassword("Signing-key password"));
        var payload=JsonSerializer.SerializeToUtf8Bytes(release);
        var signature=rsa.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
        WriteNew(manifest,JsonSerializer.Serialize(new SignedLicense(Convert.ToBase64String(payload),Convert.ToBase64String(signature))));
        Console.WriteLine($"Signed update manifest for {version}.");
    }
    else
    {
        Console.Error.WriteLine("keygen <encrypted-private.cgkey> <public.pem>");
        Console.Error.WriteLine("issue <encrypted-private.cgkey> <business-name> <output.codguard> <device-id> [readonly]");
        Console.Error.WriteLine("manifest <encrypted-private.cgkey> <version> <installer.exe> <https-url> <manifest.json> [notes]");
        Console.Error.WriteLine("verify-manifest <public.pem> <manifest.json> <installer.exe> <expected-version> <expected-https-url>");
        return 2;
    }
    return 0;
}
catch(Exception error) when(error is ArgumentException or IOException or UnauthorizedAccessException or CryptographicException or FormatException or InvalidOperationException)
{
    Console.Error.WriteLine(error.Message);return 1;
}
static string ReadPassword(string prompt)
{
    Console.Write(prompt+": ");
    if(Console.IsInputRedirected)throw new ArgumentException("Use an interactive terminal for signing-key passwords.");
    var chars=new List<char>();
    for(;;)
    {
        var key=Console.ReadKey(true);
        if(key.Key==ConsoleKey.Enter)break;
        if(key.Key==ConsoleKey.Backspace){if(chars.Count>0)chars.RemoveAt(chars.Count-1);}
        else if(!char.IsControl(key.KeyChar)&&chars.Count<256)chars.Add(key.KeyChar);
    }
    Console.WriteLine();return new string(chars.ToArray());
}
static void WriteNew(string path,string contents)
{
    using var stream=new FileStream(path,FileMode.CreateNew);
    using var writer=new StreamWriter(stream);
    writer.Write(contents);
}

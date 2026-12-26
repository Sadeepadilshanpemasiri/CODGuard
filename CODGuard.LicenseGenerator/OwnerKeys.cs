using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using CODGuard.Core;

[SupportedOSPlatform("windows")]
internal static class OwnerKeys
{
    public static string DirectoryPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CODGuardIssuer");
    public static string PublicPath=>Path.Combine(DirectoryPath,"issuer-public.pem");
    private static string ProtectedPath=>Path.Combine(DirectoryPath,"issuer.cgkey");
    public static void Initialize()
    {
        var directory=Directory.CreateDirectory(DirectoryPath);
        using var identity=WindowsIdentity.GetCurrent();
        var sid=identity.User??throw new InvalidOperationException("Windows account SID unavailable.");
        var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        directory.SetAccessControl(acl);
        if(!File.Exists(ProtectedPath))
        {
            if(File.Exists(PublicPath))throw new InvalidOperationException("Public key exists without its private key. Recover the original key before issuing licenses.");
            using var rsa=RSA.Create(3072);
            var secret=rsa.ExportPkcs8PrivateKey();
            try
            {
                var protectedBytes=ProtectedData.Protect(secret,null,DataProtectionScope.CurrentUser);
                using var file=new FileStream(ProtectedPath,FileMode.CreateNew,FileAccess.Write,FileShare.None);file.Write(protectedBytes);
            }
            finally{CryptographicOperations.ZeroMemory(secret);}
        }
        using var existing=Open();
        var publicPem=existing.ExportSubjectPublicKeyInfoPem();
        if(File.Exists(PublicPath)&&File.ReadAllText(PublicPath)!=publicPem)throw new InvalidOperationException("Public key differs from the Windows-protected owner key.");
        if(!File.Exists(PublicPath))File.WriteAllText(PublicPath,publicPem);
    }
    public static RSA Open()
    {
        var clear=ProtectedData.Unprotect(File.ReadAllBytes(ProtectedPath),null,DataProtectionScope.CurrentUser);
        var rsa=RSA.Create();
        try{rsa.ImportPkcs8PrivateKey(clear,out _);return rsa;}
        catch{rsa.Dispose();throw;}
        finally{CryptographicOperations.ZeroMemory(clear);}
    }
    public static string Sign<T>(T payload)
    {
        using var rsa=Open();var bytes=JsonSerializer.SerializeToUtf8Bytes(payload);
        return JsonSerializer.Serialize(new SignedLicense(Convert.ToBase64String(bytes),Convert.ToBase64String(rsa.SignData(bytes,HashAlgorithmName.SHA256,RSASignaturePadding.Pss))));
    }
    public static void RecordApproval(LicensePayload license)
    {
        File.AppendAllText(Path.Combine(DirectoryPath,"approvals.jsonl"),JsonSerializer.Serialize(license)+Environment.NewLine);
    }
    public static IReadOnlyList<LicensePayload> Approvals()
    {
        var path=Path.Combine(DirectoryPath,"approvals.jsonl");
        return File.Exists(path)?File.ReadLines(path).Select(line=>JsonSerializer.Deserialize<LicensePayload>(line)).OfType<LicensePayload>().Reverse().ToList():[];
    }
    public static void IssueToFile(string customer,Guid device,bool trial,string path)
    {
        using var gate=new Mutex(false,@"Local\CODGuardOwnerIssuance");
        try { gate.WaitOne(); } catch(AbandonedMutexException) { }
        try
        {
            if(trial&&Approvals().Any(x=>x.Installation==device&&x.Product==CommercialLicense.TrialProduct))
                throw new ArgumentException("This Device ID already received a trial from this owner tool.");
            var license=CommercialLicense.Issue(customer,device,DateOnly.FromDateTime(BusinessRules.BusinessDate),trial);
            var envelope=Sign(license);
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(file))writer.Write(envelope);
            RecordApproval(license);
        }
        finally {gate.ReleaseMutex();}
    }
}

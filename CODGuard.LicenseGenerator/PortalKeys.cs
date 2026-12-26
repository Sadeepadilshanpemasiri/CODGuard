using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

[SupportedOSPlatform("windows")]
internal static class PortalKeys
{
    private static string PrivatePath(string directory)=>Path.Combine(directory,"portal-signing.cgkey");
    private static string PublicPath(string directory)=>Path.Combine(directory,"portal-public.pem");
    private static string PasswordPath(string directory)=>Path.Combine(directory,"portal-password.dpapi");
    private static string DirectoryPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CODGuardPortalVercel");

    public static void Initialize(string requestedDirectory)
    {
        var directory=Path.GetFullPath(requestedDirectory);
        if(File.Exists(PrivatePath(directory))||File.Exists(PublicPath(directory))||File.Exists(PasswordPath(directory)))
            throw new ArgumentException("Portal key output already exists. Select an unused directory or restore the existing key pair.");
        var folder=Directory.CreateDirectory(directory);
        using var identity=WindowsIdentity.GetCurrent();
        var sid=identity.User??throw new InvalidOperationException("Windows account SID unavailable.");
        var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        folder.SetAccessControl(acl);

        var random=RandomNumberGenerator.GetBytes(32);
        var password=Convert.ToBase64String(random).TrimEnd('=').Replace('+','-').Replace('/','_');
        CryptographicOperations.ZeroMemory(random);
        using var rsa=RSA.Create(3072);
        var parameters=new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc,HashAlgorithmName.SHA256,600_000);
        WriteNew(PrivatePath(directory),rsa.ExportEncryptedPkcs8PrivateKeyPem(password,parameters));
        WriteNew(PublicPath(directory),rsa.ExportSubjectPublicKeyInfoPem());
        var protectedPassword=ProtectedData.Protect(Encoding.UTF8.GetBytes(password),null,DataProtectionScope.CurrentUser);
        using(var output=new FileStream(PasswordPath(directory),FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(protectedPassword);
        Console.WriteLine("Portal signing key created and protected for this Windows account.");
        Console.WriteLine($"Public PEM: {PublicPath(directory)}");
    }

    public static void CopyToClipboard(string kind)
    {
        string value;
        if(kind=="private")
        {
            var encrypted=File.ReadAllText(PrivatePath(DirectoryPath));
            value=Convert.ToBase64String(Encoding.UTF8.GetBytes(encrypted));
        }
        else
        {
            var clear=ProtectedData.Unprotect(File.ReadAllBytes(PasswordPath(DirectoryPath)),null,DataProtectionScope.CurrentUser);
            try{value=Encoding.UTF8.GetString(clear);}
            finally{CryptographicOperations.ZeroMemory(clear);}
        }
        Clipboard.SetText(value);
        Console.WriteLine($"Copied the Vercel {kind} secret to the clipboard. Paste it directly into the matching Secret field.");
    }

    private static void WriteNew(string path,string text)
    {
        using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        using var writer=new StreamWriter(output,new UTF8Encoding(false));
        writer.Write(text);
    }
}

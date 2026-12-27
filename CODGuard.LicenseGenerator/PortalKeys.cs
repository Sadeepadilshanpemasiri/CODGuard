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
    private static string OwnerPasswordPath(string directory)=>Path.Combine(directory,"owner-password.dpapi");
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
        var ownerPassword=Convert.ToBase64String(RandomNumberGenerator.GetBytes(36)).TrimEnd('=').Replace('+','-').Replace('/','_');
        var protectedOwnerPassword=ProtectedData.Protect(Encoding.UTF8.GetBytes(ownerPassword),null,DataProtectionScope.CurrentUser);
        using(var output=new FileStream(OwnerPasswordPath(directory),FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(protectedOwnerPassword);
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
        else if(kind=="password")
        {
            var clear=ProtectedData.Unprotect(File.ReadAllBytes(PasswordPath(DirectoryPath)),null,DataProtectionScope.CurrentUser);
            try{value=Encoding.UTF8.GetString(clear);}
            finally{CryptographicOperations.ZeroMemory(clear);}
        }
        else
        {
            var clear=ProtectedData.Unprotect(File.ReadAllBytes(OwnerPasswordPath(DirectoryPath)),null,DataProtectionScope.CurrentUser);
            try{value=Encoding.UTF8.GetString(clear);}
            finally{CryptographicOperations.ZeroMemory(clear);}
        }
        var clipboardThread=new Thread(()=>Clipboard.SetText(value));
        clipboardThread.SetApartmentState(ApartmentState.STA);
        clipboardThread.Start();
        clipboardThread.Join();
        Console.WriteLine($"Copied the Vercel {kind} secret to the clipboard. Paste it directly into the matching Secret field.");
    }

    public static void RotatePassword()
    {
        var currentBytes=ProtectedData.Unprotect(File.ReadAllBytes(PasswordPath(DirectoryPath)),null,DataProtectionScope.CurrentUser);
        string currentPassword;
        try{currentPassword=Encoding.UTF8.GetString(currentBytes);}
        finally{CryptographicOperations.ZeroMemory(currentBytes);}
        var encrypted=File.ReadAllText(PrivatePath(DirectoryPath));
        using var rsa=RSA.Create();
        rsa.ImportFromEncryptedPem(encrypted,currentPassword);
        var random=RandomNumberGenerator.GetBytes(32);
        var nextPassword=Convert.ToBase64String(random).TrimEnd('=').Replace('+','-').Replace('/','_');
        CryptographicOperations.ZeroMemory(random);
        var parameters=new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc,HashAlgorithmName.SHA256,600_000);
        var nextKey=rsa.ExportEncryptedPkcs8PrivateKeyPem(nextPassword,parameters);
        var keyTemp=PrivatePath(DirectoryPath)+".tmp";
        var passwordTemp=PasswordPath(DirectoryPath)+".tmp";
        WriteNew(keyTemp,nextKey);
        var protectedPassword=ProtectedData.Protect(Encoding.UTF8.GetBytes(nextPassword),null,DataProtectionScope.CurrentUser);
        using(var output=new FileStream(passwordTemp,FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(protectedPassword);
        File.Move(keyTemp,PrivatePath(DirectoryPath),true);
        File.Move(passwordTemp,PasswordPath(DirectoryPath),true);
        Console.WriteLine("Portal key password rotated. Update both Vercel Secret values before deploying.");
    }

    public static void ExportEnvironment(string requestedPath)
    {
        var path=Path.GetFullPath(requestedPath);
        if(!File.Exists(OwnerPasswordPath(DirectoryPath)))
        {
            var ownerPassword=Convert.ToBase64String(RandomNumberGenerator.GetBytes(36)).TrimEnd('=').Replace('+','-').Replace('/','_');
            var protectedOwnerPassword=ProtectedData.Protect(Encoding.UTF8.GetBytes(ownerPassword),null,DataProtectionScope.CurrentUser);
            using var ownerOutput=new FileStream(OwnerPasswordPath(DirectoryPath),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            ownerOutput.Write(protectedOwnerPassword);
        }
        var encrypted=File.ReadAllText(PrivatePath(DirectoryPath));
        var clear=ProtectedData.Unprotect(File.ReadAllBytes(PasswordPath(DirectoryPath)),null,DataProtectionScope.CurrentUser);
        try
        {
            var password=Encoding.UTF8.GetString(clear);
            var key=Convert.ToBase64String(Encoding.UTF8.GetBytes(encrypted));
            var ownerClear=ProtectedData.Unprotect(File.ReadAllBytes(OwnerPasswordPath(DirectoryPath)),null,DataProtectionScope.CurrentUser);
            string ownerPassword;
            try{ownerPassword=Encoding.UTF8.GetString(ownerClear);}
            finally{CryptographicOperations.ZeroMemory(ownerClear);}
            var content=$"OwnerPortal__SigningPrivateKeyBase64={key}{Environment.NewLine}OwnerPortal__SigningKeyPassword={password}{Environment.NewLine}OwnerPortal__OwnerPassword={ownerPassword}{Environment.NewLine}";
            var folder=Path.GetDirectoryName(path)??throw new ArgumentException("Choose a file path.");
            Directory.CreateDirectory(folder);
            using var output=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None);
            using var writer=new StreamWriter(output,new UTF8Encoding(false));
            writer.Write(content);
        }
        finally{CryptographicOperations.ZeroMemory(clear);}
        Console.WriteLine($"Secret import file created with Windows-user-only folder permissions: {path}");
    }


    private static void WriteNew(string path,string text)
    {
        using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        using var writer=new StreamWriter(output,new UTF8Encoding(false));
        writer.Write(text);
    }
}

using System.Security.Cryptography;
using System.Text.Json;

namespace CODGuard.Core;

public sealed record ReleasePayload(string Product,string Version,string InstallerUrl,long Bytes,string Sha256,string Notes);

public static class ReleaseManifest
{
    public const string Product="CODGuardLK-update-v1";
    public const int ManifestLimit=65536;
    public const long InstallerLimit=1024L*1024*1024;

    public static ReleasePayload Verify(string text,string publicKey)
    {
        if(text.Length>ManifestLimit)throw new ArgumentException("Update manifest is too large.");
        try
        {
            var signed=JsonSerializer.Deserialize<SignedLicense>(text)??throw new FormatException();
            var bytes=Convert.FromBase64String(signed.Payload);
            using var rsa=RSA.Create();rsa.ImportFromPem(publicKey);
            if(rsa.KeySize<2048||!rsa.VerifyData(bytes,Convert.FromBase64String(signed.Signature),HashAlgorithmName.SHA256,RSASignaturePadding.Pss))
                throw new ArgumentException("Update signature verification failed.");
            var release=JsonSerializer.Deserialize<ReleasePayload>(bytes)??throw new FormatException();
            Validate(release);
            return release;
        }
        catch(Exception ex) when(ex is FormatException or JsonException or CryptographicException or ArgumentNullException)
        {throw new ArgumentException("Update manifest could not be verified.",ex);}
    }

    public static void Validate(ReleasePayload release)
    {
        if(release.Product!=Product||!System.Version.TryParse(release.Version,out var version)||version.Build<0||version.Revision>=0||
           !Uri.TryCreate(release.InstallerUrl,UriKind.Absolute,out var url)||url.Scheme!=Uri.UriSchemeHttps||!string.IsNullOrEmpty(url.UserInfo)||
           release.Bytes<=0||release.Bytes>InstallerLimit||release.Sha256?.Length!=64||!release.Sha256.All(Uri.IsHexDigit)||release.Notes is null||release.Notes.Length>4000)
            throw new ArgumentException("Update manifest fields are invalid.");
    }

    public static void VerifyInstaller(string path,ReleasePayload release)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length!=release.Bytes||!Convert.ToHexString(SHA256.HashData(stream)).Equals(release.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Update file integrity check failed.");
    }
}

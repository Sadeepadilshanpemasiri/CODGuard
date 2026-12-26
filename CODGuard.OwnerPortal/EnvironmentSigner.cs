using System.Security.Cryptography;
using System.Text.Json;
using CODGuard.Core;

namespace CODGuard.OwnerPortal;

public sealed class EnvironmentSigner : IApprovalSigner, IDisposable
{
    private readonly RSA key;

    public EnvironmentSigner(string privateKeyBase64, string password)
    {
        key = RSA.Create();
        try
        {
            var encryptedPem = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(privateKeyBase64));
            key.ImportFromEncryptedPem(encryptedPem, password);
            if (key.KeySize < 2048) throw new InvalidOperationException("Portal signing key must be at least 2048 bits.");
        }
        catch
        {
            key?.Dispose();
            throw new InvalidOperationException("Portal signing key configuration is invalid.");
        }
    }

    public Task<string> SignAsync(LicensePayload payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        var signature = key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        return Task.FromResult(JsonSerializer.Serialize(new SignedLicense(Convert.ToBase64String(bytes), Convert.ToBase64String(signature))));
    }

    public string PublicKey => key.ExportSubjectPublicKeyInfoPem();
    public void Dispose() => key.Dispose();
}

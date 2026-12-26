using System.Security.Cryptography;
using System.Text.Json;

namespace CODGuard.Core;

public sealed record LicensePayload(Guid LicenseId, string Product, string Customer, string Edition, DateOnly Issued,
    Guid? Installation, string[] Entitlements, DateOnly? ExpiresOn = null);
public sealed record SignedLicense(string Payload, string Signature);
public static class CommercialLicense
{
    public const string Product = "CODGuardLK-v1";
    public const string TrialProduct = "CODGuardLK-trial-v1";
    public const int TrialDays = 14;
    public const string BusinessWrite = "business-write";
    public static LicensePayload Issue(string customer,Guid device,DateOnly today,bool trial)
    {
        if(string.IsNullOrWhiteSpace(customer)||customer.Trim().Length>200||device==Guid.Empty)
            throw new ArgumentException("Enter a business name and valid Device ID.");
        return new(Guid.NewGuid(),trial?TrialProduct:Product,customer.Trim(),trial?"Trial":"Business",today,device,[BusinessWrite],trial?today.AddDays(TrialDays):null);
    }
    public static LicensePayload Verify(string text, string publicKey, Guid installation, DateOnly today, bool requireBound = false)
    {
        if (text.Length > 16_384) throw new ArgumentException("License file is too large.");
        try
        {
            var envelope = JsonSerializer.Deserialize<SignedLicense>(text) ?? throw new FormatException();
            var payload = Convert.FromBase64String(envelope.Payload);
            var signature = Convert.FromBase64String(envelope.Signature);
            using var rsa = RSA.Create();
            rsa.ImportFromPem(publicKey);
            if (rsa.KeySize < 2048 || !rsa.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
                throw new ArgumentException("License signature is invalid.");
            var license = JsonSerializer.Deserialize<LicensePayload>(payload) ?? throw new FormatException();
            bool trial = license.Product == TrialProduct;
            if (license.LicenseId == Guid.Empty || license.Product != Product && !trial || string.IsNullOrWhiteSpace(license.Customer) ||
                string.IsNullOrWhiteSpace(license.Edition) || license.Issued == default || license.Issued > today ||
                license.Entitlements is null || license.Installation.HasValue && license.Installation != installation ||
                requireBound && license.Installation != installation ||
                (trial ? license.Edition != "Trial" || license.Installation is null || license.Installation == Guid.Empty ||
                    license.ExpiresOn is not DateOnly end || end.DayNumber-license.Issued.DayNumber!=TrialDays : license.ExpiresOn.HasValue || license.Edition=="Trial"))
                throw new ArgumentException("License is incompatible with this product, date or installation.");
            return license;
        }
        catch (Exception e) when (e is FormatException or JsonException or CryptographicException or ArgumentNullException)
        {
            throw new ArgumentException("License file could not be verified.", e);
        }
    }
}

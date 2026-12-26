using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using CODGuard.Core;
using Microsoft.AspNetCore.WebUtilities;

namespace CODGuard.OwnerPortal;

internal sealed class VaultSigner(HttpClient client, Uri signingKey) : IApprovalSigner
{
    public async Task<string> SignAsync(LicensePayload payload,CancellationToken token)
    {
        var endpoint=Environment.GetEnvironmentVariable("IDENTITY_ENDPOINT")??throw new InvalidOperationException("Managed identity unavailable.");
        var header=Environment.GetEnvironmentVariable("IDENTITY_HEADER")??throw new InvalidOperationException("Managed identity unavailable.");
        using var request=new HttpRequestMessage(HttpMethod.Get,QueryHelpers.AddQueryString(endpoint,new Dictionary<string,string?>{
            ["resource"]="https://vault.azure.net",["api-version"]="2019-08-01"}));
        request.Headers.Add("X-IDENTITY-HEADER",header);
        using var identity=await client.SendAsync(request,token);identity.EnsureSuccessStatusCode();
        using var claims=JsonDocument.Parse(await identity.Content.ReadAsStringAsync(token));
        var data=JsonSerializer.SerializeToUtf8Bytes(payload);
        using var sign=new HttpRequestMessage(HttpMethod.Post,signingKey.AbsoluteUri.TrimEnd('/')+"/sign?api-version=7.4");
        sign.Headers.Authorization=new AuthenticationHeaderValue("Bearer",claims.RootElement.GetProperty("access_token").GetString());
        sign.Content=JsonContent.Create(new{alg="PS256",value=WebEncoders.Base64UrlEncode(SHA256.HashData(data))});
        using var response=await client.SendAsync(sign,token);response.EnsureSuccessStatusCode();
        using var signature=JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var signed=WebEncoders.Base64UrlDecode(signature.RootElement.GetProperty("value").GetString()!);
        return JsonSerializer.Serialize(new SignedLicense(Convert.ToBase64String(data),Convert.ToBase64String(signed)));
    }
    public static Uri ValidateKey(string? value)
    {
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!uri.Host.EndsWith(".vault.azure.net",StringComparison.OrdinalIgnoreCase)||
           !uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.Query.Length!=0||uri.Fragment.Length!=0||
           !System.Text.RegularExpressions.Regex.IsMatch(uri.AbsolutePath,@"^/keys/[a-zA-Z0-9-]+/[a-f0-9]{32}/?$"))
            throw new InvalidOperationException("Configure a versioned Azure Key Vault key URI.");
        return uri;
    }
}

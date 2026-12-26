using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using CODGuard.Core;

namespace CODGuard.Infrastructure;

public sealed class ReleaseUpdates(HttpClient client,Uri feed,string publicKey,string cacheDirectory,Version current)
{
    public async Task<ReleasePayload?> CheckAsync(CancellationToken token=default)
    {
        if(feed.Scheme!=Uri.UriSchemeHttps)throw new ArgumentException("Update feed must use HTTPS.");
        using var response=await client.GetAsync(feed,HttpCompletionOption.ResponseHeadersRead,token);
        response.EnsureSuccessStatusCode();
        EnsureHttps(response);
        using var stream=await response.Content.ReadAsStreamAsync(token);
        using var memory=new MemoryStream();
        var buffer=new byte[8192];int read;
        while((read=await stream.ReadAsync(buffer,token))!=0)
        {
            if(memory.Length+read>ReleaseManifest.ManifestLimit)throw new ArgumentException("Update manifest is too large.");
            memory.Write(buffer,0,read);
        }
        var release=ReleaseManifest.Verify(Encoding.UTF8.GetString(memory.ToArray()),publicKey);
        var candidate=Version.Parse(release.Version);
        var installed=new Version(current.Major,current.Minor,Math.Max(0,current.Build));
        return candidate>installed?release:null;
    }

    public async Task<string> DownloadAsync(ReleasePayload release,IProgress<double>? progress=null,CancellationToken token=default)
    {
        ReleaseManifest.Validate(release);
        Directory.CreateDirectory(cacheDirectory);
        var target=Path.Combine(cacheDirectory,$"CODGuard_LK_Setup_v{release.Version}-{release.Sha256[..12]}.exe");
        var partial=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using var response=await client.GetAsync(release.InstallerUrl,HttpCompletionOption.ResponseHeadersRead,token);
            response.EnsureSuccessStatusCode();EnsureHttps(response);
            if(response.Content.Headers.ContentLength is long length&&length!=release.Bytes)throw new ArgumentException("Update file size differs from the signed manifest.");
            using(var stream=await response.Content.ReadAsStreamAsync(token))
            using(var output=new FileStream(partial,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
            {
                var buffer=new byte[65536];long total=0;int read;
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                while((read=await stream.ReadAsync(buffer,token))!=0)
                {
                    total+=read;if(total>release.Bytes)throw new ArgumentException("Update file exceeds its signed size.");
                    hash.AppendData(buffer,0,read);await output.WriteAsync(buffer.AsMemory(0,read),token);
                    progress?.Report((double)total/release.Bytes);
                }
                if(total!=release.Bytes||!Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256,StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Downloaded update failed integrity verification.");
            }
            token.ThrowIfCancellationRequested();File.Move(partial,target,true);return target;
        }
        finally{if(File.Exists(partial))File.Delete(partial);}
    }

    public static void VerifyFile(string path,ReleasePayload release)=>ReleaseManifest.VerifyInstaller(path,release);

    private static void EnsureHttps(HttpResponseMessage response)
    {
        if(response.RequestMessage?.RequestUri?.Scheme!=Uri.UriSchemeHttps)throw new ArgumentException("Update was redirected to an insecure address.");
    }
}

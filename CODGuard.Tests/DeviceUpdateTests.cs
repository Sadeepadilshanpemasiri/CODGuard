using System.Net;
using System.Net.Http;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Xunit;

namespace CODGuard.Tests;

[SupportedOSPlatform("windows")]
public sealed class DeviceUpdateTests : IDisposable
{
    private readonly string root=Path.Combine(Path.GetTempPath(),"CODGuardDeviceQA",Guid.NewGuid().ToString("N"));
    [Fact]
    public void CustomerMustHaveApprovalForExactlyThisDevice()
    {
        using var signer=RSA.Create(2048);var publicKey=signer.ExportSubjectPublicKeyInfoPem();
        var device=DeviceIdentity.Derive(Guid.NewGuid(),Guid.NewGuid());var other=Guid.NewGuid();
        var today=new DateOnly(2026,12,23);
        var access=new LicenseAccess(root,publicKey,()=>today,device);
        Assert.False(access.Status().Writable);Assert.Equal(device,access.Status().Installation);
        Assert.Throws<InvalidOperationException>(access.RequireWrite);
        var signedPath=Path.Combine(root,"approved.codguard");Directory.CreateDirectory(root);
        var payload=new LicensePayload(Guid.NewGuid(),CommercialLicense.Product,"QA","Business",today,device,[CommercialLicense.BusinessWrite]);
        File.WriteAllText(signedPath,Sign(signer,payload with{Installation=null}));Assert.Throws<ArgumentException>(()=>access.Import(signedPath));
        File.WriteAllText(signedPath,Sign(signer,payload with{Installation=other}));Assert.Throws<ArgumentException>(()=>access.Import(signedPath));
        File.WriteAllText(signedPath,Sign(signer,payload));access.Import(signedPath);Assert.True(access.Status().Writable);
        var reopened=new LicenseAccess(root,publicKey,()=>today,device);Assert.True(reopened.Status().Writable);
        var copied=new LicenseAccess(root,publicKey,()=>today,other);Assert.False(copied.Status().Writable);
        Assert.NotEqual(DeviceIdentity.Derive(Guid.NewGuid(),Guid.Empty),device);
    }

    [Fact]
    public async Task RequestedTrialExpiresAndThePortalIssuesItOnlyOncePerDevice()
    {
        Directory.CreateDirectory(root);
        using var signer=RSA.Create(2048);
        var store=new CODGuard.OwnerPortal.ApprovalStore(Path.Combine(root,"owner.sqlite"));
        var adapter=new TrialSigner(signer);var cancellation=TestContext.Current.CancellationToken;
        var device=Guid.NewGuid();
        var trial=await store.IssueAsync("Requested trial",device,true,adapter,cancellation);
        await Assert.ThrowsAsync<ArgumentException>(()=>store.IssueAsync("Repeated request",device,true,adapter,cancellation));
        Assert.Single(store.Recent());
        var installedDate=trial.Issued;
        var expiry=Assert.IsType<DateOnly>(trial.ExpiresOn);
        Assert.Equal(14,expiry.DayNumber-installedDate.DayNumber);
        var path=Path.Combine(root,"download.codguard");File.WriteAllText(path,store.Download(trial.Id)!);
        var verifier=new LicenseAccess(Path.Combine(root,"customer"),"",()=>installedDate,device,signer.ExportSubjectPublicKeyInfoPem());
        Assert.False(verifier.Status().Writable);
        verifier.Import(path);Assert.True(verifier.Status().Writable);
        installedDate=expiry.AddDays(-1);Assert.True(verifier.Status().Writable);
        installedDate=expiry;Assert.False(verifier.Status().Writable);
        installedDate=expiry.AddDays(-2);Assert.False(verifier.Status().Writable);
        installedDate=expiry;
        var paid=await store.IssueAsync("Paid upgrade",device,false,adapter,cancellation);
        File.WriteAllText(path,store.Download(paid.Id)!);verifier.Import(path);Assert.True(verifier.Status().Writable);
    }

    private sealed class TrialSigner(RSA key):CODGuard.OwnerPortal.IApprovalSigner
    {
        public Task<string> SignAsync(LicensePayload payload,CancellationToken token)=>Task.FromResult(Sign(key,payload));
    }

    [Fact]
    public async Task PortalDeviceHistoryFindsAnApprovalOutsideRecentResults()
    {
        using var signer=RSA.Create(2048);
        var store=new CODGuard.OwnerPortal.ApprovalStore(Path.Combine(root,"owner.sqlite"));
        var adapter=new TrialSigner(signer);
        var token=TestContext.Current.CancellationToken;
        var device=Guid.NewGuid();
        var original=await store.IssueAsync("Requested trial",device,true,adapter,token);
        var otherDevice=Guid.NewGuid();
        for(var i=0;i<100;i++)await store.IssueAsync("Other customer",otherDevice,false,adapter,token);

        Assert.DoesNotContain(original,store.Recent());
        Assert.Equal(original,Assert.Single(store.Recent(device)));
        Assert.NotNull(store.Download(original.Id));
    }

    [Fact]
    public async Task SignedUpdatesRejectTamperingAndOlderVersions()
    {
        using var signer=RSA.Create(2048);
        var key=signer.ExportSubjectPublicKeyInfoPem();var token=TestContext.Current.CancellationToken;
        var installer=Encoding.UTF8.GetBytes("SYNTHETIC INSTALLER CONTENT ONLY");
        var payload=new ReleasePayload(ReleaseManifest.Product,"1.2.0","https://example.test/setup.exe",installer.Length,Convert.ToHexString(SHA256.HashData(installer)),"QA update");
        var body=Sign(signer,payload);byte[] download=installer;
        using var client=new HttpClient(new FakeHandler(request=>request.RequestUri!.AbsolutePath=="/manifest.json"?new StringContent(body):new ByteArrayContent(download)));
        var updates=new ReleaseUpdates(client,new Uri("https://example.test/manifest.json"),key,root,new Version(1,1,0,0));
        Assert.Equal(payload,await updates.CheckAsync(token));
        var path=await updates.DownloadAsync(payload,token:token);ReleaseUpdates.VerifyFile(path,payload);
        download=(byte[])installer.Clone();download[0]^=1;
        await Assert.ThrowsAsync<ArgumentException>(()=>updates.DownloadAsync(payload,token:token));
        Assert.Empty(Directory.GetFiles(root,"*.tmp"));
        body=Sign(signer,payload with{Version="1.0.0"});Assert.Null(await updates.CheckAsync(token));
        var signed=JsonSerializer.Deserialize<SignedLicense>(Sign(signer,payload))!;
        body=JsonSerializer.Serialize(signed with{Payload=Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(payload with{Version="9.9.9"}))});
        await Assert.ThrowsAsync<ArgumentException>(()=>updates.CheckAsync(token));
        body=Sign(signer,payload with{InstallerUrl="http://example.test/setup.exe"});await Assert.ThrowsAsync<ArgumentException>(()=>updates.CheckAsync(token));
    }
    private static string Sign<T>(RSA signer,T payload)
    {
        var bytes=JsonSerializer.SerializeToUtf8Bytes(payload);
        return JsonSerializer.Serialize(new SignedLicense(Convert.ToBase64String(bytes),Convert.ToBase64String(signer.SignData(bytes,HashAlgorithmName.SHA256,RSASignaturePadding.Pss))));
    }
    private sealed class FakeHandler(Func<HttpRequestMessage,HttpContent> content):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){RequestMessage=request,Content=content(request)});
    }
    public void Dispose()
    {
        using var db=new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            {DataSource=Path.Combine(root,"owner.sqlite"),DefaultTimeout=10}.ToString());
        Microsoft.Data.Sqlite.SqliteConnection.ClearPool(db);
        if(Directory.Exists(root))Directory.Delete(root,true);
    }
}

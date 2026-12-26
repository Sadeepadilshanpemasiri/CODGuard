using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;

namespace CODGuard.Desktop;

public sealed class UpdateCoordinator : Observable, IDisposable
{
    private readonly HttpClient client=new(){Timeout=TimeSpan.FromMinutes(5)};
    private readonly ReleaseUpdates? service;
    private readonly IWorkspace workspace;
    private readonly WorkspaceBackup backup;
    private readonly ILocalLog log;
    private ReleasePayload? available;
    private bool busy;
    private string status="Check for updates";
    private CancellationTokenSource? cancellation;
    public UpdateCoordinator(string feed,string key,string root,IWorkspace workspace,WorkspaceBackup backup,ILocalLog log)
    {
        this.workspace=workspace;this.backup=backup;this.log=log;
        if(Uri.TryCreate(feed,UriKind.Absolute,out var url)&&url.Scheme=="https"&&!string.IsNullOrWhiteSpace(key))
            service=new ReleaseUpdates(client,url,key,Path.Combine(root,"updates"),typeof(App).Assembly.GetName().Version!);
        CheckCommand=new Command(async _=>await CheckAsync(true));
        InstallCommand=new Command(async _=>await InstallAsync());
        CancelCommand=new Command(_=>cancellation?.Cancel());
    }
    public string Status{get=>status;private set=>Set(ref status,value);}
    public bool Available=>available is not null&&!busy;
    public bool Busy{get=>busy;private set{Set(ref busy,value);Raise(nameof(Available));}}
    public ICommand CheckCommand{get;}
    public ICommand InstallCommand{get;}
    public ICommand CancelCommand{get;}
    public async Task CheckAsync(bool manual=false)
    {
        if(Busy)return;
        if(service is null){if(manual)Status="Update channel is not configured.";return;}
        Busy=true;Status="Checking for updates…";using var token=new CancellationTokenSource(TimeSpan.FromSeconds(25));cancellation=token;
        try
        {
            available=await service.CheckAsync(token.Token);
            Status=available is null?"You’re up to date":$"Update {available.Version} available";
        }
        catch(Exception ex){log.Error("UpdateCheckFailed",ex);Status="Update check unavailable";}
        finally{cancellation=null;Busy=false;}
    }
    private async Task InstallAsync()
    {
        if(service is null||available is not { } release||Busy)return;
        Busy=true;using var token=new CancellationTokenSource();cancellation=token;
        try
        {
            var progress=new Progress<double>(value=>Status=$"Downloading update · {value:P0}");
            var installer=await service.DownloadAsync(release,progress,token.Token);
            Status="Update verified";
            if(MessageBox.Show($"Install CODGuard LK {release.Version}?\n\n{release.Notes}\n\nSave any open edits before continuing. The app will create a safety backup and close for the installer.","CODGuard LK",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(workspace.Load() is { } profile)backup.Create(profile.BackupPath,"","safety");
            ReleaseUpdates.VerifyFile(installer,release);
            using var process=Process.Start(new ProcessStartInfo(installer){UseShellExecute=true})??throw new InvalidOperationException("Could not start the installer.");
            System.Windows.Application.Current.Shutdown();
        }
        catch(OperationCanceledException){Status="Update cancelled";}
        catch(Exception ex){log.Error("UpdateInstallFailed",ex);Status="Update failed. Try again.";MessageBox.Show(ex.Message,"CODGuard LK");}
        finally{cancellation=null;Busy=false;}
    }
    public void Dispose(){cancellation?.Cancel();client.Dispose();}
}

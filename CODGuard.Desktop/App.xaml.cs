using System.IO;
using System.Threading;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using CODGuard.Application;
using CODGuard.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CODGuard.Desktop;

public partial class App : System.Windows.Application
{
    private ServiceProvider? services;
    private Mutex? instance;
    private bool ownsMutex;
    private ILocalLog? log;
    private DispatcherTimer? backupTimer,updateTimer;
    private UpdateCoordinator? updates;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        instance = new Mutex(true, @"Local\CODGuardLK", out ownsMutex);
        if (!ownsMutex)
        {
            MessageBox.Show("CODGuard LK is already running.", "CODGuard LK");
            Shutdown();
            return;
        }
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CODGuardLK");
        log = new JsonFileLog(Path.Combine(root, "logs"));
        DispatcherUnhandledException += (_, args) =>
        {
            log.Error("DispatcherUnhandledException", args.Exception);
            args.Handled = true;
            MessageBox.Show("CODGuard LK encountered an unexpected error and needs to close. See the local logs.", "CODGuard LK", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        };
        try
        {
            ProtectDirectory(root);
            var publicKey=PublicKey();
            var license=new LicenseAccess(root,publicKey,deviceId:DeviceIdentity.Current(),portalPublicKey:PublicKey("CODGuard.PortalPublicKey.pem"));
            _=license.Status();
            services = new ServiceCollection()
                .AddSingleton<ILocalLog>(log)
                .AddSingleton<IWorkspace>(_ => new LocalWorkspace(root,license))
                .AddSingleton(license)
                .AddSingleton<IBusinessWriteAccess>(license)
                .AddSingleton<WorkspaceBackup>()
                .AddSingleton<BusinessOperations>()
                .AddSingleton<Presentation>()
                .AddSingleton<ShellViewModel>()
                .AddSingleton<MainWindow>()
                .BuildServiceProvider();
            var operations=services.GetRequiredService<BusinessOperations>();
            var workspace=services.GetRequiredService<IWorkspace>();
            services.GetRequiredService<Presentation>().Apply(workspace.Load()?.Language??"en",workspace.Load()?.Theme??"Light");
            if(!Unlock(operations)){Shutdown();return;}
            if(!ActivationWindow.Open(license,workspace.Load() is not null)){Shutdown();return;}
            var backups=services.GetRequiredService<WorkspaceBackup>();
            updates=new UpdateCoordinator("https://github.com/Sadeepadilshanpemasiri/CODGuard/releases/latest/download/update-manifest.json",publicKey,root,workspace,backups,log);
            services.GetRequiredService<ShellViewModel>().Updates=updates;
            MainWindow = services.GetRequiredService<MainWindow>();
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            log.Info("ApplicationStarted");
            MainWindow.Show();
            updateTimer=new DispatcherTimer{Interval=TimeSpan.FromHours(6)};
            updateTimer.Tick+=async (_,_)=>await updates.CheckAsync();updateTimer.Start();
            Dispatcher.BeginInvoke(new Action(async ()=>await updates.CheckAsync()),DispatcherPriority.ApplicationIdle);
            backupTimer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(10)};
            backupTimer.Tick+=(_,_)=>TryAutoBackup();backupTimer.Start();
            Dispatcher.BeginInvoke(TryAutoBackup,DispatcherPriority.ApplicationIdle);
            void TryAutoBackup()
            {
                try
                {
                    if(workspace.Load() is not { } profile)return;
                    var prefs=operations.CommercialPreferences();
                    if(backups.AutoBackup(profile.BackupPath,prefs.BackupHours,prefs.BackupKeep) is not null)log.Info("AutomaticBackupCreated");
                }
                catch(Exception error) {log.Error("AutomaticBackupFailed",error);}
            }
        }
        catch (Exception error)
        {
            log.Error("StartupFailed", error);
            MessageBox.Show("CODGuard LK could not open its local workspace. See the local logs in the CODGuardLK folder.", "CODGuard LK", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        backupTimer?.Stop();
        updateTimer?.Stop();updates?.Dispose();
        log?.Info("ApplicationClosed");
        services?.Dispose();
        if (ownsMutex) instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }
    internal static bool Unlock(BusinessOperations operations)
    {
        if(operations.CommercialPreferences().LockHash is null)return true;
        for(int attempt=0;attempt<3;attempt++)
        {
            var input=CommercialDialogs.Secrets("Unlock CODGuard LK","Application password");
            if(input is null)return false;
            if(operations.CheckLock(input[0]))return true;
            MessageBox.Show(UiText.Get("Password is incorrect."),"CODGuard LK");
        }
        return false;
    }
    private static string PublicKey(string name="CODGuard.LicensePublicKey.pem")
    {
        using var resource=typeof(App).Assembly.GetManifestResourceStream(name);
        if(resource is null)return "";
        using var reader=new StreamReader(resource);
        var pem=reader.ReadToEnd();
        if(!pem.TrimStart().StartsWith("-----BEGIN PUBLIC KEY-----",StringComparison.Ordinal)||pem.Contains("PRIVATE KEY",StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid public verification key resource.");
        return pem;
    }
    private static void ProtectDirectory(string root)
    {
        var folder=Directory.CreateDirectory(root);
        using var identity=WindowsIdentity.GetCurrent();
        var user=identity.User??throw new InvalidOperationException("Windows account SID unavailable.");
        var permissions=new DirectorySecurity();
        permissions.SetAccessRuleProtection(true,false);
        foreach(var sid in new[]{user,new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null)})
            permissions.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,
                PropagationFlags.None,AccessControlType.Allow));
        folder.SetAccessControl(permissions);
    }
}

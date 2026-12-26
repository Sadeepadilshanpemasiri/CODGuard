using System.IO;
using System.Windows;
using System.Windows.Input;
using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Win32;

namespace CODGuard.Desktop;

public sealed class WorkspacePage : OperationPage
{
    private string directory,previewText="",licenseText="";
    private BackupPreview? preview;
    private string? source;
    private string? protectedExport;
    private readonly CommercialSettings preferences;
    public WorkspacePage(BusinessOperations service,Action changed,ILocalLog log,IWorkspace workspace,WorkspaceBackup backup,LicenseAccess? license,Action reload)
        :base(service,changed,log)
    {
        directory=Service.Profile()?.BackupPath??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"CODGuard Backups");
        preferences=Service.CommercialPreferences();
        Couriers=[new CourierCompany{Name=UiText.Get("No default courier")},..Service.Couriers()];
        BrowseCommand=ActionCommand(()=>
        {
            var dialog=new OpenFolderDialog{Title=UiText.Get("Choose backup directory")};
            if(Directory.Exists(DirectoryPath))dialog.InitialDirectory=DirectoryPath;
            if(dialog.ShowDialog()==true)DirectoryPath=dialog.FolderName;
        });
        BackupCommand=ActionCommand(()=>MakeBackup(false,false));
        EncryptCommand=ActionCommand(()=>MakeBackup(true,false));
        ExportCommand=ActionCommand(()=>
        {
            if(Confirm("Export the active workspace, including customer information and attachments?")) MakeBackup(true,true);
        });
        PreviewCommand=ActionCommand(()=>
        {
            preview=null;source=null;PreviewText="";
            var dialog=new OpenFileDialog{Filter="CODGuard backups (*.sqlite;*.cgbackup)|*.sqlite;*.cgbackup"};
            if(dialog.ShowDialog()!=true)return;
            var password=Path.GetExtension(dialog.FileName).Equals(".cgbackup",StringComparison.OrdinalIgnoreCase)?
                CommercialDialogs.Secrets("Preview encrypted backup","Backup password")?.Single():string.Empty;
            if(password is null)return;
            preview=backup.Preview(dialog.FileName,password);source=dialog.FileName;
            PreviewText=$"{Path.GetFileName(source)}\n{preview.Business} · {UiText.Get("Schema")} {preview.Schema} · {preview.Orders} {UiText.Get("Orders")} · {preview.Shipments} {UiText.Get("Shipments")}\n{File.GetLastWriteTime(source):yyyy-MM-dd HH:mm}";
        });
        RestoreCommand=ActionCommand(()=>
        {
            var expected=preview??throw new ArgumentException("Preview a backup first.");
            if(!Confirm("Restore this backup to the active workspace? A safety copy will be created first."))return;
            var password=expected.Encrypted?CommercialDialogs.Secrets("Restore encrypted backup","Backup password")?.Single():string.Empty;
            if(password is null)return;
            var safety=backup.Restore(source!,password,DirectoryPath,expected.Fingerprint);
            Log.Info("WorkspaceRestored");
            MessageBox.Show(UiText.Get("Restore completed. Safety copy:")+"\n"+safety,"CODGuard LK");
            reload();
        });
        DeleteCommand=ActionCommand(()=>
        {
            if(protectedExport is null||!File.Exists(protectedExport))throw new ArgumentException("Export a protected copy before deleting the active workspace.");
            var confirmation=CommercialDialogs.ConfirmPhrase("DELETE WORKSPACE","This removes the active workspace records. Existing backup files remain. Type the phrase to confirm.");
            if(confirmation is null)return;
            backup.ClearWorkspace(confirmation);Log.Info("WorkspaceCleared");reload();
        });
        ImportLicenseCommand=ActionCommand(()=>
        {
            if(license is null||!license.HasPublicKey)throw new ArgumentException("This development build needs the issuer’s public key before it can activate a license.");
            var dialog=new OpenFileDialog{Filter="CODGuard license (*.codguard)|*.codguard"};
            if(dialog.ShowDialog()!=true)return;
            license.Import(dialog.FileName);RefreshLicense();Changed();Message=UiText.Get("License imported.");
        });
        CopyInstallationCommand=ActionCommand(()=>
        {
            if(license is null||license.Status().Installation==Guid.Empty)throw new ArgumentException("Device ID is unavailable.");
            Clipboard.SetText(license.Status().Installation.ToString());Message=UiText.Get("Device ID copied.");
        });
        LogoCommand=ActionCommand(()=>
        {
            var dialog=new OpenFileDialog{Filter="Logo (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"};
            if(dialog.ShowDialog()!=true)return;
            if(new FileInfo(dialog.FileName).Length>2_000_000)throw new ArgumentException("Logo must be at most 2 MB.");
            using var stream=File.OpenRead(dialog.FileName);
            var image=System.Windows.Media.Imaging.BitmapDecoder.Create(stream,System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
            if(image.PixelWidth>4096||image.PixelHeight>4096)throw new ArgumentException("Logo dimensions must be at most 4096 pixels.");
            var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(image);using var output=new MemoryStream();png.Save(output);
            if(output.Length>2_000_000)throw new ArgumentException("Choose a smaller logo.");
            preferences.Logo=output.ToArray();Raise(nameof(LogoText));
        });
        ClearLogoCommand=ActionCommand(()=>{preferences.Logo=null;Raise(nameof(LogoText));});
        SaveCommand=ActionCommand(()=>
        {
            var profile=workspace.Load()??throw new ArgumentException("Finish workspace setup first.");
            (profile with {BackupPath=DirectoryPath}).Validate();
            Service.SaveCommercialPreferences(preferences);workspace.Save(profile with {BackupPath=DirectoryPath});
            Message=UiText.Get("Preferences saved.");
        });
        LockCommand=ActionCommand(()=>
        {
            var passwords=CommercialDialogs.Secrets("Application lock","Current password (blank if unset)","New password (blank to remove)","Confirm new password");
            if(passwords is null)return;
            if(passwords[1]!=passwords[2])throw new ArgumentException("The new passwords do not match.");
            Service.ChangeLock(passwords[0],passwords[1]);Message=UiText.Get("Application lock updated.");
        });
        SupportCommand=ActionCommand(()=>
        {
            var dialog=new SaveFileDialog{Filter="Support information (*.json)|*.json",FileName="CODGuard-support.json"};
            if(dialog.ShowDialog()!=true)return;
            CommercialDialogs.SupportPackage(dialog.FileName);Message=UiText.Get("Support package saved. Review it before sharing.");
        });
        RefreshLicense();
        void RefreshLicense()
        {
            var status=license?.Status();
            LicenseText=status is null?UiText.Get("Licensing is unavailable."):UiText.Get(status.Message)+"\n"+
                UiText.Get("Device ID")+" "+status.Installation+(status.License is { } active?
                $"\n{active.Customer} · {active.Edition} · {active.LicenseId}\n{UiText.Get("Issued")} {active.Issued:yyyy-MM-dd} · {string.Join(", ",active.Entitlements)}":"");
        }
        void MakeBackup(bool encrypted,bool forExport)
        {
            var password=string.Empty;
            if(encrypted)
            {
                var entries=CommercialDialogs.Secrets("Protect backup","Backup password","Confirm backup password");
                if(entries is null)return;
                if(entries[0].Length<10||entries[0]!=entries[1])throw new ArgumentException("Use at least 10 characters and confirm the same password.");
                password=entries[0];
            }
            var output=backup.Create(DirectoryPath,password,forExport?"export":"manual");
            if(forExport)protectedExport=output;
            Log.Info(forExport?"WorkspaceExported":"WorkspaceBackedUp");
            Message=UiText.Get("Backup saved.")+" "+output;
        }
    }
    public IReadOnlyList<CourierCompany> Couriers{get;}
    public int[] ReceiptSizes=>[58,80];
    public string[] DateFormats=>["yyyy-MM-dd","dd/MM/yyyy","dd MMM yyyy"];
    public string[] CurrencyFormats=>["N2","F2"];
    public int[] BackupIntervals=>[0,24,168];
    public string DirectoryPath{get=>directory;set=>Set(ref directory,value);}
    public string PreviewText{get=>previewText;private set=>Set(ref previewText,value);}
    public string LicenseText{get=>licenseText;private set=>Set(ref licenseText,value);}
    public string LogoText=>UiText.Get(preferences.Logo is null?"No business logo":"Business logo selected");
    public int ReceiptWidth{get=>preferences.ReceiptWidth;set=>preferences.ReceiptWidth=value;}
    public string DateFormat{get=>preferences.DateFormat;set=>preferences.DateFormat=value;}
    public string CurrencyFormat{get=>preferences.CurrencyFormat;set=>preferences.CurrencyFormat=value;}
    public long DefaultCourierId{get=>preferences.DefaultCourierId??0;set=>preferences.DefaultCourierId=value>0?value:null;}
    public int BackupHours{get=>preferences.BackupHours;set=>preferences.BackupHours=value;}
    public int BackupKeep{get=>preferences.BackupKeep;set=>preferences.BackupKeep=value;}
    public bool IncludeReportLogo{get=>preferences.IncludeReportLogo;set=>preferences.IncludeReportLogo=value;}
    public ICommand BrowseCommand{get;} public ICommand BackupCommand{get;} public ICommand EncryptCommand{get;} public ICommand ExportCommand{get;}
    public ICommand PreviewCommand{get;} public ICommand RestoreCommand{get;} public ICommand DeleteCommand{get;}
    public ICommand ImportLicenseCommand{get;} public ICommand CopyInstallationCommand{get;} public ICommand SaveCommand{get;} public ICommand LockCommand{get;}
    public ICommand LogoCommand{get;} public ICommand ClearLogoCommand{get;} public ICommand SupportCommand{get;}

    private static bool Confirm(string message)=>MessageBox.Show(UiText.Get(message),"CODGuard LK",MessageBoxButton.YesNo,MessageBoxImage.Question,
        MessageBoxResult.No)==MessageBoxResult.Yes;
}

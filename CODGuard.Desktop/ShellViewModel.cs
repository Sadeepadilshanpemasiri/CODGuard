using CODGuard.Application;
using CODGuard.Infrastructure;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Microsoft.Win32;

namespace CODGuard.Desktop;

public sealed class NavigationItem(string key, string title, string status, bool selected) : Observable
{
    private bool isSelected = selected;
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Status { get; } = status;
    public string Icon => Key switch
    {
        "Dashboard"=>"\uE80F","Orders"=>"\uE8A5","Customers"=>"\uE77B","Products"=>"\uE7BF","Inventory"=>"\uE7B8",
        "Couriers"=>"\uE806","Reconciliation"=>"\uE9D9","Recovery"=>"\uEAFD","Returns"=>"\uE7A7","Expenses"=>"\uE8C7",
        "Profit"=>"\uE9D2","Reports"=>"\uE8A1","Messages"=>"\uE8BD","Backup"=>"\uE74E","Help"=>"\uE897","Settings"=>"\uE713",_=>"\uE946"
    };
    public bool IsSelected { get => isSelected; set => Set(ref isSelected, value); }
}
public sealed class ShellViewModel : Observable
{
    public string VersionText=>$"Version {typeof(ShellViewModel).Assembly.GetName().Version!.ToString(3)}";
    private readonly IWorkspace workspace;
    private readonly Presentation presentation;
    private readonly ILocalLog log;
    private readonly BusinessOperations operations;
    private readonly WorkspaceBackup backup;
    private readonly LicenseAccess? license;
    private OperationPage? operation;
    private UpdateCoordinator? updates;
    public UpdateCoordinator? Updates{get=>updates;set=>Set(ref updates,value);}
    private string name = "", owner = "", phone = "", email = "", language = "en", theme = "Light", backupPath = "", courier = "";
    private string message = "", selectedKey = "Dashboard", businessName = "";
    private bool demoChoice, onboarding = true, secondStep;
    private DashboardSummary summary = new(0, 0, 0, 0);
    private OperationsSummary businessSummary = new(0, 0, 0, 0);
    private RecoveryTotals? financeSummary;
    public RecoveryTotals? FinanceSummary{get=>financeSummary;private set=>Set(ref financeSummary,value);}
    public double OverdueShare => FinanceSummary is { OutstandingMinor: > 0 } totals
        ? Math.Clamp((double)totals.OverdueMinor / totals.OutstandingMinor, 0, 1) : 0;
    private static readonly (string Key, int Phase)[] Modules =
    [
        ("Dashboard", 1), ("Orders", 2), ("Customers", 2), ("Products", 2), ("Inventory", 2),
        ("Couriers", 2), ("Reconciliation", 3), ("Recovery", 3), ("Returns", 4), ("Expenses", 4), ("Profit", 4),
        ("Reports", 5), ("Messages", 5), ("Backup", 5), ("Help", 5), ("Settings", 1), ("About", 5)
    ];

    public ShellViewModel(IWorkspace workspace, Presentation presentation, ILocalLog log, BusinessOperations? operations = null,
        WorkspaceBackup? backup = null, LicenseAccess? license = null)
    {
        this.workspace = workspace;
        this.presentation = presentation;
        this.log = log;
        this.operations = operations ?? new BusinessOperations(workspace,license);
        this.backup = backup ?? new WorkspaceBackup(workspace);
        this.license = license;
        NextCommand = new Command(_ => Run(() => { Current().ValidateProfile(); SecondStep = true; }));
        BackCommand = new Command(_ => { Message = ""; SecondStep = false; });
        FinishCommand = new Command(_ => Run(() => { workspace.Setup(Current(), Courier, DemoChoice); Load(); }));
        SaveCommand = new Command(_ => Run(() => { workspace.Save(Current()); Load(); Navigate("Settings"); Message = presentation.Text("Saved"); }));
        NavigateCommand = new Command(key => Navigate((string)key!));
        BrowseCommand = new Command(_ => Run(() =>
        {
            var dialog = new OpenFolderDialog { Title = presentation.Text("BackupLocation"), Multiselect = false };
            if (Directory.Exists(BackupPath)) dialog.InitialDirectory = BackupPath;
            if (dialog.ShowDialog() == true) BackupPath = dialog.FolderName;
        }));
        ExitDemoCommand = new Command(_ => Run(() => { workspace.ExitDemo(); ReloadProtectedWorkspace(); }));
        Load();
    }

    public ICommand NextCommand { get; }
    public ICommand BackCommand { get; }
    public ICommand FinishCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand BrowseCommand { get; }
    public ICommand ExitDemoCommand { get; }
    public ObservableCollection<NavigationItem> Navigation { get; } = [];
    public string Name { get => name; set => Set(ref name, value); }
    public string Owner { get => owner; set => Set(ref owner, value); }
    public string Phone { get => phone; set => Set(ref phone, value); }
    public string Email { get => email; set => Set(ref email, value); }
    public string Language { get => language; set { if (value is not null && value != language) { Set(ref language, value); RefreshPresentation(); } } }
    public string Theme { get => theme; set { if (value is not null && value != theme) { Set(ref theme, value); RefreshPresentation(); } } }
    public string BackupPath { get => backupPath; set => Set(ref backupPath, value); }
    public string Courier { get => courier; set => Set(ref courier, value); }
    public bool DemoChoice { get => demoChoice; set => Set(ref demoChoice, value); }
    public string Message { get => message; private set => Set(ref message, value); }
    public string BusinessName { get => businessName; private set => Set(ref businessName, value); }
    public bool Onboarding { get => onboarding; private set { Set(ref onboarding, value); Raise(nameof(ShellVisible)); } }
    public bool ShellVisible => !Onboarding;
    public bool SecondStep { get => secondStep; private set { Set(ref secondStep, value); Raise(nameof(FirstStep)); } }
    public bool FirstStep => !SecondStep;
    public bool IsDemo => workspace.IsDemo;
    public string DataPath => workspace.DataPath;
    public DashboardSummary Summary { get => summary; private set => Set(ref summary, value); }
    public OperationsSummary BusinessSummary { get => businessSummary; private set => Set(ref businessSummary, value); }
    public string PageTitle => presentation.Text(selectedKey);
    public bool DashboardVisible => selectedKey == "Dashboard";
    public bool SettingsVisible => selectedKey == "Settings";
    public bool AboutVisible => selectedKey == "About";
    public bool OperationsVisible => Operation is not null;
    public bool FutureVisible => !DashboardVisible && !SettingsVisible && !AboutVisible && !OperationsVisible;
    public OperationPage? Operation { get => operation; private set => Set(ref operation, value); }
    public string PhaseStatus => string.Format(presentation.Text("Unavailable"), Modules.Single(m => m.Key == selectedKey).Phase);
    public string DashboardTitle => presentation.Text(IsDemo ? "DemoTitle" : Summary.Orders > 0 ? "BusinessReady" : "EmptyTitle");
    public string DashboardMessage => presentation.Text(IsDemo ? "DemoMessage" : "EmptyMessage");
    public string AccessText => license?.Status() is {Writable:false} status ? UiText.Get(status.Message) : "";
    private void ReloadProtectedWorkspace()
    {
        if(!App.Unlock(operations)) { System.Windows.Application.Current.Shutdown(); return; }
        Load();
    }

    private BusinessSettings Current() => new(Name, Owner, Phone, Email, Language, Theme, BackupPath);

    private void Load()
    {
        var saved = workspace.Load();
        var settings = saved ?? BusinessSettings.Empty(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CODGuard Backups"));
        Name = settings.Name; Owner = settings.Owner; Phone = settings.Phone; Email = settings.Email;
        BusinessName = settings.Name;
        language = settings.Language; theme = settings.Theme;
        Raise(nameof(Language)); Raise(nameof(Theme));
        BackupPath = settings.BackupPath;
        Courier = ""; DemoChoice = false; SecondStep = false;
        Onboarding = saved is null;
        Summary = workspace.Summary();
        BusinessSummary = operations.Dashboard();
        FinanceSummary=operations.Recovery(new()).Totals;
        Raise(nameof(OverdueShare));
        Raise(nameof(IsDemo)); Raise(nameof(DataPath));
        selectedKey = "Dashboard";
        Operation = null;
        RefreshPresentation();
    }

    private void RefreshPresentation()
    {
        presentation.Apply(Language, Theme);
        Navigation.Clear();
        foreach (var (key, phase) in Modules)
            Navigation.Add(new(key, presentation.Text(key), phase <= 5 ? "" : $"P{phase}", key == selectedKey));
        RaisePage();
    }

    private void Navigate(string key)
    {
        Run(() =>
        {
            Operation = key switch
            {
                "Orders" => new OrdersPage(operations, RefreshSummary, log),
                "Customers" => new CustomerPage(operations, RefreshSummary, log),
                "Products" => new ProductPage(operations, RefreshSummary, log),
                "Inventory" => new InventoryPage(operations, RefreshSummary, log),
                "Couriers" => new CourierPage(operations, RefreshSummary, log),
                "Reconciliation" => new ReconciliationPage(operations, RefreshSummary, log),
                "Recovery" => new RecoveryPage(operations, RefreshSummary, log),
                "Returns" => new ReturnsPage(operations, RefreshSummary, log),
                "Expenses" => new ExpensePage(operations, RefreshSummary, log),
                "Profit" => new ProfitPage(operations, RefreshSummary, log),
                "Reports" => new ReportsPage(operations, RefreshSummary, log),
                "Messages" => new MessagesPage(operations, RefreshSummary, log),
                "Help" => new HelpPage(operations, RefreshSummary, log),
                "Backup" => new WorkspacePage(operations, RefreshSummary,log,workspace,backup,license,ReloadProtectedWorkspace),
                _ => null
            };
            selectedKey = key;
            RefreshSummary();
            foreach (var item in Navigation) item.IsSelected = item.Key == key;
            RaisePage();
        });
    }

    private void RefreshSummary() { Summary = workspace.Summary(); BusinessSummary = operations.Dashboard();if(selectedKey=="Dashboard"){FinanceSummary=operations.Recovery(new()).Totals;Raise(nameof(OverdueShare));} Raise(nameof(DashboardTitle)); Raise(nameof(DashboardMessage)); Raise(nameof(AccessText)); }

    private void RaisePage()
    {
        Raise(nameof(PageTitle)); Raise(nameof(DashboardVisible)); Raise(nameof(SettingsVisible));
        Raise(nameof(AboutVisible)); Raise(nameof(FutureVisible)); Raise(nameof(PhaseStatus));
        Raise(nameof(OperationsVisible));
        Raise(nameof(AccessText));
        Raise(nameof(DashboardTitle)); Raise(nameof(DashboardMessage));
    }

    private void Run(Action action)
    {
        Message = "";
        try { action(); }
        catch (ValidationException error) { Message = presentation.Text(error.Message); }
        catch (Exception error)
        {
            log.Error("UserOperationFailed", error);
            Message = presentation.Text("Error");
        }
    }
}

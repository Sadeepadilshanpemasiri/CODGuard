using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace CODGuard.Desktop;

public sealed class FormField(string key, string label, string value = "") : Observable
{
    private string content = value;
    public string Key { get; } = key;
    public string Label { get; } = label;
    public string Value { get => content; set => Set(ref content, value); }
}

public abstract class OperationPage : Observable
{
    protected readonly BusinessOperations Service;
    protected readonly Action Changed;
    protected readonly ILocalLog Log;
    private string message = "";
    protected OperationPage(BusinessOperations service, Action changed, ILocalLog log)
    { Service = service; Changed = changed; Log = log; }
    public string Message { get => message; protected set { Set(ref message, UiText.Get(value)); Raise(nameof(HasMessage)); } }
    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);
    public ObservableCollection<FormField> Fields { get; } = [];
    protected void Form(params (string Key, string Label, string Value)[] fields)
    {
        Fields.Clear();
        foreach (var (key, label, value) in fields) Fields.Add(new(key, UiText.Get(label), value));
    }
    protected string Value(string key) => Fields.Single(x => x.Key == key).Value;
    protected void Value(string key, string value) => Fields.Single(x => x.Key == key).Value = value;
    protected static string Amount(long minor) => Money.FromMinorUnits(minor).ToString("0.00", CultureInfo.InvariantCulture);
    protected static decimal DecimalValue(string value)
    {
        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result))
            throw new ArgumentException("Enter a valid amount using a decimal point.");
        return result;
    }
    protected static int IntValue(string value)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)) throw new ArgumentException("Enter a whole number.");
        return result;
    }
    protected Command ActionCommand(Action action) => new(_ => Run(action));
    protected void Run(Action action)
    {
        Message = "";
        try { action(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException) { Message = ex.Message; }
        catch (Exception ex) { Log.Error("BusinessOperationFailed", ex); Message = "Operation failed. No incomplete transaction was saved. See local logs."; }
    }
    protected void Import(string kind, Action refresh)
    {
        var window = new ImportWindow(Service, kind, Log) { Owner = System.Windows.Application.Current.MainWindow };
        window.ShowDialog(); refresh(); Changed();
    }
    protected void Export(string kind, IEnumerable<IReadOnlyList<string>> rows)
    {
        var dialog = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv", FileName = kind + ".xlsx" };
        if (dialog.ShowDialog() == true)
        {
            Spreadsheets.Export(dialog.FileName, Spreadsheets.Fields(kind), rows);
            Message = "Export saved.";
        }
    }
}

public sealed class CustomerPage : OperationPage
{
    private Customer? selected;
    private string search = "";
    private IReadOnlyList<Customer> rows = [];
    private CustomerHistory? history;
    private CustomerAddress? selectedAddress;
    private IReadOnlyList<CustomerAddress> addressRows=[];
    private string addressLabel="",extraAddress="",extraDistrict="",extraCity="";
    public CustomerPage(BusinessOperations service, Action changed, ILocalLog log) : base(service, changed, log)
    {
        NewCommand = ActionCommand(() => { Selected = null; Edit(null); });
        SaveCommand = ActionCommand(() =>
        {
            var id = Service.SaveCustomer(new(Selected?.Id ?? 0, Value("Name"), Value("Phone"), Value("AlternatePhone"),
                Value("Address"), Value("District"), Value("City"), Value("Notes")));
            Refresh(); Selected = Rows.Single(x => x.Id == id); Changed(); Message = "Customer saved.";
        });
        SearchCommand = ActionCommand(Refresh);
        ImportCommand = ActionCommand(() => Import("Customers", Refresh));
        ExportCommand = ActionCommand(() => Export("Customers", Rows.Select(x => (IReadOnlyList<string>)[x.Name,x.Phone,x.AlternatePhone,x.Address,x.District,x.City,x.Notes])));
        NewAddressCommand = ActionCommand(()=> { SelectedAddress=null; FillAddress(null); });
        SaveAddressCommand = ActionCommand(() =>
        {
            var customerId=Selected?.Id??throw new ArgumentException("Save or select a customer first.");
            var id=Service.SaveAddress(new(SelectedAddress?.Id??0,customerId,AddressLabel,ExtraAddress,ExtraDistrict,ExtraCity));
            AddressRows=Service.Addresses(customerId);SelectedAddress=AddressRows.Single(x=>x.Id==id);Message="Delivery address saved.";
        });
        Edit(null); Refresh();
    }
    public ICommand NewCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand NewAddressCommand { get; }
    public ICommand SaveAddressCommand { get; }
    public IReadOnlyList<CustomerAddress> AddressRows { get=>addressRows; private set=>Set(ref addressRows,value); }
    public CustomerAddress? SelectedAddress { get=>selectedAddress; set { Set(ref selectedAddress,value);FillAddress(value); } }
    public string AddressLabel { get=>addressLabel;set=>Set(ref addressLabel,value); }
    public string ExtraAddress { get=>extraAddress;set=>Set(ref extraAddress,value); }
    public string ExtraDistrict { get=>extraDistrict;set=>Set(ref extraDistrict,value); }
    public string ExtraCity { get=>extraCity;set=>Set(ref extraCity,value); }
    public string Search { get => search; set => Set(ref search, value); }
    public IReadOnlyList<Customer> Rows { get => rows; private set => Set(ref rows, value); }
    public CustomerHistory? History { get => history; private set => Set(ref history, value); }
    public Customer? Selected { get => selected; set { if (selected == value) return; Set(ref selected, value); Run(() => Edit(value)); } }
    private void Refresh() => Rows = Service.Customers(Search);
    private void Edit(Customer? c)
    {
        Form(("Name","Customer name",c?.Name ?? ""),("Phone","Phone",c?.Phone ?? ""),("AlternatePhone","Alternate phone",c?.AlternatePhone ?? ""),
            ("Address","Delivery address",c?.Address ?? ""),("District","District",c?.District ?? ""),("City","City",c?.City ?? ""),("Notes","Customer notes",c?.Notes ?? ""));
        History = c is null ? null : Service.CustomerHistory(c.Id);
        AddressRows=c is null?[]:Service.Addresses(c.Id);SelectedAddress=null;
    }
    private void FillAddress(CustomerAddress? value)
    {
        AddressLabel=value?.Label??"";ExtraAddress=value?.Address??"";ExtraDistrict=value?.District??"";ExtraCity=value?.City??"";
    }
}

public sealed class ProductPage : OperationPage
{
    private Product? selected;
    private string search = "";
    private IReadOnlyList<Product> rows = [];
    private bool active = true;
    private byte[]? image;
    private BitmapImage? preview;
    public ProductPage(BusinessOperations service, Action changed, ILocalLog log) : base(service, changed, log)
    {
        NewCommand = ActionCommand(() => { Selected = null; Edit(null); });
        SaveCommand = ActionCommand(() =>
        {
            var id = Service.SaveProduct(new(Selected?.Id ?? 0, Value("SKU"), Value("Name"), Value("Category"), Value("Variant"), Value("Supplier"),
                DecimalValue(Value("Cost")), DecimalValue(Value("Price")), IntValue(Value("ReorderLevel")), Active, image));
            Refresh(); Selected = Rows.Single(x => x.Id == id); Changed(); Message = "Product saved.";
        });
        SearchCommand = ActionCommand(Refresh);
        ImportCommand = ActionCommand(() => Import("Products", Refresh));
        ExportCommand = ActionCommand(() =>
        {
            var stock = Service.Stock().ToDictionary(x=>x.ProductId,x=>x.OnHand);
            Export("Products", Rows.Select(x => (IReadOnlyList<string>)[x.Sku,x.Name,x.Category,x.Variant,x.Supplier,
                Amount(x.UnitCostMinor),Amount(x.UnitPriceMinor),x.ReorderLevel.ToString(CultureInfo.InvariantCulture),
                stock.GetValueOrDefault(x.Id).ToString(CultureInfo.InvariantCulture)]));
        });
        ImageCommand = ActionCommand(() =>
        {
            var dialog = new OpenFileDialog { Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg" };
            if (dialog.ShowDialog() != true) return;
            if (new FileInfo(dialog.FileName).Length > 5 * 1024 * 1024) throw new ArgumentException("Image exceeds 5 MB.");
            SetImage(File.ReadAllBytes(dialog.FileName));
        });
        ClearImageCommand = ActionCommand(() => SetImage(null));
        Edit(null); Refresh();
    }
    public ICommand NewCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand ImageCommand { get; }
    public ICommand ClearImageCommand { get; }
    public string Search { get => search; set => Set(ref search, value); }
    public bool Active { get => active; set => Set(ref active, value); }
    public BitmapImage? Preview { get => preview; private set => Set(ref preview, value); }
    public IReadOnlyList<Product> Rows { get => rows; private set => Set(ref rows, value); }
    public Product? Selected { get => selected; set { if (selected == value) return; Set(ref selected, value); Run(() => Edit(value)); } }
    private void Refresh() => Rows = Service.Products(Search);
    private void Edit(Product? p)
    {
        Form(("SKU","SKU",p?.Sku ?? ""),("Name","Product name",p?.Name ?? ""),("Category","Category",p?.Category ?? ""),
            ("Variant","Variant (unique SKU per variant)",p?.Variant ?? ""),("Supplier","Supplier reference",p?.Supplier ?? ""),
            ("Cost","Buying price (LKR)",Amount(p?.UnitCostMinor ?? 0)),("Price","Selling price (LKR)",Amount(p?.UnitPriceMinor ?? 0)),
            ("ReorderLevel","Reorder level",(p?.ReorderLevel ?? 0).ToString(CultureInfo.InvariantCulture)));
        Active = p?.Active ?? true; SetImage(p is null ? null : Service.Product(p.Id).Image);
    }
    private void SetImage(byte[]? bytes)
    {
        BitmapImage? bitmap = null;
        if (bytes is not null)
        {
            using var stream = new MemoryStream(bytes);
            bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 320; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
        }
        image = bytes; Preview = bitmap;
    }
}

public sealed class CourierPage : OperationPage
{
    private CourierCompany? selected;
    private IReadOnlyList<CourierCompany> rows = [];
    private string template = "Prompt Xpress";
    public CourierPage(BusinessOperations service, Action changed, ILocalLog log) : base(service, changed, log)
    {
        NewCommand = ActionCommand(() => { Selected = null; Edit(null); });
        TemplateCommand = ActionCommand(() => { Selected = null; Edit(null); Value("Name", Template); });
        SaveCommand = ActionCommand(() =>
        {
            var id = Service.SaveCourier(new(Selected?.Id ?? 0, Value("Name"), Value("Contact"), DecimalValue(Value("Delivery")),
                DecimalValue(Value("Return")), DecimalValue(Value("Fee")), IntValue(Value("Days")), Value("Notes")));
            Refresh(); Selected = Rows.Single(x => x.Id == id); Changed(); Message = "Courier saved.";
        });
        Edit(null); Refresh();
    }
    public string[] Templates { get; } = ["Prompt Xpress", "Domex", "Koombiyo Delivery", "Pronto Lanka", "Sri Lanka Post", "Other"];
    public string Template { get => template; set => Set(ref template, value); }
    public ICommand NewCommand { get; }
    public ICommand TemplateCommand { get; }
    public ICommand SaveCommand { get; }
    public IReadOnlyList<CourierCompany> Rows { get => rows; private set => Set(ref rows, value); }
    public CourierCompany? Selected { get => selected; set { if (selected == value) return; Set(ref selected, value); Run(() => Edit(value)); } }
    private void Refresh() => Rows = Service.Couriers();
    private void Edit(CourierCompany? c) => Form(("Name","Courier name",c?.Name ?? ""),("Contact","Contact details",c?.Contact ?? ""),
        ("Delivery","Delivery charge (LKR)",Amount(c?.DeliveryChargeMinor ?? 0)),("Return","Return charge (LKR)",Amount(c?.ReturnChargeMinor ?? 0)),
        ("Fee","COD handling fee (LKR)",Amount(c?.CodFeeMinor ?? 0)),("Days","Expected settlement days",(c?.SettlementDays ?? 0).ToString(CultureInfo.InvariantCulture)),
        ("Notes","Service notes",c?.Notes ?? ""));
}

public sealed class InventoryPage : OperationPage
{
    private IReadOnlyList<StockRow> rows = [];
    private IReadOnlyList<InventoryTransaction> movements = [];
    private StockRow? selected; private string kind = "Opening Stock", quantity = "0", notes = "";
    public InventoryPage(BusinessOperations service, Action changed, ILocalLog log) : base(service, changed, log)
    {
        SaveCommand = ActionCommand(() =>
        {
            var id = Selected?.ProductId ?? throw new ArgumentException("Select a product.");
            Service.AdjustStock(id, Kind, IntValue(Quantity), Notes); Refresh();
            Selected = Rows.Single(x => x.ProductId == id); Changed(); Message = "Inventory movement recorded.";
        });
        Refresh();
    }
    public ICommand SaveCommand { get; }
    public string[] Kinds => BusinessRules.ManualMovements;
    public string Kind { get => kind; set => Set(ref kind, value); }
    public string Quantity { get => quantity; set => Set(ref quantity, value); }
    public string Notes { get => notes; set => Set(ref notes, value); }
    public IReadOnlyList<StockRow> Rows { get => rows; private set => Set(ref rows, value); }
    public IReadOnlyList<InventoryTransaction> Movements { get => movements; private set => Set(ref movements, value); }
    public StockRow? Selected { get => selected; set { Set(ref selected, value); Run(() => Movements = value is null ? [] : Service.Movements(value.ProductId)); } }
    private void Refresh() => Rows = Service.Stock();
}


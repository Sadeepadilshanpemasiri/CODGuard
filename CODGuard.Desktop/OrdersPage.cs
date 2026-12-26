using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;

namespace CODGuard.Desktop;

public sealed class LineEditor(long productId, string name, string sku, int quantity, decimal price, decimal cost, long existingId = 0) : Observable
{
    private string quantityText = quantity.ToString(CultureInfo.InvariantCulture), priceText = price.ToString("0.00", CultureInfo.InvariantCulture);
    public long ProductId { get; } = productId;
    public long ExistingId { get; } = existingId;
    public string Name { get; } = name;
    public string Sku { get; } = sku;
    public decimal Cost { get; } = cost;
    public string Quantity { get => quantityText; set => Set(ref quantityText, value); }
    public string Price { get => priceText; set => Set(ref priceText, value); }
}

public sealed class ReturnQualityEditor(long productId,string name,int quantity) : Observable
{
    private string restocked="0";
    public long ProductId { get; }=productId;
    public string Name { get; }=name;
    public int Quantity { get; }=quantity;
    public string Restocked { get=>restocked;set { Set(ref restocked,value);Raise(nameof(Damaged)); } }
    public string Damaged => int.TryParse(Restocked,out var n)&&n>=0&&n<=Quantity?(Quantity-n).ToString(CultureInfo.InvariantCulture):"Invalid";
}

public sealed class OrdersPage : OperationPage
{
    private IReadOnlyList<OrderRow> rows = [];
    private IReadOnlyList<Customer> customers = [];
    private IReadOnlyList<Product> products = [];
    private IReadOnlyList<CourierCompany> couriers = [];
    private OrderRow? selected;
    private OrderDetail? detail;
    private Customer? customer;
    private CustomerAddress? selectedAddress;
    private IReadOnlyList<CustomerAddress> addresses=[];
    private Product? product;
    private CourierCompany? courier, filterCourier;
    private DateTime? date = BusinessRules.BusinessDate, from, to;
    private string search = "", filterStatus = "", filterChannel = "", channel = "Facebook", payment = "COD";
    private string next = "", tracking = "", deliveryFee = "0.00", returnFee = "0.00", codFee = "0.00", disposition = "", reason = "";
    private int page, count;
    private string totals = "", customerAlert = "";
    private bool editing = true;
    private LineEditor? selectedLine;
    private Shipment? shipment;
    private bool loading;

    public OrdersPage(BusinessOperations service, Action changed, ILocalLog log) : base(service, changed, log)
    {
        NewCommand = ActionCommand(New);
        SearchCommand = ActionCommand(() => { page = 0; Refresh(); });
        ClearFiltersCommand = ActionCommand(() => { Search = ""; From = To = null; FilterCourier = null; FilterStatus = FilterChannel = ""; page = 0; Refresh(); });
        PrevCommand = ActionCommand(() => { if (page > 0) { page--; Refresh(); } });
        NextCommand = ActionCommand(() => { if ((page + 1) * 50 < count) { page++; Refresh(); } });
        QuickCustomerCommand = ActionCommand(() =>
        {
            RequireEdit();
            var existing = Service.FindCustomerByPhone(Value("Phone"));
            var id = existing?.Id ?? Service.SaveCustomer(new(0,Value("Name"),Value("Phone"),"",Value("Address"),Value("District"),Value("City"),""));
            Customers = Service.Customers(); Customer = Customers.Single(x => x.Id == id);
            Message = existing is null ? "Customer registered." : "Existing customer selected."; Changed();
        });
        AddLineCommand = ActionCommand(() =>
        {
            RequireEdit(); var p = Product ?? throw new ArgumentException("Select a product.");
            if (Lines.Any(x => x.ProductId == p.Id)) throw new ArgumentException("Product already added. Edit its quantity.");
            Lines.Add(new(p.Id,p.Name,p.Sku,1,Money.FromMinorUnits(p.UnitPriceMinor),Money.FromMinorUnits(p.UnitCostMinor)));
        });
        RemoveLineCommand = ActionCommand(() => { RequireEdit(); if (SelectedLine is not null) Lines.Remove(SelectedLine); });
        CalculateCommand = ActionCommand(Calculate);
        SaveCommand = ActionCommand(() =>
        {
            RequireEdit();
            var id = Service.SaveDraft(Draft()); RefreshAndSelect(id); Message = "Draft saved. Reserve stock when ready.";
        });
        ReserveCommand = ActionCommand(() =>
        {
            var d = Detail ?? throw new ArgumentException("Save a draft first.");
            var c = Courier ?? throw new ArgumentException("Select a courier.");
            if (!Confirm("Reserve stock and create a pending shipment?")) return;
            Service.Reserve(d.Order.Id,c.Id,DecimalValue(DeliveryFee),DecimalValue(ReturnFee),DecimalValue(CodFee),Tracking);
            RefreshAndSelect(d.Order.Id); Message = "Stock reserved.";
        });
        ReleaseCommand = ActionCommand(() =>
        {
            var id = Detail?.Order.Id ?? throw new ArgumentException("Choose an order.");
            if (!Confirm("Release reserved stock and reopen this draft?")) return;
            Service.ReleaseDraft(id); RefreshAndSelect(id); Message = "Reservation released.";
        });
        UpdateShipmentCommand = ActionCommand(() =>
        {
            var s = Shipment ?? throw new ArgumentException("Select a pending shipment.");
            var c = Courier ?? throw new ArgumentException("Select a courier.");
            Service.UpdatePendingShipment(s.Id,c.Id,DecimalValue(DeliveryFee),DecimalValue(ReturnFee),DecimalValue(CodFee),Tracking);
            RefreshAndSelect(s.OrderId); Message = "Pending shipment details saved.";
        });
        CancelCommand = ActionCommand(() =>
        {
            var id = Detail?.Order.Id ?? throw new ArgumentException("Select a saved order.");
            if (!Confirm("Cancel this draft?")) return;
            Service.CancelDraft(id); RefreshAndSelect(id); Message = "Draft cancelled.";
        });
        TransitionCommand = ActionCommand(() =>
        {
            var s = Shipment ?? throw new ArgumentException("Select a shipment.");
            if (!Confirm($"Change shipment to {NextStatus}?")) return;
            if(NextStatus=="Returned"&&Disposition=="Per product")
                Service.CompleteReturn(s.Id,QualityRows.Select(q=>new ReturnQualityLine(q.ProductId,IntValue(q.Restocked),IntValue(q.Damaged))).ToList(),Reason);
            else Service.Transition(s.Id,NextStatus,Disposition,Reason);
            RefreshAndSelect(s.OrderId); Message = "Shipment status updated.";
        });
        DisputeCommand = new Command(parameter => Run(() =>
        {
            var s = Shipment ?? throw new ArgumentException("Select a shipment.");
            Service.SetDispute(s.Id, (string?)parameter == "Dispute", Reason);
            RefreshAndSelect(s.OrderId); Message = "Settlement status updated.";
        }));
        BulkCommand = new Command(parameter => Run(() =>
        {
            var chosen = ((IList?)parameter)?.Cast<OrderRow>().ToList() ?? [];
            if (chosen.Count == 0 || chosen.Any(x => x.ShipmentStatus != "Pending Dispatch")) throw new ArgumentException("Select orders with pending shipments.");
            if (!Confirm($"Dispatch {chosen.Count} selected shipment(s)?")) return;
            var ids = chosen.Select(x => Service.Detail(x.Id).Shipments.Single(s => s.Status == "Pending Dispatch").Id).ToList();
            Service.BulkDispatch(ids); Refresh(); Changed(); Message = "Selected shipments dispatched.";
        }));
        PrintCommand = new Command(parameter => Run(() =>
        {
            var type = (string?)parameter ?? "";
            if (type == "Dispatch manifest") Documents.PrintManifest(Service.Profile(), Rows.Where(x => x.ShipmentStatus is "Pending Dispatch" or "Dispatched").Select(x => Service.Detail(x.Id)), Couriers,Service.CommercialPreferences());
            else Documents.PrintOrder(Service.Profile(), Detail ?? throw new ArgumentException("Select a saved order."), type,Service.CommercialPreferences());
        }));
        ImportCommand = ActionCommand(() => Import("Orders", Refresh));
        ExportCommand = ActionCommand(() =>
        {
            Export("Orders", FilteredExportRows());
        });
        Customers = Service.Customers(); Products = Service.Products().Where(x=>x.Active).ToList(); Couriers = Service.Couriers();
        New(); Refresh();
    }
    public ICommand NewCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand ClearFiltersCommand { get; }
    public ICommand PrevCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand QuickCustomerCommand { get; }
    public ICommand AddLineCommand { get; }
    public ICommand RemoveLineCommand { get; }
    public ICommand CalculateCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand ReserveCommand { get; }
    public ICommand ReleaseCommand { get; }
    public ICommand UpdateShipmentCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand TransitionCommand { get; }
    public ICommand DisputeCommand { get; }
    public ICommand BulkCommand { get; }
    public ICommand PrintCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ExportCommand { get; }
    public ObservableCollection<LineEditor> Lines { get; } = [];
    public ObservableCollection<ReturnQualityEditor> QualityRows { get; } = [];
    public IReadOnlyList<OrderRow> Rows { get => rows; private set => Set(ref rows,value); }
    public IReadOnlyList<Customer> Customers { get => customers; private set => Set(ref customers,value); }
    public IReadOnlyList<Product> Products { get => products; private set => Set(ref products,value); }
    public IReadOnlyList<CourierCompany> Couriers { get => couriers; private set => Set(ref couriers,value); }
    public OrderRow? Selected { get => selected; set { if (selected == value) return; Set(ref selected,value); if (!loading && value is not null) Run(() => Load(value.Id)); } }
    public OrderDetail? Detail { get => detail; private set => Set(ref detail,value); }
    public Customer? Customer { get => customer; set { Set(ref customer,value); if (!loading && value is not null) Run(() =>
    {
        Value("Name",value.Name); Value("Phone",value.Phone); Value("Address",value.Address); Value("District",value.District); Value("City",value.City);
        LoadAddresses(value);SelectedAddress=Addresses.FirstOrDefault();
        CustomerAlert = Service.CustomerHistory(value.Id).Alert;
    }); } }
    public IReadOnlyList<CustomerAddress> Addresses { get=>addresses;private set=>Set(ref addresses,value); }
    public CustomerAddress? SelectedAddress { get=>selectedAddress;set { Set(ref selectedAddress,value);if(!loading&&value is not null)
        {Value("Address",value.Address);Value("District",value.District);Value("City",value.City);} } }
    private void LoadAddresses(Customer? value)
    {
        Addresses=value is null?[]:[new CustomerAddress { CustomerId=value.Id,Label="Primary",Address=value.Address,District=value.District,City=value.City },..Service.Addresses(value.Id)];
    }
    public Product? Product { get => product; set => Set(ref product,value); }
    public CourierCompany? Courier { get => courier; set { Set(ref courier,value); if (value is not null && !loading) { DeliveryFee=Amount(value.DeliveryChargeMinor);ReturnFee=Amount(value.ReturnChargeMinor);CodFee=Amount(value.CodFeeMinor); } } }
    public CourierCompany? FilterCourier { get => filterCourier; set => Set(ref filterCourier,value); }
    public LineEditor? SelectedLine { get => selectedLine; set => Set(ref selectedLine,value); }
    public Shipment? Shipment { get => shipment; set { Set(ref shipment,value); Raise(nameof(NextStatuses)); NextStatus = NextStatuses.FirstOrDefault() ?? ""; } }
    public DateTime? Date { get => date; set => Set(ref date,value); }
    public DateTime? From { get => from; set => Set(ref from,value); }
    public DateTime? To { get => to; set => Set(ref to,value); }
    public string Search { get => search; set => Set(ref search,value); }
    public string FilterStatus { get => filterStatus; set => Set(ref filterStatus,value); }
    public string FilterChannel { get => filterChannel; set => Set(ref filterChannel,value); }
    public string Channel { get => channel; set => Set(ref channel,value); }
    public string Payment { get => payment; set => Set(ref payment,value); }
    public string NextStatus { get => next; set { Set(ref next,value);Raise(nameof(QualityVisible)); } }
    public string Tracking { get => tracking; set => Set(ref tracking,value); }
    public string DeliveryFee { get => deliveryFee; set => Set(ref deliveryFee,value); }
    public string ReturnFee { get => returnFee; set => Set(ref returnFee,value); }
    public string CodFee { get => codFee; set => Set(ref codFee,value); }
    public string Disposition { get => disposition; set { Set(ref disposition,value);Raise(nameof(QualityVisible)); } }
    public string Reason { get => reason; set => Set(ref reason,value); }
    public string TotalsText { get => totals; private set => Set(ref totals,value); }
    public string CustomerAlert { get => customerAlert; private set => Set(ref customerAlert,value); }
    public bool Editing { get => editing; private set => Set(ref editing,value); }
    public string[] Channels => BusinessRules.Channels;
    public string[] FilterChannels => ["", ..BusinessRules.Channels];
    public string[] FilterStatuses => ["", ..BusinessRules.OrderStatuses, ..BusinessRules.ShipmentStatuses.Distinct()];
    public string[] PaymentMethods => BusinessRules.PaymentMethods;
    public string[] Dispositions => ["","Restocked","Damaged","Per product"];
    public bool QualityVisible=>NextStatus=="Returned"&&Disposition=="Per product";
    public string[] NextStatuses => Shipment is null ? [] : BusinessRules.ShipmentStatuses.Where(x => BusinessRules.CanTransition(Shipment.Status,x)).ToArray();
    public string PageInfo => $"Page {page+1} of {Math.Max(1,(count+49)/50)} · {count} orders";
    private static bool Confirm(string text) => MessageBox.Show(text,"CODGuard LK",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;
    private void RequireEdit() { if (!Editing) throw new ArgumentException("Only saved drafts can be edited. Create a new order."); }
    private void Refresh()
    {
        var result=Service.Orders(new(Search,From,To,FilterCourier?.Id,FilterStatus ?? "",FilterChannel ?? "",page));
        Rows=result.Rows;count=result.Count;Raise(nameof(PageInfo));
    }
    private IEnumerable<IReadOnlyList<string>> FilteredExportRows()
    {
        for (var index=0;;index++)
        {
            var result=Service.Orders(new(Search,From,To,FilterCourier?.Id,FilterStatus??"",FilterChannel??"",index));
            foreach(var row in result.Rows)
            {
                var d=Service.Detail(row.Id);
                foreach(var l in d.Lines)
                    yield return [d.Order.OrderNumber,d.Order.OrderDate.ToString("yyyy-MM-dd"),d.Order.CustomerPhone,d.Order.CustomerName,d.Order.DeliveryAddress,
                        d.Order.District,d.Order.City,d.Order.Channel,d.Order.PaymentMethod,l.Sku,l.Quantity.ToString(CultureInfo.InvariantCulture),
                        Amount(l.UnitPriceMinor),Amount(d.Order.DiscountMinor),Amount(d.Order.DeliveryChargeMinor),Amount(d.Order.ActualCourierChargeMinor),
                        Amount(d.Order.AdvanceMinor),d.Order.Notes];
            }
            if((index+1)*50>=result.Count)yield break;
        }
    }
    private void RefreshAndSelect(long id)
    {
        Refresh(); Selected = Rows.FirstOrDefault(x=>x.Id==id); Load(id);Changed();
    }
    private void EditFields(Order? o) => Form(("Name","Customer name",o?.CustomerName ?? ""),("Phone","Customer phone",o?.CustomerPhone ?? ""),
        ("Address","Delivery address",o?.DeliveryAddress ?? ""),("District","District",o?.District ?? ""),("City","City",o?.City ?? ""),
        ("Discount","Discount (LKR)",Amount(o?.DiscountMinor??0)),("Delivery","Delivery collected (LKR)",Amount(o?.DeliveryChargeMinor??0)),
        ("Courier","Actual courier charge (LKR)",Amount(o?.ActualCourierChargeMinor??0)),("Advance","Advance (LKR)",Amount(o?.AdvanceMinor??0)),
        ("Notes","Customer notes",o?.Notes??""));
    private void New()
    {
        loading=true;
        try { Selected=null;Detail=null;Shipment=null;Customer=null;LoadAddresses(null);SelectedAddress=null;Product=null;Courier=Couriers.FirstOrDefault(c=>c.Id==Service.CommercialPreferences().DefaultCourierId);Date=BusinessRules.BusinessDate;Channel="Facebook";Payment="COD";
            Lines.Clear();QualityRows.Clear();EditFields(null);Editing=true;TotalsText="";CustomerAlert="";Tracking="";DeliveryFee=ReturnFee=CodFee="0.00";Disposition=Reason=""; }
        finally { loading=false; }
    }
    private void Load(long id)
    {
        loading=true;
        try
        {
            Detail=Service.Detail(id);var d=Detail; var o=d.Order;
            EditFields(o);Date=o.OrderDate;Channel=o.Channel;Payment=o.PaymentMethod;
            Customer=Customers.FirstOrDefault(x=>x.Id==o.CustomerId);LoadAddresses(Customer);
            SelectedAddress=Addresses.FirstOrDefault(a=>a.Address==o.DeliveryAddress&&a.District==o.District&&a.City==o.City);
            CustomerAlert=Service.CustomerHistory(o.CustomerId).Alert;
            Lines.Clear();foreach(var l in d.Lines) Lines.Add(new(l.ProductId,l.ProductName,l.Sku,l.Quantity,Money.FromMinorUnits(l.UnitPriceMinor),Money.FromMinorUnits(l.UnitCostMinor),l.Id));
            QualityRows.Clear();foreach(var l in d.Lines)QualityRows.Add(new(l.ProductId,l.ProductName,l.Quantity));
            Editing=o.Managed && o.Status=="Draft";
            Shipment=d.Shipments.OrderByDescending(x=>x.Id).FirstOrDefault(x=>x.Status!="Cancelled") ?? d.Shipments.LastOrDefault();
            Courier=Couriers.FirstOrDefault(x=>x.Id==Shipment?.CourierCompanyId);
            Tracking=o.Status=="Draft"?"":Shipment?.TrackingNumber??"";DeliveryFee=Amount(Shipment?.DeliveryChargeMinor??o.ActualCourierChargeMinor);
            ReturnFee=Amount(Shipment?.ReturnChargeMinor??0);CodFee=Amount(Shipment?.CodFeeMinor??0);Disposition=Reason="";
            DisplayTotals(d.Totals);
        }
        finally { loading=false; }
    }
    private OrderDraft Draft() => new(Detail?.Order.Id??0,Date??throw new ArgumentException("Choose an order date."),Customer?.Id??0,
        Value("Name"),Value("Phone"),Value("Address"),Value("District"),Value("City"),Channel,Payment,
        DecimalValue(Value("Discount")),DecimalValue(Value("Delivery")),DecimalValue(Value("Courier")),DecimalValue(Value("Advance")),Value("Notes"),
        Lines.Select(l=>new DraftLine(l.ProductId,IntValue(l.Quantity),DecimalValue(l.Price),l.ExistingId)).ToList());
    private void Calculate()
    {
        var d=Draft();var result=BusinessRules.Calculate(d.Lines.Select(l=>new OrderPriceLine(l.Quantity,l.Price,
            Money.FromMinorUnits(Detail?.Lines.FirstOrDefault(p=>p.ProductId==l.ProductId)?.UnitCostMinor ?? Products.FirstOrDefault(p=>p.Id==l.ProductId)?.UnitCostMinor??0))),d.Discount,d.Delivery,d.Advance,d.PaymentMethod);
        DisplayTotals(result);
    }
    private void DisplayTotals(OrderTotals t) => TotalsText=$"Subtotal LKR {Amount(t.SubtotalMinor)}  ·  Total LKR {Amount(t.TotalMinor)}  ·  COD LKR {Amount(t.CodMinor)}  ·  Credit LKR {Amount(t.CustomerBalanceMinor)}";
}


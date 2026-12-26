using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;

namespace CODGuard.Desktop;

public sealed record MessageOption(string Key,string Title);
public sealed class MessagesPage : OperationPage
{
    private string phone="",body="";
    private FinanceOrderChoice? order;
    private CourierCompany? courier;
    private MessageOption? template;
    public MessagesPage(BusinessOperations service,Action changed,ILocalLog log):base(service,changed,log)
    {
        Orders=Service.FinanceOrders();Couriers=Service.Couriers();
        Templates=new[]{"Order confirmation","Dispatch update","Delivery follow-up","Advance payment confirmation","Courier payment inquiry"}
            .Select(t=>new MessageOption(t,UiText.Get(t))).ToList();Template=Templates[0];
        GenerateCommand=ActionCommand(Generate);
        CopyCommand=ActionCommand(()=>
        {
            if(string.IsNullOrWhiteSpace(Body))throw new ArgumentException("Prepare a message first.");
            Clipboard.SetText(Body);Message=UiText.Get("Message copied.");
        });
        OpenCommand=ActionCommand(()=>
        {
            if(string.IsNullOrWhiteSpace(Body))throw new ArgumentException("Prepare a message first.");
            var digits=BusinessRules.NormalizePhone(Phone).TrimStart('+');
            if(MessageBox.Show(UiText.Get("Open WhatsApp with this phone number and message? You will still need to send it yourself."),"CODGuard LK",
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            Process.Start(new ProcessStartInfo("https://wa.me/"+digits+"?text="+Uri.EscapeDataString(Body)){UseShellExecute=true});
        });
    }
    public IReadOnlyList<FinanceOrderChoice> Orders{get;}
    public IReadOnlyList<CourierCompany> Couriers{get;}
    public IReadOnlyList<MessageOption> Templates{get;}
    public FinanceOrderChoice? Order{get=>order;set=>Set(ref order,value);}
    public CourierCompany? Courier{get=>courier;set=>Set(ref courier,value);}
    public MessageOption? Template{get=>template;set=>Set(ref template,value);}
    public string Phone{get=>phone;set=>Set(ref phone,value);}
    public string Body{get=>body;set=>Set(ref body,value);}
    public ICommand GenerateCommand{get;} public ICommand CopyCommand{get;} public ICommand OpenCommand{get;}
    private void Generate()
    {
        var name=Service.Profile()?.Name??"CODGuard LK";
        if(Template?.Key=="Courier payment inquiry")
        {
            var c=Courier??throw new ArgumentException("Select a courier.");
            var rows=Service.Recovery(new(CourierId:c.Id)).Rows.Where(r=>r.OutstandingMinor>0||r.RequiresInvestigation).Take(25).ToList();
            if(rows.Count==0)throw new ArgumentException("No payments require review in the current filter.");
            Body=string.Format(UiText.Get("Hello {0}, please verify the courier payments for the following shipments. Thank you, {1}."),c.Name,name)+"\n"+
                string.Join("\n",rows.Select(r=>$"{r.Tracking} · LKR {Amount(r.OutstandingMinor)}"));
            Phone=c.Contact;return;
        }
        var d=Service.Detail(Order?.Id??throw new ArgumentException("Select an order."));
        var shipment=d.Shipments.LastOrDefault(x=>x.Status!="Cancelled");
        var format=Template?.Key switch
        {
            "Dispatch update"=>"Hello {0}, order {1} has been dispatched. Tracking: {2}. Thank you, {3}.",
            "Delivery follow-up"=>"Hello {0}, please let us know if order {1} arrived. Tracking: {2}. Thank you, {3}.",
            "Advance payment confirmation"=>"Hello {0}, we recorded an advance of LKR {2} for order {1}. Thank you, {3}.",
            _=>"Hello {0}, we have recorded order {1}, total LKR {2}. Thank you, {3}."
        };
        var detail=Template?.Key switch
        {
            "Dispatch update" when shipment?.DispatchedUtc is null=>throw new ArgumentException("Dispatch the shipment before preparing a dispatch update."),
            "Dispatch update" or "Delivery follow-up"=>shipment?.TrackingNumber??"—",
            "Advance payment confirmation" when d.Order.AdvanceMinor==0=>throw new ArgumentException("No advance payment is recorded."),
            "Advance payment confirmation"=>Amount(d.Order.AdvanceMinor),
            _=>Amount(d.Totals.TotalMinor)
        };
        Phone=d.Order.CustomerPhone;Body=string.Format(UiText.Get(format),d.Order.CustomerName,d.Order.OrderNumber,detail,name);
    }
}

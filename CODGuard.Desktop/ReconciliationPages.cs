using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;

namespace CODGuard.Desktop;

public sealed class ReconciliationPage : OperationPage
{
    private CourierCompany? courier;
    private BatchRow? batch;
    private StatementRecord? record;
    private ShipmentChoice? match;
    private string reason="",filter="All",shipmentSearch="",summary="",recordDetails="",candidates="";
    private IReadOnlyList<BatchRow> batches=[];
    private IReadOnlyList<StatementRecord> records=[],allRecords=[];
    private IReadOnlyList<ShipmentChoice> matches=[],allMatches=[];
    private IReadOnlyList<StatementDecision> decisions=[];
    public ReconciliationPage(BusinessOperations service,Action changed,ILocalLog log) : base(service,changed,log)
    {
        Couriers=service.Couriers();
        ImportCommand=ActionCommand(()=>
        {
            var dialog=new StatementImportWindow(Service,Log,Courier?.Id){Owner=System.Windows.Application.Current.MainWindow};
            if(dialog.ShowDialog()==true&&dialog.ImportedBatchId is long id)
            {
                Courier=null;Refresh(id);Changed();Message="Statement stored for review. No bank receipt was confirmed.";
            }
        });
        RefreshCommand=ActionCommand(()=>Refresh(Batch?.Id));
        ClearCourierCommand=ActionCommand(()=>{Courier=null;Refresh(null);});
        ApproveCommand=ActionCommand(()=>
        {
            var r=Record??throw new ArgumentException("Select a statement row.");
            var shipment=Match??throw new ArgumentException("Choose a verified shipment.");
            if(!Confirm("Approve this courier-reported match? This does not confirm money in the bank."))return;
            Service.ApproveStatement(r.Id,shipment.Id,Reason);Reload(r.Id);Message="Reported match approved.";
        });
        RejectCommand=ActionCommand(()=>
        {
            var r=Record??throw new ArgumentException("Select a statement row.");
            if(!Confirm("Reject this statement record with the entered reason?"))return;
            Service.RejectStatement(r.Id,Reason);Reload(r.Id);Message="Statement record rejected.";
        });
        ReverseCommand=ActionCommand(()=>
        {
            var r=Record??throw new ArgumentException("Select an approved statement row.");
            if(!Confirm("Reverse this reported match? Confirmed bank receipts remain separate."))return;
            Service.ReverseStatement(r.Id,Reason);Reload(r.Id);Message="Reported match reversed.";
        });
        BatchApproveCommand=ActionCommand(()=>
        {
            var id=Batch?.Id??throw new ArgumentException("Select an imported batch.");
            if(!Confirm("Approve all review-free exact matches in this batch? Exceptions remain pending. No bank receipt will be confirmed."))return;
            var count=Service.ApproveBatch(id,Reason);Refresh(id);Changed();Message=$"{count} reported matches approved.";
        });
        BatchReverseCommand=ActionCommand(()=>
        {
            var id=Batch?.Id??throw new ArgumentException("Select a batch.");
            if(!Confirm("Reverse all approved statement records in this batch? Bank receipts are unaffected."))return;
            var count=Service.ReverseBatch(id,Reason);Refresh(id);Changed();Message=$"{count} reported matches reversed.";
        });
        Refresh(null);
    }
    public IReadOnlyList<CourierCompany> Couriers{get;}
    public string[] Filters{get;}=["All","Pending","Exceptions","Approved","Rejected","Reversed","Duplicate","Invalid"];
    public CourierCompany? Courier{get=>courier;set=>Set(ref courier,value);}
    public IReadOnlyList<BatchRow> Batches{get=>batches;private set=>Set(ref batches,value);}
    public BatchRow? Batch{get=>batch;set{if(batch==value)return;Set(ref batch,value);Run(()=>LoadBatch());}}
    public IReadOnlyList<StatementRecord> Records{get=>records;private set=>Set(ref records,value);}
    public StatementRecord? Record{get=>record;set{if(record==value)return;Set(ref record,value);Run(()=>LoadRecord());}}
    public IReadOnlyList<ShipmentChoice> Matches{get=>matches;private set=>Set(ref matches,value);}
    public ShipmentChoice? Match{get=>match;set=>Set(ref match,value);}
    public IReadOnlyList<StatementDecision> Decisions{get=>decisions;private set=>Set(ref decisions,value);}
    public string Filter{get=>filter;set{Set(ref filter,value);ApplyFilter();}}
    public string ShipmentSearch{get=>shipmentSearch;set{Set(ref shipmentSearch,value);ApplyMatchFilter();}}
    public string Reason{get=>reason;set=>Set(ref reason,value);}
    public string Summary{get=>summary;private set=>Set(ref summary,value);}
    public string RecordDetails{get=>recordDetails;private set=>Set(ref recordDetails,value);}
    public string Candidates{get=>candidates;private set=>Set(ref candidates,value);}
    public ICommand ImportCommand{get;}
    public ICommand RefreshCommand{get;}
    public ICommand ClearCourierCommand{get;}
    public ICommand ApproveCommand{get;}
    public ICommand RejectCommand{get;}
    public ICommand ReverseCommand{get;}
    public ICommand BatchApproveCommand{get;}
    public ICommand BatchReverseCommand{get;}

    private static bool Confirm(string text)=>MessageBox.Show(text,"CODGuard LK",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;
    private void Refresh(long? id)
    {
        Batches=Service.Batches(Courier?.Id);
        Batch=Batches.FirstOrDefault(x=>x.Id==id)??Batches.FirstOrDefault();
        LoadBatch();
    }
    private void Reload(long rowId)
    {
        var id=Batch?.Id;Refresh(id);Record=Records.FirstOrDefault(x=>x.Id==rowId);Changed();
    }
    private void LoadBatch()
    {
        allRecords=Batch is null?[]:Service.StatementRows(Batch.Id);
        allMatches=Batch is null?[]:Service.ShipmentChoices(Couriers.FirstOrDefault(x=>x.Name==Batch.Courier)?.Id);
        ShipmentSearch="";ApplyMatchFilter();
        var approved=allRecords.Where(x=>x.State=="Approved"&&x.StatementType!=ReconciliationRules.Collection).Sum(x=>x.NetMinor??0);
        var pending=allRecords.Count(x=>x.State=="Pending");
        Summary=Batch is null?"Choose or import a statement.":$"{allRecords.Count} rows • {pending} pending review • approved reported remittance LKR {Amount(approved)}\nSHA-256 {Batch.Fingerprint} · {Batch.FileBytes:N0} bytes";
        ApplyFilter();
    }
    private void ApplyFilter()
    {
        Records=allRecords.Where(r=>Filter=="All"||r.State==Filter||(Filter=="Exceptions"&&(r.RequiresReview||r.State is "Invalid" or "Duplicate"))).ToList();
        if(Record is null||!Records.Any(x=>x.Id==Record.Id))Record=Records.FirstOrDefault();
    }
    private void ApplyMatchFilter()
    {
        Matches=allMatches.Where(x=>x.Label.Contains(ShipmentSearch,StringComparison.OrdinalIgnoreCase)).ToList();
    }
    private void LoadRecord()
    {
        Reason="";ShipmentSearch="";
        if(Record is not StatementRecord r){Match=null;Decisions=[];RecordDetails="";Candidates="";return;}
        var ids=r.CandidateIds.Split(',',StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        Candidates=string.Join("\n",allMatches.Where(x=>ids.Contains(x.Id.ToString(CultureInfo.InvariantCulture))).Select(x=>x.Label));
        Match=Matches.FirstOrDefault(x=>x.Id==(r.MatchedShipmentId??r.ProposedShipmentId));
        Decisions=Service.Decisions(r.Id);
        string MoneyText(long? value)=>value is long v?Amount(v):"not supplied";
        RecordDetails=$"Source row {r.SourceRow} | Reference: {r.TransactionReference} | Delivery: {r.DeliveryStatus} {r.DeliveryDate:yyyy-MM-dd} | Settlement date: {r.SettlementDate:yyyy-MM-dd}\n"
            +$"COD {MoneyText(r.CodMinor)} · Delivery fee {MoneyText(r.DeliveryFeeMinor)} · Return fee {MoneyText(r.ReturnFeeMinor)} · COD fee {MoneyText(r.CodFeeMinor)} · Other {MoneyText(r.OtherDeductionMinor)} · Net {MoneyText(r.NetMinor)} LKR\n{r.MatchReason}\nSource values: {r.SourceJson}";
    }
}

public sealed class AllocationDraft(ShipmentChoice shipment,long amountMinor,string reason)
{
    public ShipmentChoice Shipment{get;}=shipment;
    public string Tracking=>Shipment.Label;
    public long AmountMinor{get;}=amountMinor;
    public string Reason{get;}=reason;
}

public sealed class RecoveryPage : OperationPage
{
    private CourierCompany? courier,bankCourier,termsCourier;
    private string status="",search="",minimum="",maximum="",bankReference="",bankAmount="",bankNote="",allocateAmount="",allocateReason="",reverseReason="",correctionAmount="",correctionReason="",tolerance="0.00";
    private DateTime? from,to,receiptDate=BusinessRules.BusinessDate;
    private RecoveryResult? result;
    private RecoveryRow? selected;
    private ReceiptRow? receipt;
    private AllocationRow? allocation;
    private ExpectedAdjustment? adjustment;
    private ShipmentChoice? allocationShipment;
    private IReadOnlyList<RecoveryRow> rows=[];
    private IReadOnlyList<ReceiptRow> receipts=[];
    private IReadOnlyList<AllocationRow> allocations=[];
    private IReadOnlyList<ExpectedAdjustment> adjustments=[];
    private IReadOnlyList<ShipmentChoice> allocationShipments=[];
    private bool deductDelivery=true,deductReturn=true,deductCod=true,shipmentDelivery=true,shipmentReturn=true,shipmentCod=true;
    private string detailText="",receiptText="";
    public RecoveryPage(BusinessOperations service,Action changed,ILocalLog log) : base(service,changed,log)
    {
        Couriers=service.Couriers();BankCourier=Couriers.FirstOrDefault();TermsCourier=Couriers.FirstOrDefault();
        SearchCommand=ActionCommand(Refresh);
        ClearCommand=ActionCommand(()=>{Courier=null;Status=Search=Minimum=Maximum="";From=To=null;Refresh();});
        ConfirmReceiptCommand=ActionCommand(()=>
        {
            var c=BankCourier??throw new ArgumentException("Select the courier for this receipt.");
            var amount=PositiveMinor(BankAmount);
            if(!Confirm($"Confirm from your bank records that LKR {Amount(amount)} was actually received from {c.Name} (reference {BankReference})?"))return;
            var id=Service.ConfirmBankReceipt(c.Id,BankReference,ReceiptDate??throw new ArgumentException("Choose bank receipt date."),amount,BankNote);
            BankReference=BankAmount=BankNote="";if(Courier is not null)Courier=c;Refresh();Receipt=Receipts.FirstOrDefault(r=>r.Id==id);Message="Bank receipt confirmed; allocate it to shipments.";
        });
        AddAllocationCommand=ActionCommand(()=>
        {
            var r=Receipt??throw new ArgumentException("Select an active bank receipt.");
            var s=AllocationShipment??throw new ArgumentException("Choose a shipment.");
            var amount=PositiveMinor(AllocateAmount);
            if(r.Reversed||DraftAllocations.Any(x=>x.Shipment.Id==s.Id))throw new ArgumentException("Use a distinct shipment and an active receipt.");
            if(amount+DraftAllocations.Sum(x=>x.AmountMinor)>r.AvailableMinor)throw new ArgumentException("Allocation exceeds available confirmed bank amount.");
            if(string.IsNullOrWhiteSpace(AllocateReason))throw new ArgumentException("Enter an allocation reason, including any excess payment.");
            DraftAllocations.Add(new(s,amount,AllocateReason));AllocateAmount=AllocateReason="";
        });
        RemoveAllocationCommand=new Command(p=>Run(()=>{if(p is AllocationDraft d)DraftAllocations.Remove(d);}));
        CommitAllocationsCommand=ActionCommand(()=>
        {
            var r=Receipt??throw new ArgumentException("Select a bank receipt.");
            if(DraftAllocations.Count==0)throw new ArgumentException("Add an allocation first.");
            if(!Confirm($"Allocate LKR {Amount(DraftAllocations.Sum(x=>x.AmountMinor))} of confirmed funds? Excess allocations remain visible as discrepancies."))return;
            Service.AllocateReceipt(r.Id,DraftAllocations.Select(x=>new AllocationInput(x.Shipment.Id,x.AmountMinor,x.Reason)).ToList());
            Refresh();Receipt=Receipts.FirstOrDefault(x=>x.Id==r.Id);Message="Confirmed receipt allocations saved atomically.";
        });
        ReverseAllocationCommand=ActionCommand(()=>
        {
            var a=Allocation??throw new ArgumentException("Select an active allocation.");
            if(!Confirm("Reverse this receipt allocation?"))return;
            Service.ReverseAllocation(a.Id,ReverseReason);Refresh();Message="Allocation reversed. Receipt balance restored.";
        });
        ReverseReceiptCommand=ActionCommand(()=>
        {
            var r=Receipt??throw new ArgumentException("Select a receipt.");
            if(!Confirm("Reverse the bank receipt and all active allocations? Use this only to correct the confirmed bank record."))return;
            Service.ReverseReceipt(r.Id,ReverseReason);Refresh();Message="Bank receipt and allocations reversed.";
        });
        SaveTermsCommand=ActionCommand(()=>
        {
            var c=TermsCourier??throw new ArgumentException("Select a courier.");
            Service.SaveTerms(new(c.Id,DeductDelivery,DeductReturn,DeductCod,BusinessRules.NonnegativeMoney(DecimalValue(Tolerance))));
            Refresh();Message="Courier terms saved. Deduction defaults apply to future shipments.";
        });
        CorrectTermsCommand=ActionCommand(()=>
        {
            var r=Selected??throw new ArgumentException("Select a shipment.");
            if(!Confirm("Correct this shipment's expected fee treatment using the entered reason?"))return;
            Service.CorrectShipmentTerms(r.ShipmentId,ShipmentDelivery,ShipmentReturn,ShipmentCod,CorrectionReason);
            Refresh();Message="Shipment fee treatment corrected and audited.";
        });
        AdjustExpectedCommand=ActionCommand(()=>
        {
            var r=Selected??throw new ArgumentException("Select a shipment.");
            if(!Confirm("Apply a signed change to expected net remittance?"))return;
            Service.AdjustExpected(r.ShipmentId,Money.ToMinorUnits(DecimalValue(CorrectionAmount)),CorrectionReason);
            Refresh();Message="Expected amount correction saved.";
        });
        ReverseAdjustmentCommand=ActionCommand(()=>
        {
            var a=Adjustment??throw new ArgumentException("Select an expected adjustment.");
            if(!Confirm("Reverse the expected adjustment?"))return;
            Service.ReverseExpectedAdjustment(a.Id,CorrectionReason);Refresh();Message="Expected amount correction reversed.";
        });
        DisputeCommand=new Command(p=>Run(()=>
        {
            var r=Selected??throw new ArgumentException("Select a shipment.");
            Service.SetDispute(r.ShipmentId,(string?)p=="Dispute",CorrectionReason);Refresh();Message="Dispute review status saved.";
        }));
        ExportInquiryCommand=ActionCommand(()=>
        {
            var dialog=new SaveFileDialog{Filter="Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv",FileName="CODGuard-payment-inquiry.xlsx"};
            if(dialog.ShowDialog()!=true)return;
            var review=InquiryRows();
            if(review.Count==0)throw new ArgumentException("No shipments requiring review in the current filter.");
            Spreadsheets.Export(dialog.FileName,["Tracking","Order","Courier","Expected (LKR)","Reported (LKR)","Confirmed (LKR)","Outstanding (LKR)","Overdue days","Review"],
                review.Select(r=>(IReadOnlyList<string>)[r.Tracking,r.OrderNumber,r.Courier,Amount(r.ExpectedMinor),Amount(r.ReportedMinor),Amount(r.ConfirmedMinor),Amount(r.OutstandingMinor),
                    r.OverdueDays.ToString(CultureInfo.InvariantCulture),"Payment requires verification. "+r.Discrepancies]));
            Message="Payment inquiry exported.";
        });
        PrintInquiryCommand=ActionCommand(()=>Documents.PrintInquiry(Service.Profile(),InquiryRows()));
        SyntheticCommand=ActionCommand(()=>
        {
            if(!Confirm("Create the clearly labeled synthetic acceptance example in this demo workspace?"))return;
            var id=Service.CreateSyntheticReconciliationExample();Couriers=Service.Couriers();Courier=Couriers.Single(x=>x.Id==id);
            BankCourier=TermsCourier=Courier;Status=Search=Minimum=Maximum="";From=To=null;Refresh();
            Message="Synthetic acceptance example only: expected LKR 13,150; confirmed LKR 7,200; outstanding LKR 5,950.";
        });
        Refresh();
    }
    private IReadOnlyList<CourierCompany> couriers=[];
    public IReadOnlyList<CourierCompany> Couriers{get=>couriers;private set=>Set(ref couriers,value);}
    public bool CanCreateSynthetic=>Service.CanCreateSyntheticExample;
    public string[] Statuses=>["",..BusinessRules.SettlementStatuses,"Overdue","Requires investigation"];
    public CourierCompany? Courier{get=>courier;set=>Set(ref courier,value);}
    public string Status{get=>status;set=>Set(ref status,value);}
    public string Search{get=>search;set=>Set(ref search,value);}
    public string Minimum{get=>minimum;set=>Set(ref minimum,value);}
    public string Maximum{get=>maximum;set=>Set(ref maximum,value);}
    public DateTime? From{get=>from;set=>Set(ref from,value);}
    public DateTime? To{get=>to;set=>Set(ref to,value);}
    public RecoveryResult? Result{get=>result;private set=>Set(ref result,value);}
    public IReadOnlyList<RecoveryRow> Rows{get=>rows;private set=>Set(ref rows,value);}
    public RecoveryRow? Selected{get=>selected;set{if(selected==value)return;Set(ref selected,value);Run(LoadDetail);}}
    public string DetailText{get=>detailText;private set=>Set(ref detailText,value);}
    public CourierCompany? BankCourier{get=>bankCourier;set=>Set(ref bankCourier,value);}
    public string BankReference{get=>bankReference;set=>Set(ref bankReference,value);}
    public string BankAmount{get=>bankAmount;set=>Set(ref bankAmount,value);}
    public string BankNote{get=>bankNote;set=>Set(ref bankNote,value);}
    public DateTime? ReceiptDate{get=>receiptDate;set=>Set(ref receiptDate,value);}
    public IReadOnlyList<ReceiptRow> Receipts{get=>receipts;private set=>Set(ref receipts,value);}
    public ReceiptRow? Receipt{get=>receipt;set{if(receipt==value)return;Set(ref receipt,value);Run(LoadReceipt);}}
    public IReadOnlyList<AllocationRow> Allocations{get=>allocations;private set=>Set(ref allocations,value);}
    public AllocationRow? Allocation{get=>allocation;set=>Set(ref allocation,value);}
    public string ReceiptText{get=>receiptText;private set=>Set(ref receiptText,value);}
    public IReadOnlyList<ShipmentChoice> AllocationShipments{get=>allocationShipments;private set=>Set(ref allocationShipments,value);}
    public ShipmentChoice? AllocationShipment{get=>allocationShipment;set=>Set(ref allocationShipment,value);}
    public string AllocateAmount{get=>allocateAmount;set=>Set(ref allocateAmount,value);}
    public string AllocateReason{get=>allocateReason;set=>Set(ref allocateReason,value);}
    public ObservableCollection<AllocationDraft> DraftAllocations{get;}=[];
    public string ReverseReason{get=>reverseReason;set=>Set(ref reverseReason,value);}
    public CourierCompany? TermsCourier{get=>termsCourier;set{Set(ref termsCourier,value);if(value is not null)Run(()=>LoadTerms(value.Id));}}
    public bool DeductDelivery{get=>deductDelivery;set=>Set(ref deductDelivery,value);}
    public bool DeductReturn{get=>deductReturn;set=>Set(ref deductReturn,value);}
    public bool DeductCod{get=>deductCod;set=>Set(ref deductCod,value);}
    public string Tolerance{get=>tolerance;set=>Set(ref tolerance,value);}
    public bool ShipmentDelivery{get=>shipmentDelivery;set=>Set(ref shipmentDelivery,value);}
    public bool ShipmentReturn{get=>shipmentReturn;set=>Set(ref shipmentReturn,value);}
    public bool ShipmentCod{get=>shipmentCod;set=>Set(ref shipmentCod,value);}
    public string CorrectionAmount{get=>correctionAmount;set=>Set(ref correctionAmount,value);}
    public string CorrectionReason{get=>correctionReason;set=>Set(ref correctionReason,value);}
    public IReadOnlyList<ExpectedAdjustment> Adjustments{get=>adjustments;private set=>Set(ref adjustments,value);}
    public ExpectedAdjustment? Adjustment{get=>adjustment;set=>Set(ref adjustment,value);}
    public ICommand SearchCommand{get;}
    public ICommand ClearCommand{get;}
    public ICommand ConfirmReceiptCommand{get;}
    public ICommand AddAllocationCommand{get;}
    public ICommand RemoveAllocationCommand{get;}
    public ICommand CommitAllocationsCommand{get;}
    public ICommand ReverseAllocationCommand{get;}
    public ICommand ReverseReceiptCommand{get;}
    public ICommand SaveTermsCommand{get;}
    public ICommand CorrectTermsCommand{get;}
    public ICommand AdjustExpectedCommand{get;}
    public ICommand ReverseAdjustmentCommand{get;}
    public ICommand DisputeCommand{get;}
    public ICommand ExportInquiryCommand{get;}
    public ICommand PrintInquiryCommand{get;}
    public ICommand SyntheticCommand{get;}

    private static bool Confirm(string text)=>MessageBox.Show(text,"CODGuard LK",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;
    private static long PositiveMinor(string value){var amount=BusinessRules.NonnegativeMoney(DecimalValue(value));if(amount<=0)throw new ArgumentException("Enter a positive amount.");return amount;}
    private long? Bound(string value)=>string.IsNullOrWhiteSpace(value)?null:BusinessRules.NonnegativeMoney(DecimalValue(value));
    private void Refresh()
    {
        var rowId=Selected?.ShipmentId;var receiptId=Receipt?.Id;
        var min=Bound(Minimum);var max=Bound(Maximum);
        if(min.HasValue&&max.HasValue&&min>max)throw new ArgumentException("Minimum outstanding cannot exceed maximum.");
        if(From.HasValue&&To.HasValue&&From>To)throw new ArgumentException("From date cannot be after to date.");
        Result=Service.Recovery(new(Courier?.Id,Status??"",From,To,Search,min,max));Rows=Result.Rows;
        Selected=Rows.FirstOrDefault(r=>r.ShipmentId==rowId)??Rows.FirstOrDefault();LoadDetail();
        Receipts=Service.Receipts(Courier?.Id);Receipt=Receipts.FirstOrDefault(r=>r.Id==receiptId);LoadReceipt();Changed();
    }
    private void LoadDetail()
    {
        if(Selected is not RecoveryRow r){DetailText="Choose a shipment to inspect.";Adjustments=[];return;}
        string Format(long? n)=>n.HasValue?Amount(n.Value):"not available";
        DetailText=$"{r.Tracking} | {r.OrderNumber} | {r.SettlementStatus}\n"
            +$"Customer total {Format(r.CustomerReceivableMinor)} · advance {Format(r.AdvanceMinor)} · expected COD {Amount(r.ExpectedCodMinor)} · reported COD {Format(r.ReportedCodMinor)} LKR\n"
            +$"Withheld fees {Amount(r.WithheldFeesMinor)} · separately paid fees {Amount(r.SeparateFeesMinor)} · fee liability {Amount(r.FeeLiabilityMinor)} · expected correction {Amount(r.CorrectionMinor)} LKR\n"
            +$"Expected net {Amount(r.ExpectedMinor)} · reported {Amount(r.ReportedMinor)} · confirmed {Amount(r.ConfirmedMinor)} · outstanding {Amount(r.OutstandingMinor)} · excess {Amount(r.ExcessMinor)} · unverified legacy {Amount(r.LegacyRecordedMinor)} LKR\n"
            +r.Discrepancies;
        var shipment=Service.Shipment(r.ShipmentId);
        ShipmentDelivery=shipment.DeductDeliveryFee;ShipmentReturn=shipment.DeductReturnFee;ShipmentCod=shipment.DeductCodFee;
        Adjustments=Service.ExpectedAdjustments(r.ShipmentId);
    }
    private void LoadReceipt()
    {
        DraftAllocations.Clear();Allocation=null;
        if(Receipt is not ReceiptRow r){Allocations=[];AllocationShipments=[];AllocationShipment=null;ReceiptText="Select a bank receipt to allocate.";return;}
        Allocations=Service.Allocations(r.Id);AllocationShipments=Service.ShipmentChoices().Where(x=>x.CourierId==Couriers.FirstOrDefault(c=>c.Name==r.Courier)?.Id&&(x.Status is "Delivered" or "Returned"||x.Status=="Return In Transit"&&x.WasDelivered)).ToList();
        AllocationShipment=AllocationShipments.FirstOrDefault(x=>x.Id==Selected?.ShipmentId);
        ReceiptText=$"{r.Reference} · available LKR {Amount(r.AvailableMinor)} · {(r.Reversed?"Reversed":"Confirmed in bank")}";
    }
    private void LoadTerms(long id)
    {
        var terms=Service.Terms(id);DeductDelivery=terms.DeductDelivery;DeductReturn=terms.DeductReturn;DeductCod=terms.DeductCod;Tolerance=Amount(terms.ToleranceMinor);
    }
    private IReadOnlyList<RecoveryRow> InquiryRows()
    {
        var rows=Rows.Where(r=>r.OutstandingMinor>0||r.RequiresInvestigation||r.ExcessMinor>0).ToList();
        if(rows.Select(r=>r.CourierId).Distinct().Count()>1)throw new ArgumentException("Select one courier before generating a payment inquiry.");
        return rows;
    }
}


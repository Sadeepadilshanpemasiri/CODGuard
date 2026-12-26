using CODGuard.Core;

namespace CODGuard.Application;

public sealed record StatementSource(string FileName, long FileBytes, string Fingerprint, ImportTable Table);
public sealed record StatementPreview(StatementSource Source, long CourierId, string StatementType,
    IReadOnlyDictionary<string,int> Mapping, string DateFormat, IReadOnlyList<StatementRecord> Records, bool DuplicateFile, int UnmatchedDelivered)
{
    public int AutoMatched => Records.Count(x => x.State=="Pending"&&!x.RequiresReview && (x.MatchKind is "Exact tracking" or "Verified order reference"));
    public int Exceptions => Records.Count - AutoMatched;
}
public sealed record MappingProfileData(string DateFormat, IReadOnlyDictionary<string,string> Headers);
public sealed record BatchRow(long Id, string FileName, string Courier, string StatementType, DateTime ImportedUtc,
    int Rows, int Approved, int Pending, int Exceptions, string Fingerprint, long FileBytes);
public sealed record ShipmentChoice(long Id, long CourierId, string Tracking, string OrderNumber, string Status, long CodMinor, bool WasDelivered=false)
{
    public string Label => $"{Tracking} | {OrderNumber} | {Status}";
}
public sealed record ReceiptRow(long Id, string Reference, string Courier, DateTime ReceiptDate, long AmountMinor,
    long AllocatedMinor, bool Reversed, string Note, DateTime ConfirmedUtc, string ReversalReason, DateTime? ReversedUtc)
{
    public long AvailableMinor => Reversed ? 0 : AmountMinor - AllocatedMinor;
}
public sealed record AllocationInput(long ShipmentId, long AmountMinor, string Reason);
public sealed record AllocationRow(long Id, long ShipmentId, string Tracking, long AmountMinor, string Reason, bool Reversed,
    DateTime CreatedUtc,string ReversalReason,DateTime? ReversedUtc);
public sealed record RecoveryFilter(long? CourierId = null, string Status = "", DateTime? From = null, DateTime? To = null,
    string Search = "", long? MinimumOutstanding = null, long? MaximumOutstanding = null, DateTime? AsOf = null);
public sealed record RecoveryRow(long ShipmentId, long CourierId, string Courier, string Tracking, string OrderNumber,
    string ShipmentStatus, string SettlementStatus, DateTime? DeliveredDate, DateTime? DueDate,
    long? CustomerReceivableMinor, long? AdvanceMinor, long ExpectedCodMinor, long WithheldFeesMinor,
    long SeparateFeesMinor, long FeeLiabilityMinor, long CorrectionMinor, long ExpectedMinor, long? ReportedCodMinor,
    long ReportedMinor, long ConfirmedMinor, long LegacyRecordedMinor, long OutstandingMinor, long ExcessMinor,
    int OverdueDays, long InvestigationMinor, string Discrepancies, bool RequiresInvestigation);
public sealed record RecoveryTotals(long ExpectedMinor, long ReportedMinor, long ConfirmedMinor, long OutstandingMinor,
    long OverdueMinor, long PartialMinor, long InvestigationMinor, long Aging1Minor, long Aging2Minor, long Aging3Minor,
    long Aging4Minor, long BankReceiptsMinor, long UnallocatedReceiptsMinor, long UnmatchedReportedMinor);
public sealed record CourierRecoveryTotal(string Courier,long ExpectedMinor,long ReportedMinor,long ConfirmedMinor,long OutstandingMinor,long OverdueMinor,long InvestigationMinor);
public sealed record RecoveryResult(IReadOnlyList<RecoveryRow> Rows, RecoveryTotals Totals)
{
    public IReadOnlyList<CourierRecoveryTotal> CourierTotals => Rows.GroupBy(r=>r.Courier).OrderBy(g=>g.Key).Select(g=>new CourierRecoveryTotal(
        g.Key,g.Sum(r=>r.ExpectedMinor),g.Sum(r=>r.ReportedMinor),g.Sum(r=>r.ConfirmedMinor),g.Sum(r=>r.OutstandingMinor),
        g.Where(r=>r.OverdueDays>0).Sum(r=>r.OutstandingMinor),g.Sum(r=>r.InvestigationMinor))).ToList();
}
public sealed record CourierTerms(long CourierId, bool DeductDelivery, bool DeductReturn, bool DeductCod, long ToleranceMinor);


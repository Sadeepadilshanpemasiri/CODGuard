namespace CODGuard.Core;

public sealed class StatementMapping
{
    public long Id { get; set; }
    public long CourierCompanyId { get; set; }
    public string Name { get; set; } = "";
    public string StatementType { get; set; } = "";
    public string ColumnsJson { get; set; } = "";
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}
public sealed class StatementBatch
{
    public long Id { get; set; }
    public long CourierCompanyId { get; set; }
    public string StatementType { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public long FileBytes { get; set; }
    public string HeadersJson { get; set; } = "";
    public string MappingJson { get; set; } = "";
    public DateTime ImportedUtc { get; set; } = DateTime.UtcNow;
}
public sealed class StatementRecord
{
    public long Id { get; set; }
    public long StatementBatchId { get; set; }
    public long CourierCompanyId { get; set; }
    public string StatementType { get; set; } = "";
    public int SourceRow { get; set; }
    public string SourceJson { get; set; } = "";
    public string Tracking { get; set; } = "";
    public string Waybill { get; set; } = "";
    public string ExternalReference { get; set; } = "";
    public DateTime? DeliveryDate { get; set; }
    public string DeliveryStatus { get; set; } = "";
    public long? CodMinor { get; set; }
    public long? DeliveryFeeMinor { get; set; }
    public long? ReturnFeeMinor { get; set; }
    public long? CodFeeMinor { get; set; }
    public long? OtherDeductionMinor { get; set; }
    public long? NetMinor { get; set; }
    public DateTime? SettlementDate { get; set; }
    public string TransactionReference { get; set; } = "";
    public string NormalizedTransactionReference { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string PaymentKey { get; set; } = "";
    public string MatchKind { get; set; } = "";
    public string MatchReason { get; set; } = "";
    public long? ProposedShipmentId { get; set; }
    public string CandidateIds { get; set; } = "";
    public string ValidationError { get; set; } = "";
    public bool RequiresReview { get; set; }
    public string State { get; set; } = "Pending";
    public long? MatchedShipmentId { get; set; }
}
public sealed class StatementDecision
{
    public long Id { get; set; }
    public long StatementRecordId { get; set; }
    public long? ShipmentId { get; set; }
    public string PreviousState { get; set; } = "";
    public string State { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}
public sealed class BankReceipt
{
    public long Id { get; set; }
    public long CourierCompanyId { get; set; }
    public string Reference { get; set; } = "";
    public string NormalizedReference { get; set; } = "";
    public DateTime ReceiptDate { get; set; }
    public long AmountMinor { get; set; }
    public string EvidenceNote { get; set; } = "";
    public DateTime ConfirmedUtc { get; set; } = DateTime.UtcNow;
}
public sealed class BankAllocation
{
    public long Id { get; set; }
    public long BankReceiptId { get; set; }
    public long ShipmentId { get; set; }
    public long AmountMinor { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}
public sealed class BankReceiptReversal
{
    public long Id { get; set; }
    public long BankReceiptId { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}
public sealed class BankAllocationReversal
{
    public long Id { get; set; }
    public long BankAllocationId { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}
public sealed class ExpectedAdjustment
{
    public long Id { get; set; }
    public long ShipmentId { get; set; }
    public long AmountMinor { get; set; }
    public long? ReversesId { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}


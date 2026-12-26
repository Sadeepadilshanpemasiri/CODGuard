using System;

namespace CODGuard.Core;

public sealed class ReturnLineInspection
{
    public long Id { get; set; }
    public long ShipmentId { get; set; }
    public long ProductId { get; set; }
    public int Sellable { get; set; }
    public int Damaged { get; set; }
    public int Lost { get; set; }
    public int Pending { get; set; }
    public int Unsellable { get; set; }
}

public sealed class FinanceRevision
{
    public long Id { get; set; }
    public string EntityType { get; set; } = "";
    public long EntityId { get; set; }
    public string BeforeJson { get; set; } = "";
    public string AfterJson { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public static class FinanceRules
{
    public static readonly string[] Categories = ["Facebook advertising","TikTok advertising","Other marketing","Packaging costs","Salaries","Supplier transportation","Courier charges paid separately","Rent","Utilities","Refund-related expenses","Customer refund","Repair/reconditioning","Miscellaneous"];
    public static bool Advertising(string category) => category is "Facebook advertising" or "TikTok advertising" or "Other marketing";
    public static long ReturnLoss(long forward, long returned, long packaging, long repair, long writeOff) =>
        checked(forward + returned + packaging + repair + writeOff);
}

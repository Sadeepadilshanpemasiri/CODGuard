namespace CODGuard.Core;

public sealed class CommercialSettings
{
    public int Id { get; set; } = 1;
    public byte[]? Logo { get; set; }
    public int ReceiptWidth { get; set; } = 80;
    public string DateFormat { get; set; } = "yyyy-MM-dd";
    public string CurrencyFormat { get; set; } = "N2";
    public long? DefaultCourierId { get; set; }
    public int BackupHours { get; set; }
    public int BackupKeep { get; set; } = 7;
    public bool IncludeReportLogo { get; set; } = true;
    public byte[]? LockSalt { get; set; }
    public byte[]? LockHash { get; set; }
}

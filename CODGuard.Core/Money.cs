namespace CODGuard.Core;

public static class Money
{
    public const string Currency = "LKR";
    public static long ToMinorUnits(decimal amount)
    {
        var scaled = amount * 100m;
        if (scaled != decimal.Truncate(scaled))
            throw new ArgumentException("LKR amounts must have at most two decimal places.", nameof(amount));
        return checked((long)scaled);
    }
    public static decimal FromMinorUnits(long amount) => amount / 100m;
}

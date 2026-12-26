using System.Text;

namespace CODGuard.Core;

public static class ReconciliationRules
{
    public const string Remittance = "Remittance";
    public const string Collection = "Delivery / collection";
    public const string Adjustment = "Adjustment";
    public static readonly string[] StatementTypes = [Remittance, Collection, Adjustment];

    // Preserve significant characters and leading zeros, normalize case and formatting whitespace/hyphens.
    public static string Tracking(string? value) => string.Concat((value ?? "").Normalize(NormalizationForm.FormKC)
        .Where(c => !char.IsWhiteSpace(c) && c != '-')).ToUpperInvariant();
    public static string Reference(string? value) => (value ?? "").Normalize(NormalizationForm.FormKC).Trim().ToUpperInvariant();
    public static DateTime LocalDate(DateTime utc) => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
        DateTime.SpecifyKind(utc, DateTimeKind.Utc), "Sri Lanka Standard Time").Date;

    public static ExpectedSettlement Expected(Shipment s, long correction)
    {
        var delivered = s.Status == "Delivered" || (s.DeliveredUtc.HasValue && s.Status is "Return In Transit" or "Returned");
        var returned = s.Status == "Returned";
        long cod = delivered ? s.CodAmountMinor : 0;
        long delivery = delivered || returned ? s.DeliveryChargeMinor : 0;
        long returnFee = returned ? s.ReturnChargeMinor : 0;
        long codFee = delivered && cod > 0 ? s.CodFeeMinor : 0;
        checked
        {
            long deducted = (s.DeductDeliveryFee ? delivery : 0) + (s.DeductReturnFee ? returnFee : 0) + (s.DeductCodFee ? codFee : 0);
            long separate = delivery + returnFee + codFee - deducted;
            // A fee liability is exposed separately; it cannot reduce another shipment's receivable automatically.
            var beforeCorrection = Math.Max(0, cod - deducted);
            var expected = Math.Max(0, beforeCorrection + correction);
            return new(cod, delivery, returnFee, codFee, deducted, separate, Math.Max(0, deducted - cod), correction, expected);
        }
    }
    public static string Status(Shipment shipment, long expected, long confirmed)
    {
        if (shipment.SettlementStatus == "Disputed") return "Disputed";
        if (confirmed > expected) return "Overpaid";
        if (expected > 0 && confirmed == expected) return "Settled";
        if (confirmed > 0) return "Partially Settled";
        return expected > 0 ? "Awaiting Settlement" : "Not Due";
    }

    public static string NormalizeDeliveryStatus(string text)
    {
        var trimmed = text.Trim();
        return BusinessRules.ShipmentStatuses.FirstOrDefault(s => string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase)) ?? trimmed;
    }
}
public sealed record ExpectedSettlement(long CodMinor, long DeliveryFeeMinor, long ReturnFeeMinor, long CodFeeMinor,
    long DeductedMinor, long SeparateMinor, long FeeLiabilityMinor, long CorrectionMinor, long NetMinor);


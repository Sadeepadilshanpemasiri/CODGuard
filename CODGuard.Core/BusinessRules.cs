namespace CODGuard.Core;

public static class BusinessRules
{
    public static readonly string[] Channels = ["Facebook", "TikTok", "Instagram", "WhatsApp", "Website", "Other"];
    public static readonly string[] PaymentMethods = ["COD", "Prepaid", "Bank Transfer", "Cash", "Credit"];
    public static readonly string[] ShipmentStatuses = ["Pending Dispatch", "Dispatched", "In Transit", "Delivered", "Delivery Failed", "Return In Transit", "Returned", "Cancelled"];
    public static readonly string[] SettlementStatuses = ["Not Due", "Awaiting Settlement", "Partially Settled", "Settled", "Overpaid", "Disputed"];
    public static readonly string[] OrderStatuses = ["Draft", "Reserved", "Processing", "Delivered", "Returned", "Cancelled"];
    public static readonly string[] ManualMovements = ["Opening Stock", "Stock Purchase", "Stock Adjustment"];
    public static DateTime BusinessDate => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Sri Lanka Standard Time").Date;

    public static string NormalizePhone(string input)
    {
        // A leading apostrophe is the spreadsheet export escape for an international phone number.
        input = input.Trim();
        if (input.StartsWith("'+", StringComparison.Ordinal)) input = input[1..];
        var digits = new string(input.Where(char.IsAsciiDigit).ToArray());
        if (input.Any(c => !char.IsAsciiDigit(c) && !char.IsWhiteSpace(c) && c is not ('+' or '-' or '(' or ')')))
            throw new ArgumentException("Phone contains invalid characters.");
        if (digits.StartsWith("0094")) digits = digits[4..];
        else if (digits.StartsWith("94") && digits.Length == 11) digits = digits[2..];
        else if (digits.StartsWith('0') && digits.Length == 10) digits = digits[1..];
        if (digits.Length != 9 || digits[0] == '0') throw new ArgumentException("Enter a valid Sri Lankan phone number.");
        return "+94" + digits;
    }

    public static bool CanTransition(string current, string next) => (current, next) switch
    {
        ("Pending Dispatch", "Dispatched" or "Cancelled") => true,
        ("Dispatched", "In Transit" or "Delivered" or "Delivery Failed" or "Return In Transit") => true,
        ("In Transit", "Delivered" or "Delivery Failed" or "Return In Transit") => true,
        ("Delivery Failed", "In Transit" or "Delivered" or "Return In Transit") => true,
        ("Delivered", "Return In Transit") => true,
        ("Return In Transit", "Returned") => true,
        _ => false
    };

    public static long NonnegativeMoney(decimal value)
    {
        if (value < 0) throw new ArgumentException("Amounts cannot be negative.");
        return Money.ToMinorUnits(value);
    }

    public static OrderTotals Calculate(IEnumerable<OrderPriceLine> lines, decimal discount, decimal delivery, decimal advance, string method)
    {
        if (!PaymentMethods.Contains(method)) throw new ArgumentException("Choose a payment method.");
        long subtotal = 0, cost = 0;
        var count = 0;
        checked
        {
            foreach (var line in lines)
            {
                if (line.Quantity <= 0) throw new ArgumentException("Quantity must be positive.");
                subtotal += NonnegativeMoney(line.Price) * line.Quantity;
                cost += NonnegativeMoney(line.Cost) * line.Quantity;
                count++;
            }
            if (count == 0) throw new ArgumentException("Add at least one product.");
            var discountMinor = NonnegativeMoney(discount);
            var deliveryMinor = NonnegativeMoney(delivery);
            var advanceMinor = NonnegativeMoney(advance);
            if (discountMinor > subtotal) throw new ArgumentException("Discount exceeds the product subtotal.");
            var total = subtotal - discountMinor + deliveryMinor;
            if (advanceMinor > total) throw new ArgumentException("Advance exceeds the order total.");
            var remaining = total - advanceMinor;
            if (method is not ("COD" or "Credit") && remaining != 0)
                throw new ArgumentException("Advance must cover the total for this payment method.");
            return new(subtotal, cost, discountMinor, deliveryMinor, total, advanceMinor,
                method == "COD" ? remaining : 0, method == "Credit" ? remaining : 0);
        }
    }
}
public sealed record OrderPriceLine(int Quantity, decimal Price, decimal Cost);
public sealed record OrderTotals(long SubtotalMinor, long CostMinor, long DiscountMinor, long DeliveryMinor,
    long TotalMinor, long AdvanceMinor, long CodMinor, long CustomerBalanceMinor);


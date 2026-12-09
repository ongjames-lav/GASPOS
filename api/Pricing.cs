namespace IlawAtbp.Api;

/// <summary>
/// A priced line. Price and tax rate are always taken from the catalogue, never from the client.
/// <paramref name="Discount"/> is the line's share of promotion savings, in money.
/// </summary>
public record PricedLine(int Quantity, decimal UnitPrice, decimal TaxRate, decimal Discount = 0m);

/// <summary>
/// A complete money breakdown for one order, derived server-side. <see cref="Tax"/> is inside
/// <see cref="Total"/> when <see cref="TaxIncluded"/>, and added on top of <see cref="Net"/> otherwise.
/// <see cref="Discount"/> is promotions plus trade tier; <see cref="PromoDiscount"/> is the promotions' part.
/// </summary>
public record OrderTotals(
    decimal Subtotal,
    decimal Discount,
    decimal Net,
    decimal Tax,
    decimal Total,
    bool TaxIncluded,
    decimal PromoDiscount = 0m,
    decimal VatAdjustment = 0m);

/// <summary>
/// Retail pricing for any tax regime. Prices are entered either tax-inclusive (tax is a share
/// extracted from the total, as with Philippine VAT) or tax-exclusive (tax is added on top).
/// </summary>
public static class Pricing
{
    /// <summary>Trade tiers in the catalogue are 10% or 15%; nothing may exceed a full waiver.</summary>
    public const decimal MaxTradeDiscountPercent = 100m;

    /// <summary>
    /// A role with the "any discount" permission may set any; everyone else only none or the customer group's default.
    /// </summary>
    public static bool DiscountAllowed(decimal percent, decimal groupDefault, bool anyDiscount) =>
        anyDiscount
            ? percent is >= 0m and <= MaxTradeDiscountPercent
            : percent == 0m || percent == groupDefault;

    /// <summary>
    /// Computes every money figure on an order. Reverse-verified against three
    /// independent mockup totals in PricingTests.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Raised on a negative quantity or discount.</exception>
    public static OrderTotals Calculate(IEnumerable<PricedLine> lines, decimal tradeDiscountPercent, bool pricesIncludeTax)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (tradeDiscountPercent is < 0m or > MaxTradeDiscountPercent)
            throw new ArgumentOutOfRangeException(nameof(tradeDiscountPercent),
                $"Trade discount must be between 0 and {MaxTradeDiscountPercent}.");

        decimal subtotal = 0m, promo = 0m;
        var byRate = new Dictionary<decimal, decimal>();
        foreach (var line in lines)
        {
            // A zero-quantity line is a caller bug, not an empty cart: an empty cart is an
            // empty sequence. Reject it here so no downstream screen can show a ₱0 row.
            if (line.Quantity < 1)
                throw new ArgumentOutOfRangeException(nameof(lines), "Line quantity must be at least 1.");
            if (line.UnitPrice < 0m)
                throw new ArgumentOutOfRangeException(nameof(lines), "Unit price cannot be negative.");

            if (line.TaxRate < 0m)
                throw new ArgumentOutOfRangeException(nameof(lines), "Tax rate cannot be negative.");
            if (line.Discount < 0m || line.Discount > line.Quantity * line.UnitPrice)
                throw new ArgumentOutOfRangeException(nameof(lines), "A line discount must be between zero and the line's value.");

            subtotal += line.Quantity * line.UnitPrice;
            promo += line.Discount;
            byRate[line.TaxRate] = byRate.GetValueOrDefault(line.TaxRate) + line.Quantity * line.UnitPrice - line.Discount;
        }

        subtotal = Round(subtotal);
        promo = Round(promo);
        // The trade tier stacks on top: it is a percentage of what is left after promotions.
        var afterPromo = subtotal - promo;
        var discount = promo + Round(afterPromo * tradeDiscountPercent / 100m);
        var net = Round(subtotal - discount);

        // Each rate taxes its share of the discounted net; with one rate the share is the whole net.
        var tax = 0m;
        foreach (var (rate, rateAmount) in byRate)
        {
            var share = afterPromo == 0m ? 0m : net * rateAmount / afterPromo;
            tax += pricesIncludeTax ? Round(share - share / (1m + rate)) : Round(share * rate);
        }

        return new OrderTotals(subtotal, discount, net, tax, pricesIncludeTax ? net : net + tax, pricesIncludeTax, promo);
    }

    /// <summary>
    /// A statutory discount (SC, PWD ...) at <paramref name="percent"/>. VAT-exempt: the tax comes off first and the
    /// discount is taken on what is left (₱180 at 12% → exempt ₱160.71, discount ₱32.14, due ₱128.57). Otherwise it
    /// is an ordinary percentage off with tax as usual. Promotions and the trade tier never stack on it.
    /// </summary>
    public static OrderTotals CalculateSpecial(IEnumerable<PricedLine> lines, decimal percent, bool vatExempt, bool pricesIncludeTax)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var plain = lines.Select(l => l with { Discount = 0m }).ToList();
        if (!vatExempt) return Calculate(plain, percent, pricesIncludeTax) with { PromoDiscount = 0m };
        if (percent is < 0m or > MaxTradeDiscountPercent)
            throw new ArgumentOutOfRangeException(nameof(percent), $"A discount must be between 0 and {MaxTradeDiscountPercent}.");

        var subtotal = Round(Calculate(plain, 0m, pricesIncludeTax).Subtotal);
        var exempt = pricesIncludeTax
            ? plain.GroupBy(l => l.TaxRate).Sum(g => Round(g.Sum(l => l.Quantity * l.UnitPrice) / (1m + g.Key)))
            : subtotal;
        var discount = Round(exempt * percent / 100m);
        var net = exempt - discount;
        return new OrderTotals(subtotal, discount, net, 0m, net, pricesIncludeTax, 0m, subtotal - exempt);
    }

    /// <summary>The merchandise value without tax.</summary>
    public static decimal NetMerchandise(OrderTotals totals) => totals.Total - totals.Tax;

    /// <summary>Retail money rounding: half away from zero, two decimals.</summary>
    static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

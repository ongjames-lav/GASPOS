namespace IlawAtbp.Api;

/// <summary>
/// One paid sale as the reports see it. <see cref="ExemptSubtotal"/> is the value of its rate-0 lines less their promotion
/// savings, before the trade tier; <see cref="PromoDiscount"/> is the promotions' part of <see cref="Discount"/>.
/// With a statutory discount given (<see cref="SpecialDiscount"/> &gt; 0), <see cref="Discount"/> is that discount.
/// </summary>
public sealed record SaleRow(string Receipt, string Order, DateTime PaidAt, string SoldBy, string Customer,
    decimal Subtotal, decimal Discount, decimal Tax, decimal Total, decimal ExemptSubtotal, decimal PromoDiscount = 0m,
    string? SpecialCode = null, decimal SpecialDiscount = 0m, bool SpecialVatExempt = false, decimal VatAdjustment = 0m,
    decimal ZeroSubtotal = 0m);

/// <summary>
/// The money in a set of sales, split the way the BIR asks for it. Returns and voids are listed
/// beside the sales, not taken out of the VAT split (that is the sales as invoiced). <see cref="Discount"/> is the
/// ordinary discounts; statutory ones are per code in <see cref="Special"/>, with the VAT they removed in
/// <see cref="VatAdjustment"/>. A VAT-exempt statutory sale counts in <see cref="Exempt"/> after its discount (what was charged), so VATable sales + VAT + exempt + zero-rated add up to the sales.
/// <see cref="Exempt"/> is VAT-exempt sales only; <see cref="ZeroRated"/> is kept apart from it.
/// </summary>
public sealed record SalesFigures(int Receipts, decimal Gross, decimal Discount, decimal Sales,
    decimal Returns, decimal NetSales, decimal Vatable, decimal Tax, decimal Exempt, int VoidCount, decimal Voids,
    IReadOnlyDictionary<string, decimal> Special, decimal VatAdjustment, decimal ZeroRated = 0m,
    IReadOnlyDictionary<string, decimal>? SpecialVat = null, int CancelCount = 0, decimal Cancels = 0m);

public static class SalesMath
{
    /// <summary>The rate-0 lines' share of what the order charged after its discount, as <see cref="Pricing"/> shares it.</summary>
    /// <remarks>Promotions sit on their own lines, so the trade tier is shared over what is left after them.</remarks>
    public static decimal ExemptShare(decimal subtotal, decimal discount, decimal exemptSubtotal, decimal promoDiscount = 0m) =>
        subtotal - promoDiscount == 0m ? 0m
            : Math.Round((subtotal - discount) * exemptSubtotal / (subtotal - promoDiscount), 2, MidpointRounding.AwayFromZero);

    public static SalesFigures Summarise(IReadOnlyCollection<SaleRow> sales, decimal returns, IReadOnlyCollection<decimal> voids, bool pricesIncludeTax,
        IReadOnlyCollection<decimal>? cancels = null)
    {
        decimal vatable = 0m, exempt = 0m, zero = 0m;
        foreach (var s in sales)
        {
            if (s.SpecialDiscount > 0m && s.SpecialVatExempt) { exempt += s.Total; continue; }
            var share = ExemptShare(s.Subtotal, s.Discount, s.ExemptSubtotal, s.PromoDiscount);
            var zeroShare = ExemptShare(s.Subtotal, s.Discount, s.ZeroSubtotal, s.PromoDiscount);
            exempt += share;
            zero += zeroShare;
            vatable += s.Subtotal - s.Discount - share - zeroShare - (pricesIncludeTax ? s.Tax : 0m);
        }
        var special = sales.Where(s => s.SpecialDiscount > 0m).GroupBy(s => s.SpecialCode!)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.SpecialDiscount));
        var total = sales.Sum(s => s.Total);
        return new SalesFigures(sales.Count, sales.Sum(s => s.Subtotal), sales.Where(s => s.SpecialDiscount == 0m).Sum(s => s.Discount),
            total, returns, total - returns, vatable, sales.Sum(s => s.Tax), exempt, voids.Count, voids.Sum(),
            special, sales.Sum(s => s.VatAdjustment), zero,
            sales.Where(s => s.SpecialDiscount > 0m).GroupBy(s => s.SpecialCode!).ToDictionary(g => g.Key, g => g.Sum(s => s.VatAdjustment)),
            cancels?.Count ?? 0, cancels?.Sum() ?? 0m);
    }

    /// <summary>
    /// Shares <paramref name="total"/> over lines in proportion to <paramref name="weights"/>, to the centavo, so the shares
    /// add up exactly: the rounding remainder goes to the heaviest line.
    /// </summary>
    public static decimal[] Allocate(decimal total, IReadOnlyList<decimal> weights)
    {
        var sum = weights.Sum();
        var shares = weights.Select(w => sum == 0m ? 0m : Math.Round(total * w / sum, 2, MidpointRounding.AwayFromZero)).ToArray();
        if (shares.Length > 0)
        {
            var heaviest = 0;
            for (var i = 1; i < weights.Count; i++) if (weights[i] > weights[heaviest]) heaviest = i;
            shares[heaviest] += total - shares.Sum();
        }
        return shares;
    }
}

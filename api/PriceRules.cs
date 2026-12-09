namespace IlawAtbp.Api;

/// <summary>
/// Which special price a customer gets. The most specific rule wins: the customer's own rule for the product, then
/// theirs for its category, then their group's for the product, then the group's for the category. A rule never
/// raises the price above the catalogue's. Pure: the caller loads the customer's and their group's rules.
/// </summary>
public static class PriceRules
{
    /// <returns>The special unit price, or null when no rule applies or it would not lower the price.</returns>
    public static decimal? Best(decimal price, int productId, int? categoryId, int? customerId, int? groupId, IEnumerable<PriceRule> rules)
    {
        var best = rules
            .Select(r => (Rule: r, Rank: Rank(r, productId, categoryId, customerId, groupId)))
            .Where(x => x.Rank > 0)
            .OrderByDescending(x => x.Rank)
            .Select(x => (decimal?)Price(x.Rule, price))
            .FirstOrDefault();
        return best < price ? best : null;
    }

    static int Rank(PriceRule r, int productId, int? categoryId, int? customerId, int? groupId)
    {
        var who = r.CustomerId is { } c ? (c == customerId ? 2 : 0) : r.CustomerGroupId is { } g && g == groupId ? 1 : 0;
        var what = r.ProductId is { } p ? (p == productId ? 2 : 0) : r.CategoryId is { } k && k == categoryId ? 1 : 0;
        // Who outranks what: any customer rule beats any group rule.
        return who == 0 || what == 0 ? 0 : (who - 1) * 2 + what;
    }

    static decimal Price(PriceRule r, decimal price) => Math.Max(0m, r.Kind == PriceRuleKind.FixedPrice
        ? r.Value
        : Math.Round(price * (100m - r.Value) / 100m, 2, MidpointRounding.AwayFromZero));
}

using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>
/// HQ's price for a product at a branch. Only read while the business switch is on, so with it off every branch sells at the
/// product's own price exactly as before. Nothing set for a product at a branch = the product's own price.
/// </summary>
public static class BranchPricing
{
    /// <summary>Branch price by product id for these products; empty when the switch is off or nothing is set.</summary>
    public static async Task<Dictionary<int, decimal>> ForAsync(AppDb db, int branchId, IReadOnlyCollection<int> productIds, CancellationToken ct)
    {
        if (productIds.Count == 0 || !(await BusinessSettings.Load(db, ct)).BranchPricing) return [];
        return await db.BranchPrices.AsNoTracking()
            .Where(p => p.BranchId == branchId && productIds.Contains(p.ProductId))
            .ToDictionaryAsync(p => p.ProductId, p => p.Price, ct);
    }

    /// <summary>Sets <c>Price</c> on products that were loaded for display only (never on tracked entities).</summary>
    public static async Task ApplyAsync(AppDb db, int branchId, IReadOnlyCollection<Product> products, CancellationToken ct)
    {
        var prices = await ForAsync(db, branchId, [.. products.Select(p => p.Id)], ct);
        foreach (var product in products)
            if (prices.TryGetValue(product.Id, out var price)) product.Price = price;
    }
}

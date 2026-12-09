using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>A cart line as the promotion engine sees it. <c>Index</c> is the line's position in the caller's list.</summary>
public record PromoLine(int Index, int ProductId, string Category, decimal UnitPrice, int Quantity);

/// <summary>A promotion that gave a saving, and how many units (or times) it used.</summary>
public record AppliedPromotion(int PromotionId, string Name, decimal Saving, int Units);

/// <summary><c>LineDiscounts[i]</c> is line i's share of all savings; they sum exactly to the savings.</summary>
public record PromoResult(decimal[] LineDiscounts, IReadOnlyList<AppliedPromotion> Applied);

/// <summary>
/// Applies promotions to a cart. Each unit gets at most one promotion; the promotion with the biggest saving goes
/// first, then the next biggest on the units left, and so on. Then the best spend goal the order has reached takes its
/// percent off what is left. Pure: the caller decides which promotions are running.
/// </summary>
public static class Promotions
{
    /// <summary>One unit of a line. A class, not a record: two units of the same line must stay distinct.</summary>
    sealed class Unit(int line, int productId, string category, decimal price)
    {
        public int Line => line;
        public int ProductId => productId;
        public string Category => category;
        public decimal Price => price;
    }

    /// <summary>One promotion's proposal: the units it would use, the saving on each, and units counted against its limit.</summary>
    sealed record Candidate(Promotion Promotion, List<(Unit Unit, decimal Saving)> Units, int Counted, bool Spread)
    {
        public decimal Saving => Round(Units.Sum(u => u.Saving));
    }

    /// <param name="remaining">Units (or times) still allowed per promotion id; a promotion not in it has no limit.</param>
    public static PromoResult Apply(IReadOnlyList<PromoLine> lines, IReadOnlyList<Promotion> running, IReadOnlyDictionary<int, int> remaining)
    {
        var free = lines
            .SelectMany(l => Enumerable.Range(0, l.Quantity).Select(_ => new Unit(l.Index, l.ProductId, l.Category, l.UnitPrice)))
            .OrderByDescending(u => u.Price)
            .ToList();

        var discounts = new decimal[lines.Count == 0 ? 0 : lines.Max(l => l.Index) + 1];
        var applied = new List<AppliedPromotion>();
        var left = running.ToList();

        while (true)
        {
            var best = left
                .Select(p => Propose(p, free, remaining.TryGetValue(p.Id, out var r) ? r : int.MaxValue))
                .Where(c => c is not null && c.Saving > 0m)
                .OrderByDescending(c => c!.Saving).ThenBy(c => c!.Promotion.Id)
                .FirstOrDefault();
            if (best is null) break;

            left.Remove(best.Promotion);
            foreach (var (unit, _) in best.Units) free.Remove(unit);
            Allocate(best, discounts);
            applied.Add(new AppliedPromotion(best.Promotion.Id, best.Promotion.Name, best.Saving, best.Counted));
        }

        // What each line still costs after the line promotions; a spend goal is a share of that.
        var owed = lines.ToDictionary(l => l.Index, l => l.UnitPrice * l.Quantity - discounts[l.Index]);
        var total = owed.Values.Sum();
        var goal = running
            .Where(p => p.Kind == PromotionKind.SpendGoal && p.MinimumSpend > 0m && total >= p.MinimumSpend
                && (!remaining.TryGetValue(p.Id, out var r) || r > 0))
            .OrderByDescending(p => p.Percent).ThenBy(p => p.Id)
            .FirstOrDefault();
        var saving = goal is null ? 0m : Round(total * goal.Percent / 100m);
        if (goal is not null && saving > 0m)
        {
            var rounded = owed.ToDictionary(kv => kv.Key, kv => Round(saving * kv.Value / total));
            var largest = owed.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
            rounded[largest] += saving - rounded.Values.Sum();
            foreach (var (line, amount) in rounded) discounts[line] += amount;
            applied.Add(new AppliedPromotion(goal.Id, goal.Name, saving, 1));
        }

        return new PromoResult(discounts, applied);
    }

    static Candidate? Propose(Promotion p, List<Unit> free, int limit)
    {
        if (limit <= 0) return null;
        switch (p.Kind)
        {
            case PromotionKind.PriceOverride:
            {
                var units = new List<(Unit, decimal)>();
                foreach (var u in free)
                {
                    if (units.Count == limit) break;
                    var price = p.Items.FirstOrDefault(i => i.ProductId == u.ProductId && i.Price is { } x && x < u.Price)?.Price;
                    if (price is { } promo) units.Add((u, u.Price - promo));
                }
                return new Candidate(p, units, units.Count, Spread: false);
            }
            case PromotionKind.PercentOff:
            {
                var units = free.Where(u => Matches(p, PromotionItemRole.Target, u)).Take(limit)
                    .Select(u => (u, u.Price * p.Percent / 100m)).ToList();
                return new Candidate(p, units, units.Count, Spread: false);
            }
            case PromotionKind.BuyXGetY:
            {
                if (p.BuyQty < 1 || p.GetQty < 1) return null;
                // No "get" items means the deal is on the same products: buy 2, get the 3rd.
                var getRole = p.Items.Any(i => i.Role == PromotionItemRole.Get) ? PromotionItemRole.Get : PromotionItemRole.Buy;
                var pool = free.ToList();
                var units = new List<(Unit, decimal)>();
                var times = 0;
                while (times < limit)
                {
                    // free is most expensive first, so each group is the dearest units left and the "get" is its cheapest.
                    var buy = pool.Where(u => Matches(p, PromotionItemRole.Buy, u)).Take(p.BuyQty).ToList();
                    var get = pool.Where(u => !buy.Contains(u) && Matches(p, getRole, u)).Take(p.GetQty).ToList();
                    if (buy.Count < p.BuyQty || get.Count < p.GetQty) break;
                    foreach (var u in buy) { units.Add((u, 0m)); pool.Remove(u); }
                    foreach (var u in get) { units.Add((u, u.Price * p.Percent / 100m)); pool.Remove(u); }
                    times++;
                }
                return new Candidate(p, units, times, Spread: true);
            }
            case PromotionKind.Bundle:
            {
                var parts = p.Items.Where(i => i.Role == PromotionItemRole.BundlePart).ToList();
                if (parts.Count == 0) return null;
                var pool = free.ToList();
                var units = new List<(Unit, decimal)>();
                var times = 0;
                while (times < limit)
                {
                    var set = new List<Unit>();
                    foreach (var part in parts)
                    {
                        var take = pool.Where(u => !set.Contains(u) && MatchesItem(part, u)).Take(part.Quantity).ToList();
                        if (take.Count < part.Quantity) { set = null; break; }
                        set.AddRange(take);
                    }
                    if (set is null) break;
                    var saving = set.Sum(u => u.Price) - p.BundlePrice;
                    if (saving <= 0m) break;
                    // The saving is spread by price below; carry it on the set's first unit until then.
                    units.Add((set[0], saving));
                    units.AddRange(set.Skip(1).Select(u => (u, 0m)));
                    foreach (var u in set) pool.Remove(u);
                    times++;
                }
                return new Candidate(p, units, times, Spread: true);
            }
            default:
                return null;
        }
    }

    static bool Matches(Promotion p, PromotionItemRole role, Unit u) =>
        p.Items.Any(i => i.Role == role && MatchesItem(i, u));

    static bool MatchesItem(PromotionItem i, Unit u) =>
        i.ProductId == u.ProductId
        || (i.ProductId is null && !string.IsNullOrEmpty(i.Category) && string.Equals(i.Category, u.Category, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Puts one promotion's saving on its lines, rounded to centavos, the remainder on the line with the most.
    /// Deals over several units (buy X get Y, bundles) spread by price, so returning one part refunds its share.
    /// </summary>
    static void Allocate(Candidate c, decimal[] discounts)
    {
        var total = c.Saving;
        var raw = new Dictionary<int, decimal>();
        if (c.Spread)
        {
            var value = c.Units.Sum(u => u.Unit.Price);
            foreach (var (u, _) in c.Units)
                raw[u.Line] = raw.GetValueOrDefault(u.Line) + (value == 0m ? 0m : total * u.Price / value);
        }
        else
        {
            foreach (var (u, s) in c.Units)
                raw[u.Line] = raw.GetValueOrDefault(u.Line) + s;
        }

        var rounded = raw.ToDictionary(kv => kv.Key, kv => Round(kv.Value));
        var largest = raw.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
        rounded[largest] += total - rounded.Values.Sum();
        foreach (var (line, amount) in rounded) discounts[line] += amount;
    }

    /// <summary>Whether the promotion runs at this branch at this business-local moment (dates, weekdays, hours).</summary>
    public static bool IsRunning(Promotion p, DateTime local, int branchId)
    {
        if (!p.IsActive || (p.BranchId is { } b && b != branchId)) return false;
        var today = DateOnly.FromDateTime(local);
        if (today < p.StartsOn || today > p.EndsOn) return false;
        if (p.Days != 0 && (p.Days & DayBit(local.DayOfWeek)) == 0) return false;
        if (p.FromTime is not { } from || p.ToTime is not { } to) return true;
        var now = TimeOnly.FromDateTime(local);
        // 22:00-02:00 runs past midnight.
        return from <= to ? now >= from && now < to : now >= from || now < to;
    }

    /// <summary>Monday = 1, Tuesday = 2 … Sunday = 64.</summary>
    public static int DayBit(DayOfWeek day) => 1 << (((int)day + 6) % 7);

    static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    // ------------------------------------------------------------ database

    /// <summary>
    /// Re-prices an order: applies the promotions running now (with its coupon, if any) to its lines, then the trade tier
    /// and tax. Returns why the coupon cannot be used, or null; an unusable coupon is left out of the pricing.
    /// The order's <c>Promotions</c> must be loaded (or the order new).
    /// </summary>
    public static async Task<string?> PriceOrderAsync(AppDb db, Order order, Customer? customer, CancellationToken ct)
    {
        var settings = await BusinessSettings.Load(db, ct);
        var local = BusinessClock.For(settings).Local(DateTime.UtcNow);
        var today = DateOnly.FromDateTime(local);
        var code = order.CouponCode;

        var candidates = await db.Promotions.AsNoTracking().Include(p => p.Items)
            .Where(p => p.IsActive && p.StartsOn <= today && p.EndsOn >= today
                && (p.BranchId == null || p.BranchId == order.BranchId)
                && (p.Code == null || p.Code == code))
            .ToListAsync(ct);
        var running = candidates.Where(p => IsRunning(p, local, order.BranchId)).ToList();

        var limited = running.Where(p => p.Limit is not null).Select(p => p.Id).ToList();
        var used = limited.Count == 0 ? [] : await db.OrderPromotions.AsNoTracking()
            .Where(op => limited.Contains(op.PromotionId) && op.OrderId != order.Id)
            .Join(db.Orders, op => op.OrderId, o => o.Id, (op, o) => new { op.PromotionId, op.Units, o.Status, o.ReservationExpiresAt })
            // The same rule as stock: a settled sale, or an open order still holding its reservation.
            .Where(x => x.Status == OrderStatus.Completed
                || (x.Status != OrderStatus.Cancelled && (x.ReservationExpiresAt == null || x.ReservationExpiresAt > DateTime.UtcNow)))
            .GroupBy(x => x.PromotionId)
            .Select(g => new { Id = g.Key, Units = g.Sum(x => x.Units) })
            .ToDictionaryAsync(x => x.Id, x => x.Units, ct);

        string? problem = null;
        var remaining = new Dictionary<int, int>();
        foreach (var p in running.Where(p => p.Limit is not null).ToList())
        {
            var left = p.Limit!.Value - used.GetValueOrDefault(p.Id);
            // A coupon's limit counts orders, not units: while one use is left it applies in full.
            if (p.Code is null) remaining[p.Id] = left;
            else if (left <= 0) { running.Remove(p); problem = $"Coupon {code} has been used up."; }
        }
        if (code is not null && problem is null && !running.Any(p => p.Code == code))
            problem = candidates.Any(p => p.Code == code)
                ? $"Coupon {code} is not valid at this time."
                : $"Coupon {code} is not valid.";

        var ids = order.Lines.Select(l => l.ProductId).Distinct().ToList();
        var categories = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Category, ct);
        var lines = order.Lines.ToList();
        var promoLines = lines.Select((l, i) => new PromoLine(i, l.ProductId, categories.GetValueOrDefault(l.ProductId, ""), l.UnitPrice, l.Quantity)).ToList();
        var result = Apply(promoLines, running, remaining);

        // A customer's special price and a promotion never stack: a line goes to whichever saves more. Those lines leave
        // the promotions, which run again on the rest so their savings and limits count only the lines they priced.
        // shortcut: a spend goal no longer counts the special-price lines; count them too if a goal is missed that way.
        var special = await SpecialSavingsAsync(db, customer, lines, categories, ct);
        var member = special.Where(s => s.Value > result.LineDiscounts.ElementAtOrDefault(s.Key)).Select(s => s.Key).ToHashSet();
        if (member.Count > 0) result = Apply(promoLines.Where(l => !member.Contains(l.Index)).ToList(), running, remaining);

        for (var i = 0; i < lines.Count; i++)
            lines[i].PromoDiscount = member.Contains(i) ? special[i] : result.LineDiscounts.ElementAtOrDefault(i);
        db.OrderPromotions.RemoveRange(order.Promotions);
        order.Promotions.Clear();
        var coupons = running.Where(p => p.Code is not null).Select(p => p.Id).ToHashSet();
        foreach (var a in result.Applied)
            order.Promotions.Add(new OrderPromotion
            {
                PromotionId = a.PromotionId, Name = a.Name, Saving = a.Saving,
                Units = coupons.Contains(a.PromotionId) ? 1 : a.Units,
            });
        if (member.Count > 0)
            order.Promotions.Add(new OrderPromotion
            {
                PromotionId = CustomerPriceId, Name = "Customer price",
                Saving = member.Sum(i => special[i]), Units = member.Sum(i => lines[i].Quantity),
            });

        Endpoints.OrderEndpoints.Recalculate(order, customer, settings.PricesIncludeTax);
        return problem;
    }

    /// <summary>The <see cref="OrderPromotion.PromotionId"/> of the receipt line for customer special prices; no promotion has it.</summary>
    public const int CustomerPriceId = 0;

    /// <summary>Line index → what the customer's special price saves on that line (only lines it lowers).</summary>
    static async Task<Dictionary<int, decimal>> SpecialSavingsAsync(
        AppDb db, Customer? customer, List<OrderLine> lines, Dictionary<int, string> categories, CancellationToken ct)
    {
        if (customer is null || lines.Count == 0) return [];
        var rules = await db.PriceRules.AsNoTracking()
            .Where(r => r.CustomerId == customer.Id || (customer.GroupId != null && r.CustomerGroupId == customer.GroupId))
            .ToListAsync(ct);
        if (rules.Count == 0) return [];

        var names = categories.Values.Distinct().ToList();
        var categoryIds = await db.Categories.AsNoTracking().Where(c => names.Contains(c.Name)).ToDictionaryAsync(c => c.Name, c => c.Id, ct);
        var savings = new Dictionary<int, decimal>();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            int? categoryId = categoryIds.TryGetValue(categories.GetValueOrDefault(line.ProductId, ""), out var id) ? id : null;
            if (PriceRules.Best(line.UnitPrice, line.ProductId, categoryId, customer.Id, customer.GroupId, rules) is { } price)
                savings[i] = Round((line.UnitPrice - price) * line.Quantity);
        }
        return savings;
    }

    /// <summary>
    /// What the shelf shows for each product: the lowest automatic promo price running now, and the name of the
    /// promotion behind it (or of a buy-X-get-Y or bundle it is part of). Coupons are never advertised.
    /// shortcut: a used-up limit still shows its tag until the promotion ends; count usage here if that confuses customers.
    /// </summary>
    public static async Task<Dictionary<int, (decimal? Price, string Name)>> ShelfTagsAsync(
        AppDb db, int branchId, IReadOnlyCollection<Product> products, CancellationToken ct)
    {
        var settings = await BusinessSettings.Load(db, ct);
        var local = BusinessClock.For(settings).Local(DateTime.UtcNow);
        var today = DateOnly.FromDateTime(local);
        var running = (await db.Promotions.AsNoTracking().Include(p => p.Items)
                .Where(p => p.IsActive && p.Code == null && p.StartsOn <= today && p.EndsOn >= today)
                .ToListAsync(ct))
            .Where(p => IsRunning(p, local, branchId)).ToList();

        var tags = new Dictionary<int, (decimal? Price, string Name)>();
        if (running.Count == 0) return tags;
        foreach (var product in products)
        {
            var unit = new Unit(0, product.Id, product.Category, product.Price);
            decimal? best = null;
            string? name = null;
            foreach (var p in running)
            {
                decimal? price = p.Kind switch
                {
                    PromotionKind.PriceOverride => p.Items.FirstOrDefault(i => i.ProductId == product.Id && i.Price < product.Price)?.Price,
                    PromotionKind.PercentOff when Matches(p, PromotionItemRole.Target, unit) => Round(product.Price * (100m - p.Percent) / 100m),
                    _ => null,
                };
                if (price is { } x && (best is null || x < best)) { best = x; name = p.Name; }
                else if (best is null && name is null && p.Items.Any(i => MatchesItem(i, unit))) name = p.Name;
            }
            if (name is not null) tags[product.Id] = (best, name);
        }
        return tags;
    }
}

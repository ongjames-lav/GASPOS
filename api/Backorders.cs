using IlawAtbp.Api.Data;
using IlawAtbp.Api.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>
/// Orders for items the branch does not have (the optional "advance orders" module): which lines are short, the deposit
/// slip numbers, and giving stock that arrives to the orders still waiting for it, oldest first.
/// </summary>
public static class Backorders
{
    /// <summary>
    /// Marks which lines go on back-order, given how many units each short product (or variant) still has free. The
    /// earlier lines of a product are served first. Lines of products that are not short are cleared.
    /// </summary>
    public static void Mark(IReadOnlyList<OrderLine> lines, IReadOnlyList<(int ProductId, string Options, int Available)> shortfalls)
    {
        foreach (var line in lines) line.BackorderQty = 0;
        foreach (var (productId, options, available) in shortfalls)
        {
            var free = available;
            // A product counted as a whole has an empty key and owns all its lines; a per-variant one owns the lines of that variant.
            foreach (var line in lines.Where(l => l.ProductId == productId && (options == "" || l.Options == options)))
            {
                var covered = Math.Min(line.Quantity, free);
                line.BackorderQty = line.Quantity - covered;
                free -= covered;
            }
        }
    }

    /// <summary>
    /// The one stock check every order write goes through. With advance orders off a short order is refused, as it always
    /// was. With them on it is accepted and its short lines are marked as waiting for stock.
    /// </summary>
    internal static async Task<IResult?> GateAsync(AppDb db, int branchId, int? excludeOrderId, IReadOnlyList<OrderLine> lines, CancellationToken ct)
    {
        var shortfalls = await OrderEndpoints.InsufficientStockAsync(db, branchId, excludeOrderId, lines, ct);
        if (!(await BusinessSettings.Load(db, ct)).AdvanceOrdersEnabled)
            return OrderEndpoints.ShortfallError(shortfalls);

        Mark(lines, shortfalls.Select(s => (s.ProductId, s.Options, s.Available)).ToList());
        return null;
    }

    /// <summary>The branch's next deposit slip number. The counter row is made first so taking a number never saves the order half-way.</summary>
    internal static async Task<int> NextDepositNoAsync(AppDb db, int branchId, CancellationToken ct)
    {
        var key = $"deposit:{branchId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"IF NOT EXISTS (SELECT 1 FROM Counters WHERE [Key] = {key}) INSERT INTO Counters ([Key], [Value]) VALUES ({key}, 0)", ct);
        return await db.NextValueAsync(key, ct);
    }

    /// <summary>
    /// Gives free stock to the lines still waiting for it, oldest paid order first. Only orders with money taken on them are
    /// served (a customer who has paid nothing is not promised stock). For an order already paid in full the unit leaves
    /// the shelf at once; for one still owing, it is held until the balance is paid. Returns the units given.
    /// </summary>
    public static async Task<int> FillAsync(AppDb db, QueueSignals signals, int? branchId, CancellationToken ct)
    {
        var orders = await db.Orders.Include(o => o.Lines).Include(o => o.Payments)
            .Where(o => o.Advance && o.Status != OrderStatus.Cancelled && o.Payments.Any()
                && o.Lines.Any(l => l.BackorderQty > 0) && (branchId == null || o.BranchId == branchId))
            .ToListAsync(ct);
        if (orders.Count == 0) return 0;

        var given = 0;
        foreach (var branch in orders.GroupBy(o => o.BranchId))
        {
            var ids = branch.SelectMany(o => o.Lines).Select(l => l.ProductId).Distinct().ToList();
            var rows = (await db.Inventory.Where(i => i.BranchId == branch.Key && ids.Contains(i.ProductId)).ToListAsync(ct)).ToLookup(i => i.ProductId);
            string Key(int productId, string options) => rows[productId].Any(r => r.Variant != "") ? options : "";

            // What open orders have already promised from the shelf: everything but their waiting units.
            var promised = (await db.Orders.AsNoTracking()
                    .Where(o => o.BranchId == branch.Key && o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled && !o.StockTaken
                        && (o.ReservationExpiresAt == null || o.ReservationExpiresAt > DateTime.UtcNow))
                    .SelectMany(o => o.Lines).Where(l => ids.Contains(l.ProductId))
                    .Select(l => new { l.ProductId, l.Options, Units = l.Quantity - l.BackorderQty }).ToListAsync(ct))
                .GroupBy(l => (l.ProductId, Options: Key(l.ProductId, l.Options)))
                .ToDictionary(g => g.Key, g => g.Sum(l => l.Units));

            var filled = 0;
            foreach (var order in branch.OrderBy(o => o.Payments.Min(p => p.ReceivedAt)))
            {
                foreach (var line in order.Lines.Where(l => l.BackorderQty > 0))
                {
                    var (row, tracked, _) = Catalogue.StockRow(rows[line.ProductId], line.Options);
                    if (!tracked || row is null) continue;

                    var key = (line.ProductId, Options: Key(line.ProductId, line.Options));
                    var free = row.Quantity - promised.GetValueOrDefault(key);
                    var units = Math.Min(line.BackorderQty, Math.Max(0, free));
                    if (units == 0) continue;

                    line.BackorderQty -= units;
                    if (order.Status == OrderStatus.Completed) row.Quantity -= units; // paid for: it leaves the shelf now
                    else promised[key] = promised.GetValueOrDefault(key) + units;      // owed on: it is held until paid
                    filled += units;
                }
            }

            if (filled == 0) continue;
            await db.SaveChangesAsync(ct);
            given += filled;
            signals.StockroomChanged(branch.Key, "filled");
            signals.QueueChanged(branch.Key, "filled");
        }
        return given;
    }
}

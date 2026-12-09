using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Reports that look at sales from another side: who sold, which branch, which product, what hour and weekday, which
/// promotion; plus the line-by-line Detailed Sales Report and the cash accountability that RMO 24-2023's backend reports name.
/// </summary>
public static class AnalysisReportEndpoints
{
    internal sealed record PeopleDto(string Name, int Receipts, int Units, decimal Gross, decimal Discount, decimal Sales,
        decimal Returns, decimal NetSales, decimal AverageSale);
    internal sealed record BranchDto(string Branch, int Receipts, decimal Gross, decimal Discount, decimal Sales,
        decimal Returns, decimal NetSales, decimal AverageSale);
    internal sealed record SlotDto(string Slot, int Receipts, decimal Sales, decimal AverageSale);
    internal sealed record ProductDto(string Sku, string Name, string Category, int Units, decimal Gross, decimal Discount,
        decimal Sales, decimal NetOfTax, decimal Cost, decimal Margin, decimal? MarginPercent);
    internal sealed record DetailDto(string Receipt, DateTime PaidAt, string Sku, string Name, string Variant, int Quantity,
        decimal UnitPrice, decimal Gross, decimal Discount, decimal Net, decimal Tax);
    internal sealed record CashDto(DateTime OpenedAt, DateTime? ClosedAt, string Terminal, string Cashier, decimal OpeningCash,
        decimal CashSales, decimal NonCashSales, decimal CashIn, decimal CashOut, decimal CashRefunds, decimal ExpectedCash,
        decimal? CountedCash, decimal? ShortOver);
    internal sealed record PromotionUseDto(string Name, int Orders, int Units, decimal Saving);

    /// <summary>One sold line with its share of what the order was actually paid, before and after tax.</summary>
    sealed record LineSale(string Receipt, DateTime PaidAt, string Sku, string Name, string Category, string Options,
        int Quantity, decimal UnitPrice, decimal Gross, decimal Net, decimal NetOfTax, decimal Cost);

    public static void MapAnalysisReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports");

        group.MapGet("/associates", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);
            var branch = me!.BranchId;

            var sales = await ReportEndpoints.Sales(db, branch, start, end, ct);
            var units = await db.OrderLines.AsNoTracking()
                .Where(l => l.Order!.BranchId == branch && l.Order.Status == OrderStatus.Completed && l.Order.PaidAt >= start && l.Order.PaidAt < end)
                .GroupBy(l => l.Order!.Associate!.Name).Select(g => new { g.Key, Units = g.Sum(l => l.Quantity) })
                .ToDictionaryAsync(x => x.Key, x => x.Units, ct);
            var returns = await db.ReturnLines.AsNoTracking()
                .Where(l => l.ReturnRequest!.Order!.BranchId == branch && l.ReturnRequest.Status == ReturnStatus.Approved
                    && l.ReturnRequest.ApprovedAt >= start && l.ReturnRequest.ApprovedAt < end)
                .GroupBy(l => l.ReturnRequest!.Order!.Associate!.Name).Select(g => new { g.Key, Refund = g.Sum(l => l.LineRefund) })
                .ToDictionaryAsync(x => x.Key, x => x.Refund, ct);

            return Results.Ok(sales.GroupBy(s => s.SoldBy).Select(g =>
            {
                var total = g.Sum(s => s.Total);
                var back = returns.GetValueOrDefault(g.Key);
                return new PeopleDto(g.Key, g.Count(), units.GetValueOrDefault(g.Key), g.Sum(s => s.Subtotal),
                    g.Sum(s => s.Discount + s.VatAdjustment), total, back, total - back, Average(total, g.Count()));
            }).OrderByDescending(p => p.Sales).ToList());
        });

        // Every branch side by side; the one report that looks past the caller's own branch.
        group.MapGet("/branches", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.ReportsAllBranches);
            if (error is not null) return error;
            var (_, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);

            var rows = new List<BranchDto>();
            foreach (var b in await db.Branches.AsNoTracking().OrderBy(b => b.Name).ToListAsync(ct))
            {
                var sales = await ReportEndpoints.Sales(db, b.Id, start, end, ct);
                var back = (await ReportEndpoints.Returns(db, b.Id, start, end, ct)).Sum(r => r.Refund);
                var total = sales.Sum(s => s.Total);
                rows.Add(new BranchDto(b.Name, sales.Count, sales.Sum(s => s.Subtotal), sales.Sum(s => s.Discount + s.VatAdjustment),
                    total, back, total - back, Average(total, sales.Count)));
            }
            return Results.Ok(rows.OrderByDescending(r => r.Sales).ToList());
        });

        // Busy hours, from the first to the last hour that sold anything.
        group.MapGet("/hours", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, clock, start, end) = await ReportEndpoints.Period(db, from, to, ct);

            var byHour = (await ReportEndpoints.Sales(db, me!.BranchId, start, end, ct)).ToLookup(s => clock.Local(s.PaidAt).Hour);
            if (byHour.Count == 0) return Results.Ok(Array.Empty<SlotDto>());
            var first = byHour.Min(g => g.Key);
            var last = byHour.Max(g => g.Key);
            return Results.Ok(Enumerable.Range(first, last - first + 1).Select(h => Slot($"{h:00}:00", byHour[h].ToList())).ToList());
        });

        group.MapGet("/weekdays", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, clock, start, end) = await ReportEndpoints.Period(db, from, to, ct);

            var byDay = (await ReportEndpoints.Sales(db, me!.BranchId, start, end, ct)).ToLookup(s => clock.Local(s.PaidAt).DayOfWeek);
            DayOfWeek[] week = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];
            return Results.Ok(week.Select(d => Slot(d.ToString(), byDay[d].ToList())).ToList());
        });

        group.MapGet("/products", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);

            return Results.Ok((await Lines(db, me!.BranchId, start, end, ct))
                .GroupBy(l => new { l.Sku, l.Name, l.Category })
                .Select(g =>
                {
                    var exTax = g.Sum(l => l.NetOfTax);
                    var cost = g.Sum(l => l.Cost);
                    // No cost on file means no margin to show, not a 100% one.
                    return new ProductDto(g.Key.Sku, g.Key.Name, g.Key.Category, g.Sum(l => l.Quantity), g.Sum(l => l.Gross),
                        g.Sum(l => l.Gross - l.Net), g.Sum(l => l.Net), exTax, cost, exTax - cost,
                        cost == 0m || exTax == 0m ? null : Math.Round((exTax - cost) / exTax * 100m, 1));
                })
                .OrderByDescending(p => p.Sales).ToList());
        });

        // The BIR Detailed Sales Report: every line of every receipt, with its share of the order's discounts.
        group.MapGet("/detailed", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);

            return Results.Ok((await Lines(db, me!.BranchId, start, end, ct))
                .Select(l => new DetailDto(l.Receipt, l.PaidAt, l.Sku, l.Name, ProductEndpoints.VariantLabel(l.Options), l.Quantity,
                    l.UnitPrice, l.Gross, l.Gross - l.Net, l.Net, l.Net - l.NetOfTax))
                .ToList());
        });

        // The BIR Daily Cash Report and Terminal Accountability Report in one: each till session's cash, as counted.
        group.MapGet("/cash", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);

            var shifts = await db.Shifts.AsNoTracking().Include(s => s.Associate).Include(s => s.Branch)
                .Where(s => s.BranchId == me!.BranchId && s.OpenedAt < end && (s.ClosedAt == null || s.ClosedAt >= start))
                .OrderBy(s => s.OpenedAt).ToListAsync(ct);
            // shortcut: a few queries per till session; fine for a month, batch them if a year is slow.
            var rows = new List<CashDto>();
            foreach (var s in shifts)
            {
                var r = await TillEndpoints.BuildReadingAsync(db, s, ct);
                rows.Add(new CashDto(s.OpenedAt, s.ClosedAt, s.Branch?.TerminalCode ?? "", s.Associate?.Name ?? "", r.OpeningCash,
                    r.CashSales, r.NonCashSales, r.CashIn, r.CashOut, r.CashRefunds, r.ExpectedCash, s.ActualCash, s.Variance));
            }
            return Results.Ok(rows);
        });

        group.MapGet("/promotions", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);

            var used = await (
                    from p in db.OrderPromotions.AsNoTracking()
                    join o in db.Orders on p.OrderId equals o.Id
                    where o.BranchId == me!.BranchId && o.Status == OrderStatus.Completed && o.PaidAt >= start && o.PaidAt < end
                    select new { p.Name, p.OrderId, p.Units, p.Saving })
                .ToListAsync(ct);
            return Results.Ok(used.GroupBy(p => p.Name)
                .Select(g => new PromotionUseDto(g.Key, g.Select(p => p.OrderId).Distinct().Count(), g.Sum(p => p.Units), g.Sum(p => p.Saving)))
                .OrderByDescending(p => p.Saving).ToList());
        });
    }

    static decimal Average(decimal total, int count) => count == 0 ? 0m : Math.Round(total / count, 2, MidpointRounding.AwayFromZero);

    static SlotDto Slot(string name, List<SaleRow> sales) =>
        new(name, sales.Count, sales.Sum(s => s.Total), Average(sales.Sum(s => s.Total), sales.Count));

    static async Task<List<LineSale>> Lines(AppDb db, int branch, DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.OrderLines.AsNoTracking()
            .Where(l => l.Order!.BranchId == branch && l.Order.Status == OrderStatus.Completed && l.Order.PaidAt >= start && l.Order.PaidAt < end)
            .OrderBy(l => l.Order!.PaidAt).ThenBy(l => l.Id)
            .Select(l => new
            {
                l.OrderId, Receipt = l.Order!.ReceiptNumber ?? l.Order.Number, PaidAt = l.Order.PaidAt!.Value,
                l.Product!.Sku, l.Product.Name, l.Product.Category, l.Product.Cost, l.Options,
                l.Quantity, l.UnitPrice, l.TaxRate, l.PromoDiscount, l.Order.Total,
                Exempt = l.Order.SpecialDiscount > 0m && l.Order.SpecialVatExempt,
            })
            .ToListAsync(ct);

        var result = new List<LineSale>(rows.Count);
        foreach (var order in rows.GroupBy(r => r.OrderId))
        {
            var lines = order.ToList();
            // What the customer paid, shared over the lines by what each was charged after its promotion.
            var nets = SalesMath.Allocate(lines[0].Total, lines.Select(l => l.Quantity * l.UnitPrice - l.PromoDiscount).ToList());
            for (var i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                var exTax = l.Exempt ? nets[i] : Math.Round(nets[i] / (1m + l.TaxRate), 2, MidpointRounding.AwayFromZero);
                result.Add(new LineSale(l.Receipt, l.PaidAt, l.Sku, l.Name, l.Category, l.Options, l.Quantity, l.UnitPrice,
                    l.Quantity * l.UnitPrice, nets[i], exTax, l.Quantity * l.Cost));
            }
        }
        return result;
    }
}

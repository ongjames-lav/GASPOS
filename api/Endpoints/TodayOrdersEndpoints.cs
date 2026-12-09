using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Every order of the branch that is in play today, whoever rang it up, with the stage it has reached: waiting for payment,
/// part paid, waiting for stock, being prepared in the stock room, complete or voided. For the counter and the manager.
/// </summary>
public static class TodayOrdersEndpoints
{
    internal sealed record TodayOrderDto(string Number, string Customer, string Associate, DateTime At, int Items, decimal Total, decimal Paid,
        decimal Balance, string Stage, PickDto? Pick, string? Receipt, string? Dr = null);

    /// <summary>The stage in one word: unpaid, part, waiting, preparing, complete or voided.</summary>
    internal static string StageOf(Order o, decimal paid)
    {
        if (o.Status == OrderStatus.Cancelled) return "voided";
        var waiting = o.Lines.Any(l => l.BackorderQty > 0);
        if (o.Status == OrderStatus.Completed)
        {
            if (waiting) return "waiting";
            return Mappers.Pick(o) is { } pick && pick.Picked < pick.Total ? "preparing" : "complete";
        }
        if (waiting && o.Advance) return "waiting";
        return paid > 0m ? "part" : "unpaid";
    }

    public static void MapTodayOrdersEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/orders/today", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.CounterUse, Perm.DashboardView, Perm.RegisterUse);
            if (error is not null) return error;
            var branch = me!.BranchId;
            var (_, _, start, end) = await ReportEndpoints.Period(db, null, null, ct);

            // Open tickets stay until they are settled, even from an earlier day; finished ones are today's.
            var orders = await db.Orders.AsNoTracking().AsSplitQuery()
                .Include(o => o.Lines).Include(o => o.Payments).Include(o => o.Customer).Include(o => o.Associate)
                .Where(o => o.BranchId == branch
                    && (o.Status == OrderStatus.SentToCashier || (o.Status == OrderStatus.Draft && o.Payments.Any())
                        || (o.Status == OrderStatus.Completed && o.PaidAt >= start && o.PaidAt < end)
                        || (o.Status == OrderStatus.Cancelled && (o.SentAt != null || o.InvoiceNo != null) && o.UpdatedAt >= start && o.UpdatedAt < end)))
                .OrderByDescending(o => o.UpdatedAt).Take(300)
                .ToListAsync(ct);

            return Results.Ok(orders.Select(o =>
            {
                var paid = Mappers.Paid(o);
                return new TodayOrderDto(o.Number, o.Customer?.Name ?? "Walk-in customer", o.Associate?.Name ?? "", o.PaidAt ?? o.SentAt ?? o.CreatedAt,
                    o.Lines.Sum(l => l.Quantity), o.Total, paid, Settlement.Balance(o.Total, paid), StageOf(o, paid), Mappers.Pick(o), o.ReceiptNumber, o.DrNumber);
            }).ToList());
        });
    }
}

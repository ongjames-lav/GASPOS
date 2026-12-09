using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// The stock room (an optional module): the orders to prepare, with where each item sits on the shelf, and a button per
/// item to say it is picked. Payment is a separate matter, so an order is listed from the moment it is sent or rung up.
/// </summary>
public static class StockroomEndpoints
{
    internal sealed record StockroomLineDto(int Id, string Name, string Details, int Quantity, int Picked, int Waiting, string Location, string Zone, int? ZoneId, int? PinX, int? PinY);

    internal sealed record StockroomOrderDto(string Number, string Customer, DateTime SentAt, bool Paid, bool PartPaid, IReadOnlyList<StockroomLineDto> Lines);

    /// <summary>The signed-in stock room user, or the answer to send: refused without the permission, 404 while the module is off.</summary>
    static async Task<(Associate? Me, IResult? Error)> Gate(AppDb db, ClaimsPrincipal user, CancellationToken ct)
    {
        var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.StockPick);
        if (error is not null) return (null, error);
        return (await BusinessSettings.Load(db, ct)).StockroomEnabled ? (me, null) : (null, Results.NotFound());
    }

    /// <summary>Units of a line that can be picked now and have not been.</summary>
    static int ToPick(OrderLine l) => l.Quantity - l.BackorderQty - l.PickedQty;

    public static void MapStockroomEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/stockroom");

        group.MapGet("/orders", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Gate(db, user, ct);
            if (error is not null) return error;

            var orders = await db.Orders.AsNoTracking().AsSplitQuery()
                .Include(o => o.Lines).ThenInclude(l => l.Product)
                .Include(o => o.Customer).Include(o => o.Payments)
                .Where(o => o.BranchId == me!.BranchId && o.ForPicking && o.Status != OrderStatus.Cancelled
                    && o.Lines.Any(l => l.Quantity - l.BackorderQty - l.PickedQty > 0))
                .OrderBy(o => o.SentAt ?? o.CreatedAt)
                .Take(100)
                .ToListAsync(ct);

            // Where each item sits: the branch's shelf row for the product (and variant), as the stock count keeps it.
            var ids = orders.SelectMany(o => o.Lines).Select(l => l.ProductId).Distinct().ToList();
            var shelf = (await db.Inventory.AsNoTracking().Include(i => i.Zone)
                .Where(i => i.BranchId == me!.BranchId && ids.Contains(i.ProductId)).ToListAsync(ct)).ToLookup(i => i.ProductId);

            return Results.Ok(orders.Select(o => new StockroomOrderDto(
                o.Number, o.Customer?.Name ?? "Walk-in customer", o.SentAt ?? o.CreatedAt, Mappers.Paid(o) >= o.Total, Mappers.Paid(o) > 0m && Mappers.Paid(o) < o.Total,
                o.Lines.OrderBy(l => l.Id).Select(l =>
                {
                    var (row, _, _) = Catalogue.StockRow(shelf[l.ProductId], l.Options);
                    return new StockroomLineDto(l.Id, l.Product?.Name ?? "", Mappers.OrderLineDetails(l), l.Quantity, l.PickedQty, l.BackorderQty,
                        row?.Aisle ?? "", row?.Zone?.Name ?? "", row?.ZoneId, row?.PinX, row?.PinY);
                }).ToList())).ToList());
        });

        // How many orders wait: the side panel's badge.
        group.MapGet("/count", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Gate(db, user, ct);
            if (error is not null) return error;
            return Results.Ok(new
            {
                orders = await db.Orders.AsNoTracking().CountAsync(o => o.BranchId == me!.BranchId && o.ForPicking
                    && o.Status != OrderStatus.Cancelled && o.Lines.Any(l => l.Quantity - l.BackorderQty - l.PickedQty > 0), ct),
            });
        });

        // The units still to pick on this line are all picked. Picking twice changes nothing.
        group.MapPost("/orders/{number}/lines/{lineId:int}/picked", async (
            string number, int lineId, AppDb db, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Gate(db, user, ct);
            if (error is not null) return error;

            var order = await db.Orders.Include(o => o.Lines)
                .SingleOrDefaultAsync(o => o.Number == number && o.BranchId == me!.BranchId && o.ForPicking && o.Status != OrderStatus.Cancelled, ct);
            var line = order?.Lines.SingleOrDefault(l => l.Id == lineId);
            if (order is null || line is null) return Results.NotFound();

            var units = ToPick(line);
            if (units > 0)
            {
                line.PickedQty += units;
                line.PickedAt = DateTime.UtcNow;
                line.PickedById = me!.Id;
                AuditLog.Add(db, user, "StockPicked", "Order", order.Number, null, new { lineId, units });
                await db.SaveChangesAsync(ct);

                signals.StockroomChanged(order.BranchId, "picked");
                signals.QueueChanged(order.BranchId, "picked"); // the counter shows "picked 2 of 3"
                signals.OrderChanged(order.BranchId, order.AssociateId, order.Number); // so does the associate's list
                if (order.Lines.All(l => ToPick(l) <= 0 && l.BackorderQty == 0)) signals.OrderReady(order.BranchId, order.AssociateId, order.Number);
            }

            return Results.NoContent();
        });

        // One held-open response per stock room screen, like the counter's: every event is only a hint to re-read the list.
        group.MapGet("/stream", async (AppDb db, ClaimsPrincipal user, QueueSignals signals, HttpContext http, CancellationToken ct) =>
        {
            var (me, error) = await Gate(db, user, ct);
            if (error is not null) return error;

            var subscription = signals.Subscribe(me!.BranchId, associateId: null, counter: false, stockroom: true);
            try
            {
                await QueueSignals.StreamAsync(http, subscription, ct);
            }
            finally
            {
                signals.Unsubscribe(subscription);
            }
            return Results.Empty;
        });
    }
}

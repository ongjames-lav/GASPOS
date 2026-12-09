using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// The back-office side of advance orders (an optional module): the orders that are not complete, a button to give newly
/// arrived stock to the ones waiting, and the deposit slip. A deposit slip is not an invoice: the SI comes at full payment.
/// </summary>
public static class AdvanceOrderEndpoints
{
    internal sealed record AdvanceLineDto(string Name, string Details, int Quantity, int Waiting);

    internal sealed record AdvanceOrderDto(string Number, string? Invoice, string Customer, DateTime SentAt, decimal Total, decimal Paid,
        decimal Balance, string Status, IReadOnlyList<AdvanceLineDto> Lines);

    internal sealed record DepositRowDto(int? No, DateTime At, string Method, decimal Amount);

    internal sealed record DepositSlipDto(string BusinessName, string Branch, string Address, string Phone, string TaxIdLabel, string TaxId,
        string Order, string Customer, DateTime PrintedAt, IReadOnlyList<AdvanceLineDto> Lines, decimal Total, decimal Paid, decimal Balance,
        IReadOnlyList<DepositRowDto> Payments);

    /// <summary>The signed-in person, or the answer to send: refused without one of the permissions, 404 while the module is off.</summary>
    static async Task<(Associate? Me, IResult? Error)> Gate(AppDb db, ClaimsPrincipal user, CancellationToken ct, params string[] anyOf)
    {
        var (me, error) = await Authz.RequireAsync(db, user, ct, anyOf);
        if (error is not null) return (null, error);
        return (await BusinessSettings.Load(db, ct)).AdvanceOrdersEnabled ? (me, null) : (null, Results.NotFound());
    }

    static string Status(decimal paid, decimal total, bool waiting) =>
        paid < total ? (waiting ? "Waiting for stock" : "Ready: balance due") : "Paid: waiting for stock";

    public static void MapAdvanceOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/advance-orders");

        // Orders with money on them that are not finished: owing a balance, or paid and still short of stock.
        group.MapGet("", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Gate(db, user, ct, Perm.AdvanceManage);
            if (error is not null) return error;

            var orders = await db.Orders.AsNoTracking().AsSplitQuery()
                .Include(o => o.Lines).ThenInclude(l => l.Product).Include(o => o.Customer).Include(o => o.Payments)
                .Where(o => o.BranchId == me!.BranchId && o.Advance && o.Status != OrderStatus.Cancelled && o.Payments.Any()
                    && (o.Status != OrderStatus.Completed || o.Lines.Any(l => l.BackorderQty > 0)))
                .OrderBy(o => o.SentAt ?? o.CreatedAt)
                .Take(200)
                .ToListAsync(ct);

            return Results.Ok(orders.Select(o =>
            {
                var paid = Mappers.Paid(o);
                return new AdvanceOrderDto(o.Number, o.InvoiceNo is { } n ? InvoiceNumber.Format(n) : null, o.Customer?.Name ?? "Walk-in customer",
                    o.SentAt ?? o.CreatedAt, o.Total, paid, Settlement.Balance(o.Total, paid), Status(paid, o.Total, o.Lines.Any(l => l.BackorderQty > 0)),
                    o.Lines.OrderBy(l => l.Id).Select(l => new AdvanceLineDto(l.Product?.Name ?? "", Mappers.OrderLineDetails(l), l.Quantity, l.BackorderQty)).ToList());
            }).ToList());
        });

        // "Check stock": stock may have been counted in since an order was taken.
        group.MapPost("/check-stock", async (AppDb db, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Gate(db, user, ct, Perm.AdvanceManage);
            if (error is not null) return error;
            return Results.Ok(new { filled = await Backorders.FillAsync(db, signals, me!.BranchId, ct) });
        });

        group.MapGet("/{number}/slip", async (string number, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Gate(db, user, ct, Perm.RegisterUse, Perm.CounterUse, Perm.AdvanceManage, Perm.OrdersView);
            if (error is not null) return error;

            var o = await OrderEndpoints.Load(db, x => x.Number == number && x.BranchId == me!.BranchId, ct);
            if (o is null) return Results.NotFound();
            if (o.Payments.Count == 0) return Results.Problem("No deposit has been taken on this order.", statusCode: StatusCodes.Status409Conflict);

            var s = await BusinessSettings.Load(db, ct);
            var paid = Mappers.Paid(o);
            return Results.Ok(new DepositSlipDto(
                s.BusinessName, o.Branch?.Name ?? "", string.IsNullOrWhiteSpace(o.Branch?.Address) ? s.Address : o.Branch!.Address, s.Phone,
                string.IsNullOrWhiteSpace(s.TaxIdLabel) ? "TAX ID" : s.TaxIdLabel, s.TaxId, o.Number, o.Customer?.Name ?? "Walk-in customer", DateTime.UtcNow,
                o.Lines.OrderBy(l => l.Id).Select(l => new AdvanceLineDto(l.Product?.Name ?? "", Mappers.OrderLineDetails(l), l.Quantity, l.BackorderQty)).ToList(),
                o.Total, paid, Settlement.Balance(o.Total, paid),
                o.Payments.OrderBy(p => p.Id).Select(p => new DepositRowDto(p.DepositNo, p.ReceivedAt, Payment.Label(p.Method, p.MethodName), p.Amount)).ToList()));
        });
    }
}

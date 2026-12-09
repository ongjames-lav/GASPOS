using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Delivery receipts (an optional module). A DR is issued for a cart of goods that leave now and are billed later: it takes the
/// stock off the shelf, gets its own number and receipt, and leaves the cart waiting at the counter. Paying the cart issues the
/// sales invoice (the DR becomes Billed, stock is not taken twice). A DR is never a sale, so no BIR reading counts it.
/// </summary>
public static class DeliveryReceiptEndpoints
{
    /// <summary>A DR left open this many days is overdue (flagged on the Dashboard and the Deliveries list).</summary>
    internal const int OverdueDays = 7;

    internal sealed record IssueRequest(string? Reference, string? Notes);
    internal sealed record CancelRequest(string? Reason);

    internal sealed record DrItemDto(string Name, string Options, int Quantity, decimal UnitPrice, decimal LineTotal);

    internal sealed record DrReceiptDto(string Number, string BusinessName, string Branch, string Address, string Phone, string TaxIdLabel, string TaxId,
        DateTime IssuedAt, string Customer, string CustomerAddress, string IssuedBy, string? Reference, string? Notes,
        IReadOnlyList<DrItemDto> Items, decimal Subtotal, decimal Discount, decimal Total, string Status, string Order, string? Invoice, string Footer,
        string? Card = null, int? PointsBalance = null);

    internal sealed record DrRowDto(string Number, string Order, DateTime IssuedAt, string Customer, string IssuedBy, int Units, decimal Total,
        string Status, string? Invoice, int AgeDays, bool Overdue, string? CancelReason);

    /// <summary>The signed-in person, or the answer to send: refused without the permission, 404 while the module is off.</summary>
    static async Task<(Associate? Me, BusinessSettings? Settings, IResult? Error)> Gate(AppDb db, ClaimsPrincipal user, CancellationToken ct, string permission)
    {
        var (me, error) = await Authz.RequireAsync(db, user, ct, permission);
        if (error is not null) return (null, null, error);
        var settings = await BusinessSettings.Load(db, ct);
        return settings.DrEnabled ? (me, settings, null) : (null, null, Results.NotFound());
    }

    static async Task<DeliveryReceipt?> FindAsync(AppDb db, int branchId, string number, bool track, CancellationToken ct)
    {
        var dash = number.LastIndexOf('-');
        if (dash < 0 || !int.TryParse(number[(dash + 1)..], out var no)) return null;
        var prefix = number[..dash];
        var query = db.DeliveryReceipts.Include(d => d.Items).Include(d => d.Order).Include(d => d.Customer).Include(d => d.IssuedBy).Include(d => d.Branch).AsQueryable();
        if (!track) query = query.AsNoTracking();
        return await query.SingleOrDefaultAsync(d => d.BranchId == branchId && d.No == no && d.Prefix == prefix, ct);
    }

    static DrReceiptDto ToReceipt(DeliveryReceipt d, BusinessSettings s) => new(
        d.Number, s.BusinessName, d.Branch?.Name ?? "", string.IsNullOrWhiteSpace(d.Branch?.Address) ? s.Address : d.Branch!.Address, s.Phone,
        string.IsNullOrWhiteSpace(s.TaxIdLabel) ? "TAX ID" : s.TaxIdLabel, s.TaxId,
        d.IssuedAt, d.Customer?.Name ?? "Walk-in customer", d.Customer?.Address ?? "", d.IssuedBy?.Name ?? "", d.Reference, d.Notes,
        d.Items.OrderBy(i => i.Id).Select(i => new DrItemDto(i.Name, Catalogue.Decode(i.Options).Count == 0 ? "" : string.Join(" • ", Catalogue.Decode(i.Options).Select(c => c.Value)),
            i.Quantity, i.UnitPrice, i.LineTotal)).ToList(),
        d.Subtotal, d.Discount, d.Total, d.Status.ToString(), d.Order?.Number ?? "",
        d.Order?.InvoiceNo is { } n ? InvoiceNumber.Format(n) : null, s.DrFooter, d.Order?.CardLast4, d.Order?.PointsBalance);

    /// <summary>Puts a cart's stock back on the shelf, the way <c>AdjustStock</c> took it off.</summary>
    internal static async Task RestoreStockAsync(AppDb db, Order order, CancellationToken ct)
    {
        var ids = order.Lines.Select(l => l.ProductId).Distinct().ToList();
        var rows = (await db.Inventory.Where(i => i.BranchId == order.BranchId && ids.Contains(i.ProductId)).ToListAsync(ct)).ToLookup(i => i.ProductId);
        foreach (var group in order.Lines.GroupBy(l => (l.ProductId, Options: rows[l.ProductId].Any(r => r.Variant != "") ? l.Options : "")))
        {
            var (stock, tracked, _) = Catalogue.StockRow(rows[group.Key.ProductId], group.Key.Options);
            if (tracked && stock is not null) stock.Quantity += group.Sum(l => l.Quantity - l.BackorderQty);
        }
    }

    public static void MapDeliveryReceiptEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/dr");

        // Issue a DR for the cashier's own cart. Replaying the same call returns the DR already issued.
        group.MapPost("/{orderNumber}/issue", async (string orderNumber, IssueRequest? req, AppDb db, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, settings, error) = await Gate(db, user, ct, Perm.DrUse);
            if (error is not null) return error;

            var order = await OrderEndpoints.Load(db, o => o.Number == orderNumber, ct);
            if (order is null || order.BranchId != me!.BranchId || order.AssociateId != me.Id) return Results.NotFound();

            var existing = await FindByOrderAsync(db, order.Id, ct);
            if (existing is not null) return Results.Ok(ToReceipt(existing, settings!));

            if (order.Status is not (OrderStatus.Draft or OrderStatus.Held))
                return Results.Problem("This order cannot be issued as a delivery receipt in its current state.", statusCode: StatusCodes.Status409Conflict);
            if (order.Lines.Count == 0)
                return Results.Problem("Add at least one item before issuing a delivery receipt.", statusCode: StatusCodes.Status400BadRequest);
            var reference = req?.Reference?.Trim();
            var notes = req?.Notes?.Trim();
            if (reference?.Length > 60 || notes?.Length > 300)
                return Results.Problem("The reference is at most 60 characters and the notes 300.", statusCode: StatusCodes.Status400BadRequest);

            // A statutory discount is a VAT matter, and a delivery receipt carries none: it is claimed on the invoice.
            if (order.SpecialCode is not null)
                return Results.Problem("Remove the SC/PWD discount first. A delivery receipt carries no VAT; claim it when this is billed.", statusCode: StatusCodes.Status409Conflict);

            // Goods must be on the shelf: a delivery cannot wait for stock.
            if (await Backorders.GateAsync(db, order.BranchId, excludeOrderId: order.Id, order.Lines.ToList(), ct) is { } shortfall) return shortfall;
            if (order.Lines.Any(l => l.BackorderQty > 0))
                return Results.Problem("A delivery receipt is for goods in stock. Some of these are not on the shelf.", statusCode: StatusCodes.Status409Conflict);

            // Priced as a first payment would price it, so the DR and the invoice that follows agree.
            if (await Promotions.PriceOrderAsync(db, order, order.Customer, ct) is not null)
            {
                order.CouponCode = null;
                await Promotions.PriceOrderAsync(db, order, order.Customer, ct);
            }

            var now = DateTime.UtcNow;
            var key = $"dr:{order.BranchId}";
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"IF NOT EXISTS (SELECT 1 FROM Counters WHERE [Key] = {key}) INSERT INTO Counters ([Key], [Value]) VALUES ({key}, 0)", ct);
            var no = (int)await db.NextValueAsync(key, ct);

            var receipt = new DeliveryReceipt
            {
                BranchId = order.BranchId, No = no, Prefix = settings!.DrPrefix, OrderId = order.Id, CustomerId = order.CustomerId,
                IssuedById = me.Id, IssuedAt = now, Reference = string.IsNullOrEmpty(reference) ? null : reference,
                Notes = string.IsNullOrEmpty(notes) ? null : notes, Subtotal = order.Subtotal, Discount = order.Discount, Total = order.Total,
                Status = DrStatus.Open,
                Items = order.Lines.OrderBy(l => l.Id).Select(l => new DeliveryReceiptItem
                {
                    ProductId = l.ProductId, Name = l.Product?.Name ?? "", Options = l.Options, Quantity = l.Quantity,
                    UnitPrice = l.UnitPrice, LineTotal = l.Quantity * l.UnitPrice,
                }).ToList(),
            };
            db.DeliveryReceipts.Add(receipt);

            var warnings = await PosEndpoints.AdjustStock(db, order, ct);
            if (settings.PointsEnabled && order.CustomerId is { } holder) order.PointsBalance = await Points.BalanceAsync(db, holder, ct);
            order.StockTaken = true;
            order.DrNumber = receipt.Number;
            order.Status = OrderStatus.SentToCashier;
            order.SentAt = now;
            order.UpdatedAt = now;
            order.ReservationExpiresAt = null;
            if (settings.StockroomEnabled) order.ForPicking = true;

            AuditLog.Add(db, user, "DrIssued", "DeliveryReceipt", receipt.Number, null, new { order.Number, receipt.Total, units = order.Lines.Sum(l => l.Quantity), warnings });
            await db.SaveChangesAsync(ct);

            signals.QueueChanged(order.BranchId, "dr");
            if (order.ForPicking) signals.StockroomChanged(order.BranchId, "dr");
            signals.OrderChanged(order.BranchId, order.AssociateId, order.Number);

            var saved = await FindAsync(db, order.BranchId, receipt.Number, false, ct);
            return Results.Ok(ToReceipt(saved!, settings));
        });

        // The DR as a receipt to print or reprint.
        group.MapGet("/{number}", async (string number, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, settings, error) = await Gate(db, user, ct, Perm.DrUse);
            if (error is not null) return error;
            var receipt = await FindAsync(db, me!.BranchId, number, false, ct);
            return receipt is null ? Results.NotFound() : Results.Ok(ToReceipt(receipt, settings!));
        });

        // The branch's delivery receipts, newest first.
        group.MapGet("", async (string? status, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, _, error) = await Gate(db, user, ct, Perm.DrManage);
            if (error is not null) return error;

            var query = db.DeliveryReceipts.AsNoTracking().Where(d => d.BranchId == me!.BranchId);
            if (Enum.TryParse<DrStatus>(status, true, out var wanted)) query = query.Where(d => d.Status == wanted);

            var rows = await query.OrderByDescending(d => d.IssuedAt).Take(300)
                .Select(d => new
                {
                    d.Prefix, d.No, Order = d.Order!.Number, d.IssuedAt, Customer = d.Customer != null ? d.Customer.Name : "Walk-in customer",
                    IssuedBy = d.IssuedBy!.Name, Units = d.Items.Sum(i => i.Quantity), d.Total, d.Status, d.Order.InvoiceNo, d.CancelReason,
                }).ToListAsync(ct);

            var now = DateTime.UtcNow;
            return Results.Ok(rows.Select(r =>
            {
                var age = (int)(now - r.IssuedAt).TotalDays;
                return new DrRowDto($"{r.Prefix}-{r.No:D6}", r.Order, r.IssuedAt, r.Customer, r.IssuedBy, r.Units, r.Total, r.Status.ToString(),
                    r.InvoiceNo is { } n ? InvoiceNumber.Format(n) : null, age, r.Status == DrStatus.Open && age >= OverdueDays, r.CancelReason);
            }).ToList());
        });

        // An open DR whose goods came back or never left: the stock returns to the shelf and the cart is cancelled.
        group.MapPost("/{number}/cancel", async (string number, CancelRequest req, AppDb db, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, _, error) = await Gate(db, user, ct, Perm.DrManage);
            if (error is not null) return error;
            if (string.IsNullOrWhiteSpace(req.Reason) || req.Reason.Trim().Length > 200)
                return Results.Problem("Say why it is cancelled (up to 200 characters).", statusCode: StatusCodes.Status400BadRequest);

            var receipt = await FindAsync(db, me!.BranchId, number, true, ct);
            if (receipt is null) return Results.NotFound();
            if (receipt.Status != DrStatus.Open)
                return Results.Problem($"This delivery receipt is already {receipt.Status.ToString().ToLowerInvariant()}.", statusCode: StatusCodes.Status409Conflict);

            var order = await OrderEndpoints.Load(db, o => o.Id == receipt.OrderId, ct);
            if (order!.Payments.Count > 0)
                return Results.Problem("Payments were already taken on this order. Refund them before cancelling.", statusCode: StatusCodes.Status409Conflict);

            var now = DateTime.UtcNow;
            await RestoreStockAsync(db, order, ct);
            order.Status = OrderStatus.Cancelled;
            order.UpdatedAt = now;
            receipt.Status = DrStatus.Cancelled;
            receipt.CancelledAt = now;
            receipt.CancelledById = me.Id;
            receipt.CancelReason = req.Reason.Trim();
            AuditLog.Add(db, user, "DrCancelled", "DeliveryReceipt", receipt.Number, null, new { order.Number, receipt.CancelReason });
            await db.SaveChangesAsync(ct);

            signals.QueueChanged(order.BranchId, "dr-cancelled");
            signals.StockroomChanged(order.BranchId, "dr-cancelled");
            signals.OrderChanged(order.BranchId, order.AssociateId, order.Number);
            return Results.NoContent();
        });
    }

    static Task<DeliveryReceipt?> FindByOrderAsync(AppDb db, int orderId, CancellationToken ct) =>
        db.DeliveryReceipts.AsNoTracking().Include(d => d.Items).Include(d => d.Order).Include(d => d.Customer).Include(d => d.IssuedBy).Include(d => d.Branch)
            .SingleOrDefaultAsync(d => d.OrderId == orderId, ct);
}

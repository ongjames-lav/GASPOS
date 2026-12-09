using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class ReturnEndpoints
{
    /// <summary>
    /// A return takes back its share of the points the sale earned, and (refunded to the original method) gives back
    /// its share of the points the sale was paid with. shortcut: the balance may go below 0 when the earned points were
    /// already spent; settle that at the counter if it comes up.
    /// </summary>
    static async Task MovePointsAsync(AppDb db, ReturnRequest request, int approverId, CancellationToken ct)
    {
        var order = request.Order!;
        if (order.CustomerId is not { } customerId || order.Total <= 0m) return;
        var paidWithPoints = -await db.PointsEntries.Where(e => e.OrderId == order.Id && e.Kind == PointsKind.Redeem).SumAsync(e => (int?)e.Points, ct) ?? 0;
        var points = Points.OnReturn(order.PointsEarned, paidWithPoints, request.RefundTotal / order.Total,
            request.Resolution == ResolutionChannel.OriginalMethod);
        if (points == 0) return;
        db.PointsEntries.Add(new PointsEntry
        {
            CustomerId = customerId, OrderId = order.Id, Kind = PointsKind.Return, Points = points,
            Note = request.Number, AssociateId = approverId, CreatedAt = DateTime.UtcNow,
        });
    }

    /// <summary>BIR-style retail return window: seven days from issue.</summary>
    const int PolicyDays = 7;

    public static void MapReturnEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/returns");
        group.RequireForWrites(Perm.ReturnsUse, Perm.ReturnsApprove);

        // Receipt lookup that seeds the returns screen.
        group.MapGet("/{receipt}", async (string receipt, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var found = db.Orders
                .Include(o => o.Lines).ThenInclude(l => l.Product)
                .Include(o => o.Customer)
                .Include(o => o.Branch);
            // The customer's slip shows only the invoice number, which is unique per branch: digits mean the invoice number at this branch.
            var invoiceNo = receipt.All(char.IsAsciiDigit) && int.TryParse(receipt, out var n) ? n : (int?)null;
            var branchId = int.TryParse(user.FindFirstValue("branchId"), out var b) ? b : 0;
            var order = invoiceNo is { } number
                ? await found.SingleOrDefaultAsync(o => o.BranchId == branchId && o.InvoiceNo == number, ct)
                : await found.SingleOrDefaultAsync(o => o.ReceiptNumber == receipt, ct);

            if (order is null)
                return Results.NotFound();

            var returned = await AlreadyReturned(db, order.Id, ct);
            var issuedAt = order.PaidAt ?? order.SentAt ?? order.CreatedAt;
            var elapsedDays = (int)Math.Floor((DateTime.UtcNow - issuedAt).TotalDays);
            var daysRemaining = Math.Max(0, PolicyDays - elapsedDays);

            var lines = order.Lines
                .OrderBy(l => l.Id)
                .Select(l =>
                {
                    var already = returned.GetValueOrDefault(l.Id);
                    return new ReturnSourceLineDto(
                        l.Id,
                        l.Product?.Sku ?? "",
                        l.Product?.Name ?? "",
                        Mappers.OrderLineDetails(l),
                        l.Quantity,
                        already,
                        l.UnitPrice,
                        // What the line was sold for: its promotion saving is already off.
                        Math.Round(l.UnitPrice * l.Quantity - l.PromoDiscount, 2, MidpointRounding.AwayFromZero));
                })
                .ToList();

            return Results.Ok(new ReturnSourceDto(
                order.Number,
                order.ReceiptNumber!,
                issuedAt,
                order.Customer?.Name ?? "Walk-in customer",
                order.TradeDiscountPercent,
                order.Branch?.Name ?? "",
                daysRemaining,
                order.Status == OrderStatus.Completed && daysRemaining > 0,
                lines));
        });

        group.MapPost("", async (CreateReturnRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me)
                return Results.Unauthorized();

            if (req.Lines is not { Count: > 0 })
                return Results.Problem("Select at least one item to return.", statusCode: StatusCodes.Status400BadRequest);

            var order = await db.Orders
                .Include(o => o.Lines).ThenInclude(l => l.Product)
                .SingleOrDefaultAsync(o => o.Number == req.OrderNumber, ct);

            if (order is null)
                return Results.NotFound();

            if (order.Status != OrderStatus.Completed)
                return Results.Problem("Only paid orders can be returned.",
                    statusCode: StatusCodes.Status409Conflict);

            var issuedAt = order.PaidAt ?? order.SentAt ?? order.CreatedAt;
            if ((DateTime.UtcNow - issuedAt).TotalDays > PolicyDays)
                return Results.Problem($"This receipt is outside the {PolicyDays}-day return window.",
                    statusCode: StatusCodes.Status409Conflict);

            var returned = await AlreadyReturned(db, order.Id, ct);
            var byLineId = order.Lines.ToDictionary(l => l.Id);

            var sequence = await db.NextValueAsync("return", ct);
            var request = new ReturnRequest
            {
                Number = $"RTN-{sequence:D4}",
                OrderId = order.Id,
                AssociateId = me,
                Status = ReturnStatus.PendingApproval,
                Resolution = req.Resolution,
                InspectionNotes = req.InspectionNotes?.Trim() ?? "",
                CreatedAt = DateTime.UtcNow,
            };

            foreach (var input in req.Lines)
            {
                if (!byLineId.TryGetValue(input.OrderLineId, out var line))
                    return Results.Problem($"Line {input.OrderLineId} is not part of order {order.Number}.",
                        statusCode: StatusCodes.Status400BadRequest);

                var remaining = line.Quantity - returned.GetValueOrDefault(line.Id);
                if (input.Quantity < 1 || input.Quantity > remaining)
                    return Results.Problem(
                        $"Cannot return {input.Quantity} × {line.Product?.Name}; {remaining} eligible.",
                        statusCode: StatusCodes.Status400BadRequest);

                if (string.IsNullOrWhiteSpace(input.Reason))
                    return Results.Problem("Every returned item needs a reason.",
                        statusCode: StatusCodes.Status400BadRequest);

                request.Lines.Add(new ReturnLine
                {
                    OrderLineId = line.Id,
                    Quantity = input.Quantity,
                    Reason = input.Reason.Trim(),
                });
            }

            // The refund is the returned merchandise less its share of the promotions and the trade tier
            // that were granted on it, which is the same arithmetic as the original order.
            decimal PromoShare(ReturnLine l) =>
                Math.Round(byLineId[l.OrderLineId].PromoDiscount * l.Quantity / byLineId[l.OrderLineId].Quantity, 2, MidpointRounding.AwayFromZero);
            var grossLines = request.Lines
                .Select(l => new PricedLine(l.Quantity, byLineId[l.OrderLineId].UnitPrice, byLineId[l.OrderLineId].TaxRate, PromoShare(l)))
                .ToList();

            // The sale's own tax mode: an inclusive order's total equals its discounted net.
            // A statutory (SC/PWD) sale is refunded on its own terms: VAT off first, then the same percent.
            var special = order.SpecialDiscount > 0m;
            var saleIncludedTax = special && order.SpecialVatExempt
                ? order.VatAdjustment > 0m
                : order.Total == order.Subtotal - order.Discount;
            var totals = special
                ? Pricing.CalculateSpecial(grossLines, order.SpecialPercent, order.SpecialVatExempt, saleIncludedTax)
                : Pricing.Calculate(grossLines, order.TradeDiscountPercent, saleIncludedTax);
            request.GrossValue = totals.Subtotal;
            request.TradeReversal = totals.Discount;
            request.RefundTotal = totals.Total;

            // Per-line refunds must sum exactly to the headline figure, so the rounding
            // residue is parked on the largest line rather than left floating.
            var refunds = new decimal[request.Lines.Count];
            var running = 0m;
            var largestIndex = 0;
            var largestGross = -1m;
            var index = 0;

            foreach (var line in request.Lines)
            {
                var gross = line.Quantity * byLineId[line.OrderLineId].UnitPrice - PromoShare(line);
                var share = special
                    ? (totals.Subtotal == 0m ? 0m : gross * totals.Total / totals.Subtotal)
                    : gross * (100m - order.TradeDiscountPercent) / 100m;
                refunds[index] = Math.Round(share, 2, MidpointRounding.AwayFromZero);
                running += refunds[index];

                if (gross > largestGross)
                {
                    largestGross = gross;
                    largestIndex = index;
                }

                index++;
            }

            var residue = totals.Total - running;
            if (residue != 0m)
                refunds[largestIndex] += residue;

            index = 0;
            foreach (var line in request.Lines)
                line.LineRefund = refunds[index++];

            db.ReturnRequests.Add(request);
            await db.SaveChangesAsync(ct);

            var created = await Load(db, request.Id, ct);
            return Results.Created($"/api/returns/{request.Number}", Mappers.Return(created!));
        });

        // Manager / cashier supervisor sign-off. This is the dual-custody gate from the PRD.
        group.MapPost("/{number}/approve", async (string number, ApproveReturnRequest req, AppDb db, HttpContext http, PinAttempts attempts, CancellationToken ct) =>
        {
            var request = await Load(db, number, ct);
            if (request is null)
                return Results.NotFound();

            if (request.Status != ReturnStatus.PendingApproval)
                return Results.Problem("This claim is not awaiting approval.", statusCode: StatusCodes.Status409Conflict);

            if (string.IsNullOrWhiteSpace(req.ManagerPin))
                return Results.Problem("A supervisor PIN is required.", statusCode: StatusCodes.Status400BadRequest);

            var branchId = request.Order!.BranchId;
            var device = Session.DeviceKey(http);
            var now = DateTime.UtcNow;

            if (attempts.LockedFor(branchId, device, now) is { } lockedFor)
                return Results.Json(new
                {
                    title = "Too many incorrect attempts.",
                    message = $"Try again in {Math.Ceiling(lockedFor.TotalSeconds)} seconds.",
                    attemptsRemaining = 0,
                    retryAfterSeconds = (int)Math.Ceiling(lockedFor.TotalSeconds),
                }, statusCode: StatusCodes.Status429TooManyRequests);

            // The order's branch only, and never the associate who raised the claim.
            var approvers = await db.Associates
                .Where(a => a.BranchId == branchId && a.IsActive && a.Id != request.AssociateId
                    && a.RoleDef!.Permissions.Any(p => p.Permission == Perm.ReturnsApprove))
                .ToListAsync(ct);

            var approver = approvers.FirstOrDefault(a => PinHasher.Verify(req.ManagerPin, a.PinHash, a.PinSalt));

            if (approver is null)
            {
                attempts.RegisterFailure(branchId, device, now);
                return Results.Json(new { title = "Supervisor PIN rejected." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            attempts.Reset(branchId, device);
            if (!await Licenses.AllowsAsync(db, approver.Id, ct)) return Licenses.Denied();
            request.ApprovedById = approver.Id;
            request.ApprovedBy = approver;
            request.Status = ReturnStatus.Approved;
            request.ApprovedAt = DateTime.UtcNow;

            if (request.Resolution == ResolutionChannel.CashRefund)
            {
                var cashierId = http.User.AssociateId();
                var shift = cashierId is null ? null : await db.Shifts.SingleOrDefaultAsync(s => s.BranchId == branchId
                    && s.AssociateId == cashierId && s.Status == ShiftStatus.Open, ct);
                if (shift is null)
                    return Results.Problem("Open the till before approving a cash refund.", statusCode: StatusCodes.Status409Conflict);
                request.ShiftId = shift.Id;
            }
            AuditLog.Add(db, http.User, "ReturnApproved", "ReturnRequest", request.Number, null,
                new { request.Resolution, ApprovedBy = approver.Name });
            await MovePointsAsync(db, request, approver.Id, ct);

            await db.SaveChangesAsync(ct);

            return Results.Ok(Mappers.Return(request));
        })
        .RequireRateLimiting("pin-login");
    }

    static Task<ReturnRequest?> Load(AppDb db, int id, CancellationToken ct) =>
        db.ReturnRequests
            .Include(r => r.Order)
            .Include(r => r.Associate).Include(r => r.ApprovedBy)
            .Include(r => r.Lines).ThenInclude(l => l.OrderLine).ThenInclude(o => o!.Product)
            .SingleOrDefaultAsync(r => r.Id == id, ct);

    static Task<ReturnRequest?> Load(AppDb db, string number, CancellationToken ct) =>
        db.ReturnRequests
            .Include(r => r.Order)
            .Include(r => r.Associate).Include(r => r.ApprovedBy)
            .Include(r => r.Lines).ThenInclude(l => l.OrderLine).ThenInclude(o => o!.Product)
            .SingleOrDefaultAsync(r => r.Number == number, ct);

    /// <summary>Quantity already committed to a live claim, per order line.</summary>
    static async Task<Dictionary<int, int>> AlreadyReturned(AppDb db, int orderId, CancellationToken ct)
    {
        var rows = await (
            from line in db.ReturnLines
            join request in db.ReturnRequests on line.ReturnRequestId equals request.Id
            where request.OrderId == orderId && request.Status != ReturnStatus.Rejected
            group line by line.OrderLineId into grouped
            select new { OrderLineId = grouped.Key, Quantity = grouped.Sum(l => l.Quantity) }
        ).ToListAsync(ct);

        return rows.ToDictionary(r => r.OrderLineId, r => r.Quantity);
    }
}

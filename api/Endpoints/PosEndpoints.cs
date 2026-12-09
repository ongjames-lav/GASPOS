using System.Linq.Expressions;
using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// The counter side of an order: what is waiting to be paid, taking tender against it, and
/// voiding a ticket that never reached the till. A separate POS client would consume exactly
/// these endpoints — one database, one set of money rules.
/// </summary>
public static class PosEndpoints
{
    /// <summary>Who may take money. One list, so the policy is changed in one place.</summary>

    public static void MapPosEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/pos");

        group.MapGet("/queue", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct, Perm.CounterUse);
            if (error is not null) return error;

            var now = DateTime.UtcNow;

            // Two collection navigations: split them so a busy queue does not fan out into a
            // cartesian product of lines × tenders.
            var orders = await db.Orders
                .AsSplitQuery()
                .Include(o => o.Lines)
                .Include(o => o.Customer)
                .Include(o => o.Associate)
                .Include(o => o.Payments).ThenInclude(p => p.ReceivedBy)
                .Where(o => o.Status == OrderStatus.SentToCashier && o.BranchId == me!.BranchId && !(o.Advance && o.Payments.Any()))
                .OrderBy(o => o.SentAt ?? o.CreatedAt)
                .Take(50)
                .ToListAsync(ct);

            return Results.Ok(orders.Select(o => Mappers.QueueItem(o, now)).ToList());
        });

        // One held-open response per till. The browser reconnects on its own; a dropped
        // connection costs the counter nothing but a missed nudge, since every event is
        // only ever a hint to re-read the queue.
        group.MapGet("/stream", async (
            AppDb db, ClaimsPrincipal user, QueueSignals signals, HttpContext http, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct, Perm.CounterUse);
            if (error is not null) return error;

            var subscription = signals.Subscribe(me!.BranchId, associateId: null, counter: true);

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

        group.MapPost("/{number}/payments", async (
            string number, PayRequest req, AppDb db, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;

            var order = await Load(db, number, ct);
            if (order is null) return Results.NotFound();
            if (order.BranchId != me!.BranchId)
                return Results.Problem("This ticket belongs to another branch.", statusCode: StatusCodes.Status409Conflict);

            var clientRef = req.ClientRef ?? Guid.NewGuid();

            // A retried tap returns the original tender: the money was already taken once.
            // Checked before the open-shift requirement below, so a replay never fails just
            // because the till has since closed.
            var replay = await db.Payments
                .Include(p => p.ReceivedBy)
                .SingleOrDefaultAsync(p => p.ClientRef == clientRef, ct);

            if (replay is not null)
            {
                if (replay.OrderId != order.Id)
                    return Results.Problem("That payment reference belongs to another order.",
                        statusCode: StatusCodes.Status409Conflict);

                var unchanged = await Load(db, order.Number, ct);
                return Results.Ok(new PaymentResultDto(
                    Mappers.OrderDetail(unchanged!), Mappers.Payment(replay),
                    Mappers.Paid(unchanged!), Settlement.Balance(unchanged!.Total, Mappers.Paid(unchanged)),
                    0m, []));
            }

            if (order.Status == OrderStatus.Completed)
                return Results.Problem("This order is already settled.", statusCode: StatusCodes.Status409Conflict);
            // A direct sale: the counter rings up its own draft and is paid without the queue.
            var directSale = order.Status == OrderStatus.Draft && order.AssociateId == me.Id;
            if (order.Status != OrderStatus.SentToCashier && !directSale)
                return Results.Problem("Only a dispatched order can take payment.",
                    statusCode: StatusCodes.Status409Conflict);

            var shift = await db.Shifts.SingleOrDefaultAsync(s => s.BranchId == me.BranchId && s.AssociateId == me.Id && s.Status == ShiftStatus.Open, ct);
            if (shift is null)
                return Results.Problem("Open the till before taking payment.", statusCode: StatusCodes.Status409Conflict);

            // The first tender re-prices the promotions: a happy hour that has ended, or a limit another till
            // has used up, is never charged at the deal. Later tenders keep the total the first one agreed.
            if (order.Payments.Count == 0)
            {
                var before = order.Total;
                if (await Promotions.PriceOrderAsync(db, order, order.Customer, ct) is not null)
                {
                    order.CouponCode = null;
                    await Promotions.PriceOrderAsync(db, order, order.Customer, ct);
                }
                if (order.Total != before)
                {
                    order.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(ct);
                    signals.QueueChanged(order.BranchId, "repriced");
                    return Results.Problem(
                        $"Promotions changed since this order was priced. The new total is {order.Total:0.00}.",
                        statusCode: StatusCodes.Status409Conflict);
                }
            }

            // Stock may have come in (or gone) since this order was written: what is short is worked out again at the first payment.
            if (order.Payments.Count == 0 && !order.StockTaken && (await BusinessSettings.Load(db, ct)).AdvanceOrdersEnabled)
            {
                await Backorders.GateAsync(db, order.BranchId, excludeOrderId: order.Id, order.Lines.ToList(), ct);
                order.Advance = order.Lines.Any(l => l.BackorderQty > 0);
            }

            var amount = Math.Round(req.Amount, 2, MidpointRounding.AwayFromZero);
            if (amount <= 0m)
                return Results.Problem("A payment must be greater than zero.", statusCode: StatusCodes.Status400BadRequest);

            var paid = Mappers.Paid(order);
            var balance = Settlement.Balance(order.Total, paid);

            if (balance <= 0m)
                return Results.Problem("This order is already settled.", statusCode: StatusCodes.Status409Conflict);

            if (amount > balance)
                return Results.Problem(
                    $"That is more than the balance. Apply at most {balance:0.00}.",
                    statusCode: StatusCodes.Status400BadRequest);

            // Paying with points: the customer on the sale must have them, in whole points, and they give no change.
            var settings = await BusinessSettings.Load(db, ct);
            if (!settings.MerchandiseEnabled && paid == 0 && order.Lines.Any(l => l.FuelDeliveryId == null))
                return Results.Problem("Merchandise checkout is switched off in Maintenance.", statusCode: 409);
            var pointsSpent = 0;
            if (req.Method == TenderMethod.Points)
            {
                if (!settings.PointsEnabled)
                    return Results.Problem("Points are switched off.", statusCode: StatusCodes.Status400BadRequest);
                if (order.CustomerId is not { } holder)
                    return Results.Problem("Put the customer on the sale to pay with their points.", statusCode: StatusCodes.Status400BadRequest);
                if (Points.ForAmount(amount, settings.PointValue) is not { } needed)
                    return Results.Problem($"Points pay in steps of {settings.PointValue:0.00}.", statusCode: StatusCodes.Status400BadRequest);
                // shortcut: two tills spending one customer's points in the same instant can both pass; lock per customer if that happens.
                var available = await Points.BalanceAsync(db, holder, ct);
                if (needed > available)
                    return Results.Problem($"The customer has {available} points, worth {available * settings.PointValue:0.00}.",
                        statusCode: StatusCodes.Status400BadRequest);
                pointsSpent = needed;
            }

            // A card or e-wallet payment records what its setup asks for (Maintenance > Payment methods).
            var reference = req.Reference?.Trim() is { Length: > 0 } r ? r : null;
            var bank = req.Bank?.Trim() is { Length: > 0 } k ? k : null;
            var asksDetails = TenderSetup.Methods.Contains(req.Method) || req.Method == TenderMethod.Other;
            string? methodName = null;
            if (asksDetails)
            {
                TenderSetup? setup;
                if (req.Method == TenderMethod.Other)
                {
                    var wanted = req.MethodName?.Trim();
                    var other = await db.OtherTenders.AsNoTracking().SingleOrDefaultAsync(o => o.Name == wanted, ct);
                    methodName = other?.Name;
                    setup = other is null ? null : new TenderSetup { Enabled = other.Enabled, AskReference = other.AskReference, AskBank = other.AskBank, AskDate = other.AskDate };
                }
                else
                {
                    setup = await db.TenderSetups.AsNoTracking().SingleOrDefaultAsync(t => t.Method == req.Method, ct) ?? TenderSetup.Default(req.Method);
                }
                var missing = setup is null ? "Choose one of the payment methods set up in Maintenance."
                    : !setup.Enabled ? $"{methodName ?? req.Method.ToString()} is switched off."
                    : setup.AskReference && reference is null ? "Enter the transaction reference."
                    : setup.AskBank && bank is null ? "Enter the bank or card."
                    : setup.AskDate && req.PaidOn is null ? "Enter the transaction date."
                    : reference?.Length > 60 || bank?.Length > 60 ? "The reference and bank are at most 60 characters."
                    : null;
                if (missing is not null) return Results.Problem(missing, statusCode: StatusCodes.Status400BadRequest);
            }

            var tendered = req.Method == TenderMethod.Points ? amount : Math.Round(req.Tendered ?? amount, 2, MidpointRounding.AwayFromZero);
            if (tendered < amount)
                return Results.Problem("Cash received cannot be less than the amount applied.",
                    statusCode: StatusCodes.Status400BadRequest);

            var change = Settlement.Change(amount, tendered);
            var now = DateTime.UtcNow;
            var settled = Settlement.Settles(order.Total, paid, amount);
            var fuelIds = order.Lines.Where(l => l.FuelDeliveryId.HasValue)
                .Select(l => l.FuelDeliveryId!.Value).ToList();
            if (fuelIds.Count > 0)
            {
                var fuel = await db.FuelDeliveries.Where(d => d.BranchId == order.BranchId && fuelIds.Contains(d.Id)).ToListAsync(ct);
                if (fuel.Count != fuelIds.Count || fuel.Any(d => d.OrderId is not null && d.OrderId != order.Id))
                    return Results.Problem("A fuel delivery was already attached to another payment.", statusCode: 409);
                if (fuel.Any(d => d.RequiresReview))
                    return Results.Problem("A fuel delivery in this sale needs supervisor review before payment.", statusCode: 409);
                foreach (var delivery in fuel) delivery.OrderId = order.Id;
            }

            List<string> stockWarnings = [];
            // Money paid before this tender; points earn nothing, so points tenders are left out.
            var paidInMoney = order.Payments.Where(p => p.Method != TenderMethod.Points).Sum(p => p.Amount)
                + (req.Method == TenderMethod.Points ? 0m : amount);

            // One SaveChanges below covers the tender, the status flip and the stock movement,
            // so EF wraps them in a single transaction; the provider's retry strategy forbids
            // a user-initiated transaction around it.
            var payment = new Payment
            {
                OrderId = order.Id,
                Method = req.Method,
                Amount = amount,
                Tendered = tendered,
                ChangeGiven = change,
                ClientRef = clientRef,
                ReceivedById = me.Id,
                ReceivedAt = now,
                ShiftId = shift.Id,
                MethodName = methodName,
                Reference = asksDetails ? reference : null,
                Bank = asksDetails ? bank : null,
                PaidOn = asksDetails ? req.PaidOn : null,
            };

            // An order that was not sent from the floor (a Register sale) joins the stock room at its first payment.
            var joinsStockroom = settings.StockroomEnabled && !order.ForPicking;
            if (joinsStockroom) order.ForPicking = true;

            db.Payments.Add(payment);
            // A payment on an advance order that does not settle it is a deposit: it gets a slip number, not an invoice,
            // and the order keeps its in-stock units held until the balance is paid.
            if (!settled && order.Advance)
            {
                payment.DepositNo = await Backorders.NextDepositNoAsync(db, order.BranchId, ct);
                order.ReservationExpiresAt = null;
            }
            if (pointsSpent > 0)
                db.PointsEntries.Add(new PointsEntry
                {
                    CustomerId = order.CustomerId!.Value, OrderId = order.Id, Kind = PointsKind.Redeem, Points = -pointsSpent,
                    Note = order.Number, AssociateId = me.Id, CreatedAt = now,
                });
            order.UpdatedAt = now;
            AuditLog.Add(db, user, "PaymentReceived", "Payment", null, null, new { order.Number, payment.Amount, payment.Method });

            if (settled)
            {
                order.Status = OrderStatus.Completed;
                order.PaidAt = now;

                order.ReceiptNumber ??= $"REC-{now.Year}-{await db.NextValueAsync("receipt", ct):D4}";
                // The BIR invoice number and how the invoice reads today; a reprint shows exactly this.
                if (order.InvoiceNo is null) await Invoices.IssueAsync(db, order, settings, ct);

                // A delivery receipt is billed by this invoice; its stock already left the shelf when it was issued.
                if (order.StockTaken && await db.DeliveryReceipts.SingleOrDefaultAsync(d => d.OrderId == order.Id, ct) is { } billed)
                {
                    billed.Status = DrStatus.Billed;
                    billed.BilledAt = now;
                    AuditLog.Add(db, user, "DrBilled", "DeliveryReceipt", billed.Number, null, new { order.Number, order.InvoiceNo });
                }

                // Stock leaves the shelf when the money lands, not when the ticket is printed.
                if (!order.StockTaken) stockWarnings.AddRange(await AdjustStock(db, order, ct));

                // The customer's points after this sale, for the receipt (this payment's own redeem is not saved yet).
                if (settings.PointsEnabled && order.CustomerId is { } holder)
                    order.PointsBalance = await Points.BalanceAsync(db, holder, ct) - pointsSpent + Points.Earned(paidInMoney, settings.SpendPerPoint);

                if (settings.PointsEnabled && order.CustomerId is { } earner && Points.Earned(paidInMoney, settings.SpendPerPoint) is > 0 and var earned)
                {
                    order.PointsEarned = earned;
                    db.PointsEntries.Add(new PointsEntry
                    {
                        CustomerId = earner, OrderId = order.Id, Kind = PointsKind.Earn, Points = earned,
                        Note = order.ReceiptNumber, AssociateId = me.Id, CreatedAt = now,
                    });
                }
            }

            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) when (fuelIds.Count > 0)
            {
                return Results.Problem("A fuel delivery changed while taking payment. Refresh the sale before retrying.", statusCode: 409);
            }

            // Every till at this branch re-reads the queue: the balance moved, and if the
            // order settled it is no longer owed and must leave the waiting list. The
            // associate holding the tablet hears too, so the confirmation screen can say
            // "paid" while the client is still standing at the counter.
            signals.QueueChanged(order.BranchId, settled ? "settled" : "tender");
            if (joinsStockroom) signals.StockroomChanged(order.BranchId, "paid");
            signals.OrderChanged(order.BranchId, order.AssociateId, order.Number);

            var saved = await Load(db, order.Number, ct);

            return Results.Ok(new PaymentResultDto(
                Mappers.OrderDetail(saved!),
                Mappers.Payment(payment),
                paid + amount,
                Settlement.Balance(order.Total, paid + amount),
                change,
                stockWarnings));
        });

        // No domain write — just lets the customer-facing display mirror whatever ticket the
        // cashier is working, over the same stream the counter queue already uses.
        group.MapPost("/{number}/select", async (
            string number, AppDb db, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;
            signals.TillSelectionChanged(me!.BranchId, number);
            return Results.NoContent();
        });

        // Blanks the customer display: the cashier put the ticket down.
        group.MapPost("/deselect", async (AppDb db, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;
            signals.TillSelectionChanged(me!.BranchId, null);
            return Results.NoContent();
        });

        // A void needs a supervisor's PIN and a reason. It covers a ticket at the counter that nobody has paid, and an invoice
        // already paid in this till session (a cashier's mistake the same day): the invoice number stays in the sequence,
        // marked VOID, and the stock, the money and any points go back. Later than that, reverse it with a return.
        group.MapPost("/{number}/void", async (
            string number, VoidRequest? req, AppDb db, QueueSignals signals, PinAttempts attempts, HttpContext http,
            ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct, Perm.CounterUse);
            if (error is not null) return error;

            var order = await Load(db, number, ct);
            if (order is null) return Results.NotFound();
            if (order.BranchId != me!.BranchId)
                return Results.Problem("This ticket belongs to another branch.", statusCode: StatusCodes.Status409Conflict);

            var reason = req?.Reason?.Trim() ?? "";
            if (reason.Length is 0 or > 250)
                return Results.Problem("Say why it is voided (up to 250 characters).", statusCode: StatusCodes.Status400BadRequest);

            var paid = order.Status == OrderStatus.Completed;
            if (order.Status != OrderStatus.SentToCashier && !paid)
                return Results.Problem("Only a dispatched or a paid order can be voided.", statusCode: StatusCodes.Status409Conflict);

            if (order.StockTaken)
                return Results.Problem(paid
                    ? "This sale billed a delivery receipt. Reverse it with a return."
                    : "This order has a delivery receipt. Cancel the delivery receipt instead.", statusCode: StatusCodes.Status409Conflict);

            if (!paid && order.Payments.Count > 0)
                return Results.Problem("Money has already been taken. Refund it through a return instead.", statusCode: StatusCodes.Status409Conflict);

            if (paid)
            {
                if (order.InvoiceNo is null || order.Advance)
                    return Results.Problem("This sale has no sales invoice to void. Reverse it with a return.", statusCode: StatusCodes.Status409Conflict);
                var shift = await db.Shifts.SingleOrDefaultAsync(s => s.BranchId == me.BranchId && s.AssociateId == me.Id && s.Status == ShiftStatus.Open, ct);
                if (shift is null || order.Payments.Any(p => p.ShiftId != shift.Id))
                    return Results.Problem("An invoice can only be voided in the till session it was paid in. Reverse it with a return.", statusCode: StatusCodes.Status409Conflict);
                if (await db.ReturnRequests.AnyAsync(r => r.OrderId == order.Id && r.Status != ReturnStatus.Rejected, ct))
                    return Results.Problem("A return is already open on this sale.", statusCode: StatusCodes.Status409Conflict);
            }

            var (approver, denied) = await Supervisor.ApproveAsync(db, http, attempts, me.BranchId, req?.ManagerPin, ct);
            if (denied is not null) return denied;

            var now = DateTime.UtcNow;
            if (paid)
            {
                // Everything the payment did is undone: the stock back on the shelf, the points back where they were.
                await DeliveryReceiptEndpoints.RestoreStockAsync(db, order, ct);
                if (order.CustomerId is { } holder)
                {
                    var spent = -await db.PointsEntries.Where(e => e.OrderId == order.Id && e.Kind == PointsKind.Redeem).SumAsync(e => (int?)e.Points, ct) ?? 0;
                    var points = Points.OnReturn(order.PointsEarned, spent, 1m, refundToOriginal: true);
                    if (points != 0)
                        db.PointsEntries.Add(new PointsEntry
                        {
                            CustomerId = holder, OrderId = order.Id, Kind = PointsKind.Return, Points = points,
                            Note = "Void " + (order.InvoiceNo is { } n ? InvoiceNumber.Format(n) : order.Number), AssociateId = approver!.Id, CreatedAt = now,
                        });
                }
            }

            order.Status = OrderStatus.Cancelled;
            order.UpdatedAt = now;
            order.VoidReason = reason;
            order.VoidApprovedBy = approver!.Name;
            await BirNumbers.AssignAsync(db, order, "void", ct);
            AuditLog.Add(db, user, paid ? "InvoiceVoided" : "OrderVoided", "Order", order.Number, null,
                new { Invoice = order.InvoiceNo is { } inv ? InvoiceNumber.Format(inv) : null, order.VoidNo, order.Total, ApprovedBy = approver.Name,
                    Refunded = order.Payments.Sum(p => p.Amount), RefundedAs = string.Join(", ", order.Payments.Select(p => Payment.Label(p.Method, p.MethodName) + " " + p.Amount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture))) }, reason);
            await db.SaveChangesAsync(ct);

            signals.QueueChanged(order.BranchId, "voided");
            if (order.ForPicking) signals.StockroomChanged(order.BranchId, "voided");
            signals.OrderChanged(order.BranchId, order.AssociateId, order.Number);

            return Results.Ok(Mappers.OrderDetail(order));
        })
        .RequireRateLimiting("pin-login");
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// Resolves the signed-in associate and refuses anyone who is not counter staff.
    /// An associate cannot settle their own ticket — that is what the handoff is for.
    /// </summary>
    /// <summary>Whoever may work the counter: the Register or the Counter permission, unless a stricter one is named.</summary>
    static Task<(Associate? Me, IResult? Error)> CounterStaff(AppDb db, ClaimsPrincipal user, CancellationToken ct, params string[] anyOf) =>
        Authz.RequireAsync(db, user, ct, anyOf.Length > 0 ? anyOf : [Perm.CounterUse, Perm.RegisterUse]);

    static Task<Order?> Load(AppDb db, string number, CancellationToken ct) =>
        Load(db, o => o.Number == number, ct);

    static Task<Order?> Load(AppDb db, Expression<Func<Order, bool>> predicate, CancellationToken ct) =>
        db.Orders
            .Include(o => o.Lines).ThenInclude(l => l.Product)
            .Include(o => o.Customer)
            .Include(o => o.Associate)
            .Include(o => o.Branch)
            .Include(o => o.Payments).ThenInclude(p => p.ReceivedBy)
            .SingleOrDefaultAsync(predicate, ct);

    /// <summary>
    /// Takes the sold quantities off this branch's shelf. A sale that has already been paid
    /// for is completed even if the count is short, but the discrepancy is reported rather
    /// than hidden — a silent negative shelf is worse than a flagged one.
    /// </summary>
    internal static async Task<List<string>> AdjustStock(AppDb db, Order order, CancellationToken ct)
    {
        var warnings = new List<string>();

        var ids = order.Lines.Select(l => l.ProductId).Distinct().ToList();
        var rows = (await db.Inventory
            .Where(i => i.BranchId == order.BranchId && ids.Contains(i.ProductId))
            .ToListAsync(ct)).ToLookup(i => i.ProductId);

        // Grouped as the stock check groups them: per variant where the branch counts variants.
        var needed = order.Lines.Where(l => l.FuelDeliveryId is null)
            .GroupBy(l => (l.ProductId, Options: rows[l.ProductId].Any(r => r.Variant != "") ? l.Options : ""))
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.Options,
                Quantity = g.Sum(l => l.Quantity - l.BackorderQty), // units still waiting for stock are not on the shelf to take off
                Name = Catalogue.NameWith(
                    g.Select(l => l.Product?.Name).FirstOrDefault(n => n is not null) ?? $"Product {g.Key.ProductId}", g.Key.Options),
            })
            .ToList();

        foreach (var item in needed.Where(n => n.Quantity > 0))
        {
            var (stock, tracked, _) = Catalogue.StockRow(rows[item.ProductId], item.Options);

            if (!tracked)
            {
                warnings.Add($"{item.Name}: no shelf record at this branch — stock not adjusted.");
                continue;
            }
            if (stock is null)
            {
                warnings.Add($"{item.Name}: this variant has no shelf record at this branch — stock not adjusted.");
                continue;
            }

            var shortfall = Math.Max(0, item.Quantity - stock.Quantity);
            stock.Quantity = Math.Max(0, stock.Quantity - item.Quantity);

            if (shortfall > 0)
                warnings.Add($"{item.Name}: sold {item.Quantity}, {shortfall} short of the shelf count — stock set to 0.");
        }

        return warnings;
    }
}

public sealed record VoidRequest(string? ManagerPin, string? Reason);

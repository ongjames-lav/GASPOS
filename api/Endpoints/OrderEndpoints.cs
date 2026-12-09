using System.Linq.Expressions;
using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class OrderEndpoints
{
    /// <summary>
    /// States in which the floor associate may still change the cart. Tested as a set
    /// rather than a bitmask: Draft is 0, so any OR-ed mask would silently exclude it.
    /// </summary>
    static bool IsEditable(OrderStatus status) =>
        status is OrderStatus.Draft or OrderStatus.Held or OrderStatus.Quote;

    internal sealed record BuiltLines(List<OrderLine> Lines, IResult? Error);

    const int ReservationMinutes = 30;

    /// <summary><c>Options</c> is the variant that ran short, "" when stock is counted per product.</summary>
    internal sealed record StockShortfall(int ProductId, string Options, string ProductName, int Available);

    /// <summary>
    /// The card that put <paramref name="customer"/> on the sale: the one just tapped, if it really is theirs; else the one already
    /// recorded for the same customer; else none (the customer was picked by hand or changed).
    /// </summary>
    internal static string? CardMark(Customer? customer, string? tappedCard, int? previousCustomerId, string? previous)
    {
        if (customer is null) return null;
        if (!string.IsNullOrWhiteSpace(tappedCard) && customer.CardUid is { Length: > 0 } own && own == CustomerEndpoints.NormaliseCard(tappedCard))
            return own.Length > 4 ? own[^4..] : own;
        return previousCustomerId == customer.Id ? previous : null;
    }

    /// <summary>Pushes this order's hold on its current lines 30 minutes into the future.</summary>
    internal static void RefreshReservation(Order order) =>
        order.ReservationExpiresAt = DateTime.UtcNow.AddMinutes(ReservationMinutes);

    /// <summary>
    /// Which of <paramref name="lines"/> ask for more than this branch actually has free, once
    /// every other order's own unexpired hold is subtracted. <paramref name="excludeOrderId"/>
    /// is the order being edited, if any — its own existing hold must not compete with itself.
    /// </summary>
    internal static async Task<List<StockShortfall>> InsufficientStockAsync(
        AppDb db, int branchId, int? excludeOrderId, IEnumerable<OrderLine> lines, CancellationToken ct)
    {
        var lineList = lines.ToList();
        if (lineList.Count == 0) return [];

        var ids = lineList.Select(l => l.ProductId).Distinct().ToList();
        var rows = (await db.Inventory.AsNoTracking()
            .Where(i => i.BranchId == branchId && ids.Contains(i.ProductId))
            .ToListAsync(ct)).ToLookup(i => i.ProductId);

        var held = db.Orders.AsNoTracking()
            .Where(o => o.BranchId == branchId
                && o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled && !o.StockTaken
                && (o.ReservationExpiresAt == null || o.ReservationExpiresAt > DateTime.UtcNow));
        if (excludeOrderId is { } exclude)
            held = held.Where(o => o.Id != exclude);

        var reserved = await held
            .SelectMany(o => o.Lines)
            .Where(l => ids.Contains(l.ProductId))
            .Select(l => new { l.ProductId, l.Options, Quantity = l.Quantity - l.BackorderQty })
            .ToListAsync(ct);

        var names = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, ct);

        // A per-variant product is counted per option combination; any other per product.
        bool PerVariant(int productId) => rows[productId].Any(r => r.Variant != "");
        string Key(int productId, string options) => PerVariant(productId) ? options : "";

        var shortfalls = new List<StockShortfall>();
        foreach (var group in lineList.GroupBy(l => (l.ProductId, Options: Key(l.ProductId, l.Options))))
        {
            var (productId, options) = group.Key;
            var (row, tracked, _) = Catalogue.StockRow(rows[productId], options);
            // No shelf record at this branch means "not tracked here", not "zero stock" —
            // the same reading PosEndpoints.AdjustStock already gives it at settlement.
            if (!tracked) continue;

            var taken = reserved.Where(l => l.ProductId == productId && Key(productId, l.Options) == options).Sum(l => l.Quantity);
            var available = Math.Max(0, (row?.Quantity ?? 0) - taken);
            if (group.Sum(l => l.Quantity) > available)
                shortfalls.Add(new StockShortfall(productId, options,
                    Catalogue.NameWith(names.GetValueOrDefault(productId, $"Product {productId}"), options), available));
        }
        return shortfalls;
    }

    internal static IResult? ShortfallError(List<StockShortfall> shortfalls) =>
        shortfalls.Count == 0 ? null : Results.Problem(
            string.Join("; ", shortfalls.Select(s => $"{s.ProductName}: only {s.Available} left")),
            statusCode: StatusCodes.Status409Conflict);

    public static void MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/orders");
        group.RequireForWrites(Perm.OrdersCreate, Perm.RegisterUse);

        group.MapGet("", async (OrderStatus? status, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me)
                return Results.Unauthorized();

            var query = db.Orders
                .Include(o => o.Lines)
                .Include(o => o.Customer)
                .Include(o => o.Associate)
                .Where(o => o.AssociateId == me);

            if (status is { } only)
                query = query.Where(o => o.Status == only);

            var orders = await query
                .OrderByDescending(o => o.CreatedAt)
                .Take(100)
                .ToListAsync(ct);

            return Results.Ok(orders.Select(Mappers.OrderSummary).ToList());
        });

        group.MapGet("/{number}", async (string number, AppDb db, CancellationToken ct) =>
        {
            var order = await Load(db, o => o.Number == number, ct);
            return order is null ? Results.NotFound() : Results.Ok(Mappers.OrderDetail(order));
        });

        // Idempotent create: the offline outbox may replay this after a flaky send.
        group.MapPost("", async (CreateOrderRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me)
                return Results.Unauthorized();

            if (req.ClientRef is { } key)
            {
                var replay = await Load(db, o => o.ClientRef == key, ct);
                if (replay is not null)
                {
                    return replay.AssociateId == me
                        ? Results.Ok(Mappers.OrderDetail(replay))
                        : Results.Problem("That client reference belongs to another associate.",
                            statusCode: StatusCodes.Status409Conflict);
                }
            }

            var associate = await db.Associates.SingleAsync(a => a.Id == me, ct);

            Customer? customer = null;
            if (req.CustomerId is { } customerId)
            {
                customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == customerId, ct);
                if (customer is null)
                    return Results.Problem("Unknown customer.", statusCode: StatusCodes.Status400BadRequest);
            }

            var built = req.Lines is { Count: > 0 }
                ? await BuildLines(db, req.Lines, ct, associate.BranchId)
                : new BuiltLines([], null);

            if (built.Error is not null)
                return built.Error;

            if (await Backorders.GateAsync(db, associate.BranchId, excludeOrderId: null, built.Lines, ct) is { } shortfallError)
                return shortfallError;

            var sequence = await db.NextValueAsync("order", ct);
            var now = DateTime.UtcNow;

            var order = new Order
            {
                Number = $"TX-{sequence:D4}",
                Status = OrderStatus.Draft,
                ClientRef = req.ClientRef ?? Guid.NewGuid(),
                AssociateId = me,
                BranchId = associate.BranchId,
                CustomerId = customer?.Id,
                CardLast4 = CardMark(customer, req.CardUid, null, null),
                Fulfillment = req.Fulfillment ?? Fulfillment.TakeHome,
                CreatedAt = now,
                UpdatedAt = now,
            };

            foreach (var line in built.Lines)
                order.Lines.Add(line);

            await Promotions.PriceOrderAsync(db, order, customer, ct);
            RefreshReservation(order);

            db.Orders.Add(order);
            await db.SaveChangesAsync(ct);

            var created = await Load(db, o => o.Id == order.Id, ct);
            return Results.Created($"/api/orders/{order.Number}", Mappers.OrderDetail(created!));
        });

        // Claims (or, with no code, removes) a statutory discount. Its own call so the cart PUT never has to carry it:
        // the floor edits a draft it owns, the counter a ticket waiting to be paid at its branch.
        group.MapPut("/{number}/special", async (string number, SpecialDiscountRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me)
                return Results.Unauthorized();
            var order = await Load(db, o => o.Number == number, ct);
            if (order is null)
                return Results.NotFound();
            var mine = order.AssociateId == me && IsEditable(order.Status);
            var counter = order.Status == OrderStatus.SentToCashier
                && await Authz.HasAnyAsync(db, (await db.Associates.AsNoTracking().SingleAsync(a => a.Id == me, ct)).RoleId, [Perm.CounterUse, Perm.RegisterUse], ct)
                && user.FindFirstValue("branchId") == order.BranchId.ToString();
            if (!mine && !counter)
                return Results.Problem("This order cannot take a discount here.", statusCode: StatusCodes.Status409Conflict);
            if (order.Payments.Count > 0)
                return Results.Problem("Money has already been taken on this order.", statusCode: StatusCodes.Status409Conflict);

            if (string.IsNullOrWhiteSpace(req.Code))
            {
                order.SpecialCode = order.SpecialName = order.HolderName = order.HolderIdNumber = order.HolderTin = null;
                order.SpecialPercent = 0m;
                order.SpecialVatExempt = false;
            }
            else
            {
                var type = await db.SpecialDiscounts.AsNoTracking().SingleOrDefaultAsync(d => d.Code == req.Code.Trim() && d.IsActive, ct);
                if (type is null)
                    return Results.Problem("Unknown discount.", statusCode: StatusCodes.Status400BadRequest);
                var name = req.HolderName?.Trim() ?? "";
                var id = req.HolderIdNumber?.Trim() ?? "";
                var tin = req.HolderTin?.Trim() ?? "";
                if (name.Length is 0 or > 120 || id.Length is 0 or > 60 || tin.Length > 30)
                    return Results.Problem("Enter the holder's name and ID number (TIN is optional).", statusCode: StatusCodes.Status400BadRequest);

                (order.SpecialCode, order.SpecialName, order.SpecialPercent, order.SpecialVatExempt) = (type.Code, type.Name, type.Percent, type.VatExempt);
                (order.HolderName, order.HolderIdNumber, order.HolderTin) = (name, id, tin == "" ? null : tin);
            }

            await Promotions.PriceOrderAsync(db, order, order.Customer, ct);
            AuditLog.Add(db, user, req.Code is null ? "SpecialDiscountRemoved" : "SpecialDiscountClaimed", "Order", order.Number, null,
                new { order.SpecialCode, order.HolderName, order.HolderIdNumber, order.SpecialDiscount });
            order.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            var saved = await Load(db, o => o.Id == order.Id, ct);
            return Results.Ok(Mappers.OrderDetail(saved!));
        });

        // Whole-cart replace. One endpoint covers add, remove, re-quantify and re-option;
        // the server recomputes every money figure from the catalogue.
        group.MapPut("/{number}", async (string number, UpdateCartRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me)
                return Results.Unauthorized();

            var order = await Load(db, o => o.Number == number, ct);
            if (order is null)
                return Results.NotFound();
            if (order.AssociateId != me)
                return Results.Forbid();
            if (!IsEditable(order.Status) || order.Payments.Count > 0)
                return Results.Problem("This order is no longer editable.", statusCode: StatusCodes.Status409Conflict);

            Customer? customer = null;
            if (req.CustomerId is { } customerId)
            {
                customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == customerId, ct);
                if (customer is null)
                    return Results.Problem("Unknown customer.", statusCode: StatusCodes.Status400BadRequest);
            }

            // An absent CustomerId means walk-in, which is how a PUT reads.
            order.CardLast4 = CardMark(customer, req.CardUid, order.CustomerId, order.CardLast4);
            order.CustomerId = customer?.Id;

            if (req.Fulfillment is { } fulfillment)
                order.Fulfillment = fulfillment;

            if (req.Lines is not null)
            {
                var built = await BuildLines(db, req.Lines, ct, order.BranchId);
                if (built.Error is not null)
                    return built.Error;

                if (await Backorders.GateAsync(db, order.BranchId, excludeOrderId: order.Id, built.Lines, ct) is { } shortfallError)
                    return shortfallError;

                db.OrderLines.RemoveRange(order.Lines);
                order.Lines.Clear();
                foreach (var line in built.Lines)
                    order.Lines.Add(line);
            }

            // Absent means no coupon, the same as CustomerId: the cart is replaced whole.
            order.CouponCode = string.IsNullOrWhiteSpace(req.CouponCode) ? null : req.CouponCode.Trim().ToUpperInvariant();
            if (await Promotions.PriceOrderAsync(db, order, customer, ct) is { } couponProblem)
                return Results.Problem(couponProblem, statusCode: StatusCodes.Status400BadRequest);
            RefreshReservation(order);
            order.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            var saved = await Load(db, o => o.Id == order.Id, ct);
            return Results.Ok(Mappers.OrderDetail(saved!));
        });

        // The floor's own stream: no queue, just the orders this associate is holding, so a
        // tablet left open on a confirmation screen sees the counter settle it.
        group.MapGet("/stream", async (
            AppDb db, ClaimsPrincipal user, QueueSignals signals, HttpContext http, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me)
                return Results.Unauthorized();

            var associate = await db.Associates.AsNoTracking().SingleOrDefaultAsync(a => a.Id == me, ct);
            if (associate is null)
                return Results.Unauthorized();

            var subscription = signals.Subscribe(associate.BranchId, associate.Id, counter: false);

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

        group.MapPost("/{number}/send", async (
            string number, AppDb db, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me)
                return Results.Unauthorized();

            var order = await Load(db, o => o.Number == number, ct);
            if (order is null)
                return Results.NotFound();
            if (order.AssociateId != me)
                return Results.Forbid();

            // Replaying a dispatch must not create a second ticket: the outbox retries blindly.
            if (order.Status == OrderStatus.SentToCashier)
                return Results.Ok(Mappers.OrderDetail(order));

            if (!IsEditable(order.Status))
                return Results.Problem("This order cannot be sent in its current state.", statusCode: StatusCodes.Status409Conflict);

            if (order.Lines.Count == 0)
                return Results.Problem("Add at least one fixture before sending.", statusCode: StatusCodes.Status400BadRequest);

            if (await Backorders.GateAsync(db, order.BranchId, excludeOrderId: order.Id, order.Lines.ToList(), ct) is { } shortfallError)
                return shortfallError;

            // While the stock room is switched on, every order sent to the counter is for it to prepare, paid or not.
            if ((await BusinessSettings.Load(db, ct)).StockroomEnabled) order.ForPicking = true;

            order.Status = OrderStatus.SentToCashier;
            order.SentAt = DateTime.UtcNow;
            order.UpdatedAt = order.SentAt.Value;
            RefreshReservation(order);

            await db.SaveChangesAsync(ct);

            // The counter hears about it now, not on its next poll.
            signals.QueueChanged(order.BranchId, "dispatched");
            if (order.ForPicking) signals.StockroomChanged(order.BranchId, "dispatched");
            signals.OrderChanged(order.BranchId, order.AssociateId, order.Number);

            var sent = await Load(db, o => o.Id == order.Id, ct);
            return Results.Ok(Mappers.OrderDetail(sent!));
        });

        group.MapPost("/{number}/hold", async (string number, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (order, error) = await LoadEditable(db, number, user,
                [OrderStatus.Draft, OrderStatus.Quote], ct);
            if (error is not null) return error;
            if (order!.Lines.Count == 0)
                return Results.Problem("Add at least one fixture before holding an order.", statusCode: StatusCodes.Status400BadRequest);

            order.Status = OrderStatus.Held;
            order.UpdatedAt = DateTime.UtcNow;
            RefreshReservation(order);
            await db.SaveChangesAsync(ct);
            return Results.Ok(Mappers.OrderDetail(order));
        });

        group.MapPost("/{number}/quote", async (string number, QuoteRequest? req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!(await BusinessSettings.Load(db, ct)).QuotesEnabled)
                return Results.NotFound();
            var (order, error) = await LoadEditable(db, number, user,
                [OrderStatus.Draft, OrderStatus.Held], ct);
            if (error is not null) return error;
            if (order!.Lines.Count == 0)
                return Results.Problem("Add at least one fixture before quoting.", statusCode: StatusCodes.Status400BadRequest);

            var days = req?.ValidDays ?? 14;
            if (days is < 1 or > 120)
                return Results.Problem("Quote validity must be between 1 and 120 days.", statusCode: StatusCodes.Status400BadRequest);

            order.Status = OrderStatus.Quote;
            order.ValidUntil = DateTime.UtcNow.AddDays(days);
            order.UpdatedAt = DateTime.UtcNow;
            RefreshReservation(order);
            await db.SaveChangesAsync(ct);
            return Results.Ok(Mappers.OrderDetail(order));
        });

        group.MapPost("/{number}/cancel", async (
            string number, AppDb db, QueueSignals signals, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (order, error) = await LoadEditable(db, number, user,
                [OrderStatus.Draft, OrderStatus.Held, OrderStatus.Quote], ct);
            if (error is not null) return error;

            order!.Status = OrderStatus.Cancelled;
            order.UpdatedAt = DateTime.UtcNow;
            await BirNumbers.AssignAsync(db, order, "cancel", ct);
            await db.SaveChangesAsync(ct);

            signals.QueueChanged(order.BranchId, "cancelled");
            signals.OrderChanged(order.BranchId, order.AssociateId, order.Number);

            return Results.Ok(Mappers.OrderDetail(order));
        });

        group.MapPost("/{number}/duplicate", async (string number, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me)
                return Results.Unauthorized();

            var source = await Load(db, o => o.Number == number, ct);
            if (source is null)
                return Results.NotFound();
            if (source.AssociateId != me)
                return Results.Forbid();

            var sequence = await db.NextValueAsync("order", ct);
            var now = DateTime.UtcNow;

            var copy = new Order
            {
                Number = $"TX-{sequence:D4}",
                Status = OrderStatus.Draft,
                ClientRef = Guid.NewGuid(),
                AssociateId = me,
                BranchId = source.BranchId,
                CustomerId = source.CustomerId,
                Fulfillment = source.Fulfillment,
                CreatedAt = now,
                UpdatedAt = now,
            };

            foreach (var line in source.Lines)
            {
                copy.Lines.Add(new OrderLine
                {
                    ProductId = line.ProductId,
                    Quantity = line.Quantity,
                    UnitPrice = line.UnitPrice,
                    TaxRate = line.TaxRate,
                    ZeroRated = line.ZeroRated,
                    Options = line.Options,
                });
            }

            if (await Backorders.GateAsync(db, copy.BranchId, excludeOrderId: null, copy.Lines.ToList(), ct) is { } shortfallError)
                return shortfallError;

            // Promotions are worked out afresh: a deal on the source that has since ended does not come along.
            await Promotions.PriceOrderAsync(db, copy, source.Customer, ct);
            RefreshReservation(copy);

            db.Orders.Add(copy);
            await db.SaveChangesAsync(ct);

            var created = await Load(db, o => o.Id == copy.Id, ct);
            return Results.Created($"/api/orders/{copy.Number}", Mappers.OrderDetail(created!));
        });
    }

    // ------------------------------------------------------------------ helpers

    internal static Task<Order?> Load(AppDb db, Expression<Func<Order, bool>> predicate, CancellationToken ct) =>
        db.Orders
            .Include(o => o.Lines).ThenInclude(l => l.Product)
            .Include(o => o.Customer)
            .Include(o => o.Associate)
            .Include(o => o.Branch)
            .Include(o => o.Payments).ThenInclude(p => p.ReceivedBy)
            .SingleOrDefaultAsync(predicate, ct);

    /// <summary>Loads an order the caller owns and that is still in one of <paramref name="allowed"/>.</summary>
    static async Task<(Order? Order, IResult? Error)> LoadEditable(
        AppDb db, string number, ClaimsPrincipal user, OrderStatus[] allowed, CancellationToken ct)
    {
        if (user.AssociateId() is not { } me)
            return (null, Results.Unauthorized());

        var order = await Load(db, o => o.Number == number, ct);
        if (order is null)
            return (null, Results.NotFound());
        if (order.AssociateId != me)
            return (null, Results.Forbid());
        // A direct sale that has taken money is finished at the till, not changed here.
        if (!allowed.Contains(order.Status) || order.Payments.Count > 0)
            return (null, Results.Problem("This order cannot change in its current state.",
                statusCode: StatusCodes.Status409Conflict));

        return (order, null);
    }

    /// <summary>
    /// Turns submitted cart lines into priced entities. Prices always come from the
    /// catalogue, and option labels are checked against what the fixture actually offers.
    /// Lines for the same fixture and options are merged into one.
    /// </summary>
    internal static async Task<BuiltLines> BuildLines(AppDb db, IReadOnlyList<CartLineInput> input, CancellationToken ct, int? branchId = null)
    {
        if (input.Any(l => l.Quantity < 1))
            return new BuiltLines([], Results.Problem("Line quantity must be at least 1.",
                statusCode: StatusCodes.Status400BadRequest));

        var ids = input.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking()
            .Include(p => p.Options)
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        var unknown = ids.Where(id => !products.ContainsKey(id)).ToList();
        if (unknown.Count > 0)
            return new BuiltLines([], Results.Problem(
                $"Unknown product id(s): {string.Join(", ", unknown)}.",
                statusCode: StatusCodes.Status400BadRequest));

        // HQ's price for this branch, when the business uses branch pricing; the products are not tracked, so this is display-safe.
        if (branchId is { } priceBranch)
            await BranchPricing.ApplyAsync(db, priceBranch, [.. products.Values], ct);

        if (products.Values.FirstOrDefault(p => !p.IsActive && !p.FuelOnly) is { } retired)
            return new BuiltLines([], Results.Problem($"{retired.Name} is no longer sold.", statusCode: StatusCodes.Status400BadRequest));

        // Each line keeps the rate it was sold at: the product's class, or the business default.
        var settings = await BusinessSettings.Load(db, ct);
        var rates = await db.TaxClasses.AsNoTracking().ToDictionaryAsync(t => t.Id, t => (t.Rate, t.ZeroRated), ct);
        (decimal Rate, bool ZeroRated) RateFor(Product p) =>
            !settings.VatRegistered ? (0m, false)
            : p.TaxClassId is { } id && rates.TryGetValue(id, out var own) ? own
            : settings.DefaultTaxClassId is { } d && rates.TryGetValue(d, out var fallback) ? fallback
            : (0m, false);

        var lines = new List<OrderLine>();

        foreach (var inputLine in input)
        {
            var product = products[inputLine.ProductId];

            if (!product.FuelOnly && !settings.MerchandiseEnabled)
                return new BuiltLines([], Results.Problem("Merchandise checkout is switched off in Maintenance.", statusCode: 409));
            if (product.FuelOnly || inputLine.FuelDeliveryId is not null)
            {
                var delivery = product.FuelOnly && branchId is { } branch && inputLine.FuelDeliveryId is { } deliveryId
                    ? await db.FuelDeliveries.AsNoTracking().SingleOrDefaultAsync(
                        x => x.Id == deliveryId && x.BranchId == branch && x.ProductId == product.Id
                            && x.OrderId == null && !x.RequiresReview, ct)
                    : null;
                if (delivery is null || inputLine.Quantity != 1 || lines.Any(x => x.FuelDeliveryId == delivery.Id))
                    return new BuiltLines([], Results.Problem("Choose an unpaid fuel delivery once per sale.", statusCode: 409));
                if (delivery.TaxRate > 0 && !settings.PricesIncludeTax)
                    return new BuiltLines([], Results.Problem("Set prices to tax-inclusive before settling this metered delivery.", statusCode: 409));
                lines.Add(new OrderLine
                {
                    ProductId = product.Id, Quantity = 1, UnitCode = "L", UnitPrice = delivery.Total,
                    FuelDeliveryId = delivery.Id, FuelName = delivery.GradeName, FuelPositionLabel = delivery.PositionLabel,
                    FuelLiters = delivery.Liters, FuelPricePerLiter = delivery.PricePerLiter,
                    TaxRate = delivery.TaxRate, ZeroRated = delivery.ZeroRated,
                });
                continue;
            }
            var (options, error) = Catalogue.Resolve(product, Catalogue.Choice(inputLine));
            if (error is not null)
                return new BuiltLines([], Results.Problem(error, statusCode: StatusCodes.Status400BadRequest));

            var (taxRate, zeroRated) = RateFor(product);
            lines.Add(new OrderLine
            {
                ProductId = product.Id,
                Quantity = inputLine.Quantity,
                UnitCode = product.Unit.ToUpperInvariant(),
                UnitPrice = product.Price,
                TaxRate = taxRate,
                ZeroRated = zeroRated,
                Options = options,
            });
        }

        // Two rows for the same fixture and options are one row with the quantities summed.
        var merged = lines
            .GroupBy(l => new { l.ProductId, l.Options, l.FuelDeliveryId })
            .Select(g =>
            {
                var line = g.First();
                line.Quantity = g.Sum(x => x.Quantity);
                return line;
            })
            .ToList();

        return new BuiltLines(merged, null);

    }

    /// <summary>Single source of truth for order money; the client never sends a total.</summary>
    internal static void Recalculate(Order order, Customer? customer, bool pricesIncludeTax)
    {
        order.Advance = order.Lines.Any(l => l.BackorderQty > 0);
        order.TradeDiscountPercent = customer?.TradeDiscountPercent ?? 0m;

        var lines = order.Lines.Select(l => new PricedLine(l.Quantity, l.UnitPrice, l.TaxRate, l.PromoDiscount)).ToList();
        var totals = Pricing.Calculate(lines, order.TradeDiscountPercent, pricesIncludeTax);
        order.SpecialDiscount = 0m;
        order.VatAdjustment = 0m;

        if (order.SpecialCode is not null && lines.Count > 0)
        {
            var special = Pricing.CalculateSpecial(lines, order.SpecialPercent, order.SpecialVatExempt, pricesIncludeTax);
            // The holder gets the statutory discount or the other deals, whichever costs them less; never both.
            if (special.Total < totals.Total)
            {
                totals = special;
                order.TradeDiscountPercent = 0m;
                foreach (var line in order.Lines) line.PromoDiscount = 0m;
                order.Promotions.Clear();
                order.SpecialDiscount = special.Discount;
                order.VatAdjustment = special.VatAdjustment;
            }
        }

        order.Subtotal = totals.Subtotal;
        order.Discount = totals.Discount;
        order.PromoDiscount = totals.PromoDiscount;
        order.Tax = totals.Tax;
        order.Total = totals.Total;
    }
}

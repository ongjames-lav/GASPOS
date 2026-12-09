using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class WishlistEndpoints
{
    public static void MapWishlistEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/wishlists");

        // Client mode saves too, so this one is open to the showroom policy.
        group.MapPost("", async (SaveWishlistRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!(await BusinessSettings.Load(db, ct)).ShowroomEnabled)
                return Results.NotFound();
            if (!int.TryParse(user.FindFirstValue("branchId"), out var branchId))
                return Results.Unauthorized();

            var existing = await Query(db).SingleOrDefaultAsync(w => w.ClientRef == req.ClientRef, ct);
            if (existing is not null)
                return existing.BranchId == branchId
                    ? Results.Ok(Mappers.Wishlist(existing))
                    : Results.Problem("That client reference is already used.", statusCode: StatusCodes.Status409Conflict);

            if (req.Lines is not { Count: > 0 })
                return Results.Problem("Add at least one fixture to the wishlist.", statusCode: StatusCodes.Status400BadRequest);

            string? mobile = null;
            if (!string.IsNullOrWhiteSpace(req.Mobile))
            {
                if (!req.Consent)
                    return Results.Problem("Consent is required to keep a mobile number.", statusCode: StatusCodes.Status400BadRequest);
                mobile = Mobile.Normalise(req.Mobile);
                if (mobile is null)
                    return Results.Problem("Enter a valid mobile number.", statusCode: StatusCodes.Status400BadRequest);
            }

            var built = await OrderEndpoints.BuildLines(db, req.Lines, ct, branchId);
            if (built.Error is not null)
                return built.Error;

            var now = DateTime.UtcNow;
            var wishlist = new Wishlist
            {
                ClientRef = req.ClientRef,
                BranchId = branchId,
                CreatedAt = now,
                ExpiresAt = now.AddDays(30),
                Mobile = mobile,
                ConsentAt = mobile is null ? null : now,
            };
            // Options and quantities only; prices are looked up again at claim.
            foreach (var l in built.Lines)
                wishlist.Lines.Add(new WishlistLine
                {
                    ProductId = l.ProductId, Options = l.Options, Quantity = l.Quantity,
                });

            db.Wishlists.Add(wishlist);
            await db.SaveChangesAsync(ct);

            var saved = await Query(db).SingleAsync(w => w.Id == wishlist.Id, ct);
            return Results.Created($"/api/wishlists/{saved.Id}", Mappers.Wishlist(saved));
        })
        .RequireAuthorization(Session.ShowroomPolicy);

        group.MapGet("", async (bool? unclaimed, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!int.TryParse(user.FindFirstValue("branchId"), out var branchId))
                return Results.Unauthorized();

            var now = DateTime.UtcNow;
            var query = Query(db).Where(w => w.BranchId == branchId);
            if (unclaimed == true)
                query = query.Where(w => w.ClaimedAt == null && w.ExpiresAt > now);

            var list = await query.OrderByDescending(w => w.CreatedAt).Take(200).ToListAsync(ct);
            return Results.Ok(list.Select(Mappers.Wishlist).ToList());
        });

        group.MapPost("/{id:int}/claim", async (
            int id, ClaimWishlistRequest? req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me || !int.TryParse(user.FindFirstValue("branchId"), out var branchId))
                return Results.Unauthorized();

            Customer? customer = null;
            if (req?.CustomerId is { } customerId)
            {
                customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == customerId, ct);
                if (customer is null)
                    return Results.Problem("Unknown customer.", statusCode: StatusCodes.Status400BadRequest);
            }

            // The atomic claim: of two racing associates exactly one updates a row.
            var now = DateTime.UtcNow;
            var customerRef = customer?.Id;
            var claimed = await db.Wishlists
                .Where(w => w.Id == id && w.ClaimedAt == null && w.ExpiresAt > now && w.BranchId == branchId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(w => w.ClaimedAt, (DateTime?)now)
                    .SetProperty(w => w.ClaimedById, (int?)me)
                    .SetProperty(w => w.ClaimedByCustomerId, customerRef), ct);

            if (claimed == 0)
            {
                var other = await db.Wishlists.AsNoTracking().Include(w => w.Order)
                    .SingleOrDefaultAsync(w => w.Id == id && w.BranchId == branchId, ct);
                return other is null
                    ? Results.NotFound()
                    : Results.Json(new
                    {
                        detail = other.ClaimedAt is null ? "This wishlist has expired." : "This wishlist was already claimed.",
                        orderNumber = other.Order?.Number,
                    }, statusCode: StatusCodes.Status409Conflict);
            }

            try
            {
                var wishlist = await db.Wishlists.Include(w => w.Lines).ThenInclude(l => l.Product!.Options)
                    .SingleAsync(w => w.Id == id, ct);

                var skipped = new List<string>();
                var inputs = new List<CartLineInput>();
                foreach (var l in wishlist.Lines)
                {
                    var p = l.Product;
                    var choice = Catalogue.ChoiceOf(l.Options);
                    if (p is null || !p.IsActive || Catalogue.Resolve(p, choice).Error is not null)
                        skipped.Add($"{(p is null ? $"Product #{l.ProductId}" : p.Name)}: no longer in the catalogue");
                    else
                        inputs.Add(new CartLineInput(l.ProductId, l.Quantity, choice));
                }

                var built = inputs.Count > 0
                    ? await OrderEndpoints.BuildLines(db, inputs, ct, branchId)
                    : new OrderEndpoints.BuiltLines([], null);
                if (built.Error is not null)
                    throw new InvalidOperationException("Wishlist lines could not be priced.");

                var associate = await db.Associates.SingleAsync(a => a.Id == me, ct);
                var sequence = await db.NextValueAsync("order", ct);
                var order = new Order
                {
                    Number = $"PH-{sequence:D4}",
                    Status = OrderStatus.Draft,
                    ClientRef = Guid.NewGuid(),
                    AssociateId = me,
                    BranchId = associate.BranchId,
                    CustomerId = customer?.Id,
                    Fulfillment = Fulfillment.TakeHome,
                    CreatedAt = now,
                    UpdatedAt = now,
                };
                var shortfalls = await OrderEndpoints.InsufficientStockAsync(db, associate.BranchId, excludeOrderId: null, built.Lines, ct);
                // With advance orders on, a short line is kept and put on back-order instead of being left off.
                if ((await BusinessSettings.Load(db, ct)).AdvanceOrdersEnabled)
                {
                    Backorders.Mark(built.Lines, shortfalls.Select(s => (s.ProductId, s.Options, s.Available)).ToList());
                    shortfalls = [];
                }
                bool IsShort(OrderLine l) => shortfalls.Any(s => s.ProductId == l.ProductId && (s.Options == "" || s.Options == l.Options));
                foreach (var s in shortfalls)
                    skipped.Add(s.Available == 0
                        ? $"{s.ProductName}: out of stock"
                        : $"{s.ProductName}: only {s.Available} left");

                foreach (var line in built.Lines.Where(l => !IsShort(l)))
                    order.Lines.Add(line);

                await Promotions.PriceOrderAsync(db, order, customer, ct);
                OrderEndpoints.RefreshReservation(order);
                db.Orders.Add(order);
                wishlist.Order = order;
                await db.SaveChangesAsync(ct);

                var created = await OrderEndpoints.Load(db, o => o.Id == order.Id, ct);
                return Results.Created($"/api/orders/{order.Number}",
                    new ClaimResultDto(Mappers.OrderDetail(created!), skipped));
            }
            catch
            {
                // Compensate so the wishlist can be claimed again.
                db.ChangeTracker.Clear();
                await db.Wishlists.Where(w => w.Id == id)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(w => w.ClaimedAt, (DateTime?)null)
                        .SetProperty(w => w.ClaimedById, (int?)null)
                        .SetProperty(w => w.ClaimedByCustomerId, (int?)null), CancellationToken.None);
                throw;
            }
        });
    }

    static IQueryable<Wishlist> Query(AppDb db) =>
        db.Wishlists.Include(w => w.Lines).ThenInclude(l => l.Product).Include(w => w.Order);
}

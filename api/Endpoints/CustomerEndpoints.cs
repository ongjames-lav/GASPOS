using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class CustomerEndpoints
{
    public static void MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/customers");
        group.RequireForWrites(Perm.CustomersUse);

        group.MapGet("", async (int? groupId, string? q, AppDb db, CancellationToken ct) =>
        {
            var query = db.Customers.AsNoTracking().AsQueryable();

            if (groupId is { } onlyGroup)
                query = query.Where(c => c.GroupId == onlyGroup);

            if (!string.IsNullOrWhiteSpace(q))
            {
                // Name, company, mobile and TIN are what the floor actually searches by.
                var term = q.Trim();
                var card = NormaliseCard(term);
                var digits = term.Replace(" ", "").Replace("-", "");
                query = query.Where(c => c.Name.Contains(term)
                                      || c.Company.Contains(term)
                                      || c.Mobile.Contains(term)
                                      || (digits != "" && c.Mobile.Replace(" ", "").Replace("-", "").Contains(digits))
                                      || c.Tin.Contains(term)
                                      || (c.CustomerCode != null && c.CustomerCode.Contains(term))
                                      || c.CardUid == card);
            }

            // The order figures are summed in SQL, so no customer's order history is loaded to list them.
            // shortcut: the first 200 by name; the screen searches beyond that. Page it if staff browse past 200.
            return Results.Ok(await query.OrderBy(c => c.Name).Take(200)
                .Select(c => new CustomerSummaryDto(c.Id, c.Name, c.GroupId, c.Group != null ? c.Group.Name : "", c.Company, c.Mobile, c.Email,
                    c.TradeDiscountPercent,
                    c.Orders.Count(o => o.Status == OrderStatus.Completed),
                    c.Orders.Count(o => o.Status == OrderStatus.Quote),
                    c.Orders.Where(o => o.Status == OrderStatus.Completed || o.Status == OrderStatus.SentToCashier).Sum(o => (decimal?)o.Total) ?? 0m,
                    c.Orders.Where(o => o.Status == OrderStatus.Completed || o.Status == OrderStatus.SentToCashier).Max(o => (DateTime?)o.CreatedAt),
                    c.ConsentAt, c.CustomerCode))
                .ToListAsync(ct));
        });

        group.MapGet("/{id:int}", async (int id, AppDb db, CancellationToken ct) =>
        {
            var customer = await db.Customers
                // Walking back up to Order.Customer is not allowed once the include tree
                // has descended: EF fixes the customer up from this query's own root anyway.
                .Include(c => c.Orders).ThenInclude(o => o.Lines)
                .Include(c => c.Orders).ThenInclude(o => o.Associate)
                .SingleOrDefaultAsync(c => c.Id == id, ct);

            if (customer is null)
                return Results.NotFound();

            var wishlists = await db.Wishlists.AsNoTracking()
                .Include(w => w.Lines).ThenInclude(l => l.Product)
                .Include(w => w.Order)
                .Where(w => w.ClaimedByCustomerId == id)
                .OrderByDescending(w => w.CreatedAt)
                .ToListAsync(ct);

            return Results.Ok(Mappers.CustomerDetail(customer, wishlists.Select(Mappers.Wishlist).ToList()));
        });

        // A tap on the till's card reader: the card's customer, to attach to the sale.
        group.MapGet("/by-card/{uid}", async (string uid, AppDb db, CancellationToken ct) =>
        {
            var card = NormaliseCard(uid);
            var customer = await db.Customers.AsNoTracking().Where(c => c.CardUid == card)
                .Select(c => new { c.Id, c.Name }).SingleOrDefaultAsync(ct);
            return customer is null ? Results.NotFound() : Results.Ok(customer);
        });

        // Gives a customer a card, replaces a lost one, or (blank) removes it.
        group.MapPut("/{id:int}/card", async (int id, CustomerCardRequest req, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            var customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == id, ct);
            if (customer is null) return Results.NotFound();

            var card = string.IsNullOrWhiteSpace(req.CardUid) ? null : NormaliseCard(req.CardUid);
            if (card is not null && (card.Length is < 4 or > 64 || !card.All(char.IsAsciiLetterOrDigit)))
                return Results.Problem("That is not a card number (4-64 letters and digits).", statusCode: StatusCodes.Status400BadRequest);
            if (card is not null && await db.Customers.Where(c => c.CardUid == card && c.Id != id).Select(c => c.Name).FirstOrDefaultAsync(ct) is { } owner)
                return Results.Problem($"That card belongs to {owner}. Remove it there first.", statusCode: StatusCodes.Status409Conflict);

            var old = customer.CardUid;
            customer.CardUid = card;
            AuditLog.Add(db, user, card is null ? "CustomerCardRemoved" : "CustomerCardAssigned", "Customer", id.ToString(),
                new { cardUid = old }, new { cardUid = card });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { customer.Id, customer.CardUid });
        });

        group.MapPost("", async (CreateCustomerRequest req, HttpContext http, AppDb db, CancellationToken ct) =>
        {
            var customer = new Customer { CreatedAt = DateTime.UtcNow };
            var error = await Apply(db, customer, req.Name, req.GroupId, req.Company, req.Mobile, req.Email, req.Address,
                req.Tin, req.TradeDiscountPercent, req.Notes, req.Consent, await Authz.HasAsync(db, http.User, Perm.DiscountsAny, ct), ct);
            if (error is not null) return error;

            // The business-wide code: this branch's code and its own running number, taken before the row is saved.
            var branchId = int.Parse(http.User.FindFirstValue("branchId")!);
            var branchCode = await db.Branches.AsNoTracking().Where(b => b.Id == branchId).Select(b => b.Code).SingleAsync(ct);
            customer.CustomerCode = $"{branchCode}-{await db.NextValueAsync($"customer-code:{branchId}", ct):D5}";

            db.Customers.Add(customer);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/customers/{customer.Id}", Mappers.CustomerSummary(customer));
        });

        group.MapPut("/{id:int}", async (int id, UpdateCustomerRequest req, HttpContext http, AppDb db, CancellationToken ct) =>
        {
            var customer = await db.Customers.Include(c => c.Orders).SingleOrDefaultAsync(c => c.Id == id, ct);
            if (customer is null) return Results.NotFound();

            var error = await Apply(db, customer, req.Name, req.GroupId, req.Company, req.Mobile, req.Email, req.Address,
                req.Tin, req.TradeDiscountPercent, req.Notes, req.Consent, await Authz.HasAsync(db, http.User, Perm.DiscountsAny, ct), ct);
            if (error is not null) return error;

            await db.SaveChangesAsync(ct);
            return Results.Ok(Mappers.CustomerSummary(customer));
        });
    }

    public static void MapCustomerGroupEndpoints(this IEndpointRouteBuilder app)
    {
        var groups = app.MapGroup("/api/customer-groups").ManagedByHeadOffice();

        groups.MapGet("", async (AppDb db, CancellationToken ct) =>
            Results.Ok(await db.CustomerGroups.AsNoTracking().OrderBy(g => g.Sort).ThenBy(g => g.Name)
                .Select(g => new CustomerGroupDto(g.Id, g.Name, g.DefaultDiscountPercent, g.Sort)).ToListAsync(ct)));

        groups.MapPost("", async (CustomerGroupRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.SettingsManage);
            if (error is not null) return error;
            if (InvalidGroup(req) is { } problem) return problem;

            var g = new CustomerGroup { Name = req.Name.Trim(), DefaultDiscountPercent = req.DefaultDiscountPercent, Sort = req.Sort };
            db.CustomerGroups.Add(g);
            AuditLog.Add(db, user, "CustomerGroupCreated", "CustomerGroup", null, null, req);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/customer-groups/{g.Id}", new CustomerGroupDto(g.Id, g.Name, g.DefaultDiscountPercent, g.Sort));
        });

        groups.MapPut("/{id:int}", async (int id, CustomerGroupRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.SettingsManage);
            if (error is not null) return error;
            if (InvalidGroup(req) is { } problem) return problem;

            var g = await db.CustomerGroups.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (g is null) return Results.NotFound();

            var old = new CustomerGroupDto(g.Id, g.Name, g.DefaultDiscountPercent, g.Sort);
            g.Name = req.Name.Trim();
            g.DefaultDiscountPercent = req.DefaultDiscountPercent;
            g.Sort = req.Sort;
            AuditLog.Add(db, user, "CustomerGroupUpdated", "CustomerGroup", id.ToString(), old, req);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new CustomerGroupDto(g.Id, g.Name, g.DefaultDiscountPercent, g.Sort));
        });
    }

    /// <summary>
    /// Readers differ: a phone's NFC gives "04:a1:b2", a USB reader "04A1B2" or "04 A1 B2". A card is stored and looked
    /// up without separators, upper case, so the same card matches on both (USB readers must be set to hex output).
    /// </summary>
    internal static string NormaliseCard(string uid) =>
        new string(uid.Where(ch => ch is not (':' or '-' or ' ')).ToArray()).Trim().ToUpperInvariant();

    static IResult? InvalidGroup(CustomerGroupRequest req) =>
        string.IsNullOrWhiteSpace(req.Name)
            ? Results.Problem("A customer group needs a name.", statusCode: StatusCodes.Status400BadRequest)
            : req.DefaultDiscountPercent is < 0m or > Pricing.MaxTradeDiscountPercent
                ? Results.Problem("Default discount must be between 0 and 100.", statusCode: StatusCodes.Status400BadRequest)
                : null;

    /// <summary>Validates and copies the editable fields onto the customer; returns an error result or null.</summary>
    static async Task<IResult?> Apply(AppDb db, Customer c, string name, int groupId, string? company, string? mobile,
        string? email, string? address, string? tin, decimal? tier, string? notes, bool? consent, bool anyDiscount,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Results.Problem("A customer name is required.", statusCode: StatusCodes.Status400BadRequest);

        var customerGroup = groupId > 0
            ? await db.CustomerGroups.AsNoTracking().SingleOrDefaultAsync(g => g.Id == groupId, ct)
            : null;
        if (groupId > 0 && customerGroup is null)
            return Results.Problem("Choose a customer group.", statusCode: StatusCodes.Status400BadRequest);

        if (tier is < 0m or > Pricing.MaxTradeDiscountPercent)
            return Results.Problem(
                $"Trade discount must be between 0 and {Pricing.MaxTradeDiscountPercent}.",
                statusCode: StatusCodes.Status400BadRequest);

        // Omitted keeps the current discount (a new customer starts on the group's default); only a
        // changed discount needs the role check, so a non-manager can still edit a manager-set one.
        var groupDefault = customerGroup?.DefaultDiscountPercent ?? 0m;
        var current = c.Id == 0 ? groupDefault : c.TradeDiscountPercent;
        var effective = tier ?? current;
        if (effective != current && !Pricing.DiscountAllowed(effective, groupDefault, anyDiscount))
            return Results.Problem(
                "Only a manager can set a discount other than zero or the customer's default rate.",
                statusCode: StatusCodes.Status403Forbidden);

        c.Name = name.Trim();
        c.GroupId = customerGroup?.Id ?? c.GroupId;
        c.Company = company?.Trim() ?? "";
        c.Mobile = Mobile.Normalise(mobile) ?? mobile?.Trim() ?? "";
        c.Email = email?.Trim() ?? "";
        c.Address = address?.Trim() ?? "";
        c.Tin = tin?.Trim() ?? "";
        c.TradeDiscountPercent = effective;
        c.Notes = notes?.Trim() ?? "";
        if (consent == true && c.ConsentAt is null) c.ConsentAt = DateTime.UtcNow;
        return null;
    }
}

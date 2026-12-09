using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Special prices for a customer group or one customer, on a product or a whole category. Order pricing applies them
/// (<see cref="Promotions.PriceOrderAsync"/>); an edit changes open carts when they are next priced, never paid sales.
/// </summary>
public static class PriceRuleEndpoints
{
    public sealed record PriceRuleInput(int? CustomerGroupId, int? CustomerId, int? ProductId, int? CategoryId, PriceRuleKind Kind, decimal Value);

    /// <summary><c>CataloguePrice</c> is the product's price now (null for a category rule), so a screen can show both.</summary>
    public sealed record PriceRuleDto(
        int Id, int? CustomerGroupId, int? CustomerId, int? ProductId, string? Sku, string? ProductName, decimal? CataloguePrice,
        int? CategoryId, string? CategoryName, PriceRuleKind Kind, decimal Value);

    public static void MapPriceRuleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/price-rules").RequireForWrites(Perm.DiscountsAny);

        group.MapGet("", async (int? groupId, int? customerId, AppDb db, CancellationToken ct) =>
        {
            if ((groupId is null) == (customerId is null))
                return Results.Problem("Ask for one customer group or one customer.", statusCode: StatusCodes.Status400BadRequest);
            var rules = await db.PriceRules.AsNoTracking()
                .Where(r => groupId != null ? r.CustomerGroupId == groupId : r.CustomerId == customerId).ToListAsync(ct);
            return Results.Ok(await ToDtosAsync(db, rules, ct));
        });

        group.MapPost("", async (PriceRuleInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await CheckAsync(db, req, ct) is { } problem) return problem;
            if (await db.PriceRules.AnyAsync(r => r.CustomerGroupId == req.CustomerGroupId && r.CustomerId == req.CustomerId
                    && r.ProductId == req.ProductId && r.CategoryId == req.CategoryId, ct))
                return Results.Problem("There is already a price for that; change it instead.", statusCode: StatusCodes.Status409Conflict);

            var rule = new PriceRule
            {
                CustomerGroupId = req.CustomerGroupId, CustomerId = req.CustomerId, ProductId = req.ProductId,
                CategoryId = req.CategoryId, Kind = req.Kind, Value = req.Value,
            };
            db.PriceRules.Add(rule);
            await db.SaveChangesAsync(ct);
            AuditLog.Add(db, user, "PriceRuleCreated", "PriceRule", rule.Id.ToString(), null, req);
            await db.SaveChangesAsync(ct);
            return Results.Ok((await ToDtosAsync(db, [rule], ct)).Single());
        });

        // Only the price changes; for another customer or product, delete the rule and add a new one.
        group.MapPut("/{id:int}", async (int id, PriceRuleInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var rule = await db.PriceRules.SingleOrDefaultAsync(r => r.Id == id, ct);
            if (rule is null) return Results.NotFound();
            if (ValueProblem(req.Kind, req.Value) is { } problem) return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);

            var old = new { rule.Kind, rule.Value };
            rule.Kind = req.Kind;
            rule.Value = req.Value;
            AuditLog.Add(db, user, "PriceRuleUpdated", "PriceRule", id.ToString(), old, new { rule.Kind, rule.Value });
            await db.SaveChangesAsync(ct);
            return Results.Ok((await ToDtosAsync(db, [rule], ct)).Single());
        });

        group.MapDelete("/{id:int}", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var rule = await db.PriceRules.SingleOrDefaultAsync(r => r.Id == id, ct);
            if (rule is null) return Results.NotFound();
            db.PriceRules.Remove(rule);
            AuditLog.Add(db, user, "PriceRuleDeleted", "PriceRule", id.ToString(),
                new { rule.CustomerGroupId, rule.CustomerId, rule.ProductId, rule.CategoryId, rule.Kind, rule.Value }, null);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    static async Task<IResult?> CheckAsync(AppDb db, PriceRuleInput r, CancellationToken ct)
    {
        IResult Bad(string text) => Results.Problem(text, statusCode: StatusCodes.Status400BadRequest);

        if ((r.CustomerGroupId is null) == (r.CustomerId is null)) return Bad("A price is for one customer group or one customer.");
        if ((r.ProductId is null) == (r.CategoryId is null)) return Bad("A price is for one product or one category.");
        if (ValueProblem(r.Kind, r.Value) is { } problem) return Bad(problem);

        if (r.CustomerGroupId is { } g && !await db.CustomerGroups.AnyAsync(x => x.Id == g, ct)) return Bad("Unknown customer group.");
        if (r.CustomerId is { } c && !await db.Customers.AnyAsync(x => x.Id == c, ct)) return Bad("Unknown customer.");
        if (r.ProductId is { } p && !await db.Products.AnyAsync(x => x.Id == p, ct)) return Bad("Unknown product.");
        if (r.CategoryId is { } k && !await db.Categories.AnyAsync(x => x.Id == k, ct)) return Bad("Unknown category.");
        return null;
    }

    static string? ValueProblem(PriceRuleKind kind, decimal value) => kind switch
    {
        PriceRuleKind.FixedPrice when value is < 0m or >= 1e13m => "The price must be 0 or more.",
        PriceRuleKind.PercentOff when value is <= 0m or > 100m => "The percent off must be more than 0 and at most 100.",
        PriceRuleKind.FixedPrice or PriceRuleKind.PercentOff => null,
        _ => "Unknown kind of price.",
    };

    static async Task<List<PriceRuleDto>> ToDtosAsync(AppDb db, List<PriceRule> rules, CancellationToken ct)
    {
        var productIds = rules.Where(r => r.ProductId != null).Select(r => r.ProductId!.Value).ToList();
        var categoryIds = rules.Where(r => r.CategoryId != null).Select(r => r.CategoryId!.Value).ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new { p.Sku, p.Name, p.Price }, ct);
        var categories = await db.Categories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        return rules
            .Select(r =>
            {
                var product = r.ProductId is { } p ? products.GetValueOrDefault(p) : null;
                return new PriceRuleDto(r.Id, r.CustomerGroupId, r.CustomerId, r.ProductId, product?.Sku, product?.Name, product?.Price,
                    r.CategoryId, r.CategoryId is { } k ? categories.GetValueOrDefault(k) : null, r.Kind, r.Value);
            })
            // Categories first, then products, each by name: the order a manager reads them in.
            .OrderBy(d => d.ProductId is null ? 0 : 1).ThenBy(d => d.CategoryName ?? d.ProductName)
            .ToList();
    }
}

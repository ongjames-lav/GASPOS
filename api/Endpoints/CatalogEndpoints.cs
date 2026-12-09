using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class CatalogEndpoints
{
    /// <summary>How many fixtures the compare sheet will render side by side.</summary>
    const int MaxCompare = 3;

    public static void MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        // Sign-in needs the branch list before there is a session.
        app.MapGet("/api/branches", async (AppDb db, CancellationToken ct) =>
        {
            var branches = await db.Branches.AsNoTracking().OrderBy(b => b.Id).ToListAsync(ct);
            return Results.Ok(branches.Select(Mappers.Branch).ToList());
        }).AllowAnonymous();

        app.MapGet("/api/products", async (string? category, string? q, string? room, string? code, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            // A retired product is gone from the catalogue and the scanner alike.
            var query = db.Products.AsNoTracking().Where(p => p.IsActive);

            // A scan or typed code: an exact SKU or barcode, nothing partial.
            if (!string.IsNullOrWhiteSpace(code))
            {
                var exact = code.Trim();
                query = query.Where(p => p.Sku == exact || (p.Barcode != "" && p.Barcode == exact));
            }

            if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
                query = query.Where(p => p.Category == category);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                query = query.Where(p => p.Name.Contains(term)
                                      || p.Sku.Contains(term)
                                      || p.Category.Contains(term)
                                      || p.Barcode == term
                                      || p.Attributes.Any(a => a.Value.Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(room))
            {
                var tag = room.Trim();
                query = query.Where(p => ("|" + p.Rooms + "|").Contains("|" + tag + "|"));
            }

            // Only what a tile and its shelf tag need; the description and specifications stay in the database.
            var products = await query.OrderBy(p => p.Id)
                .Select(p => new Product { Id = p.Id, Sku = p.Sku, Name = p.Name, Category = p.Category, Price = p.Price, ImageUrl = p.ImageUrl, Rooms = p.Rooms })
                .ToListAsync(ct);
            await BranchPricing.ApplyAsync(db, BranchOf(user), products, ct);
            var tags = await Promotions.ShelfTagsAsync(db, BranchOf(user), products, ct);
            return Results.Ok(products.Select(p => tags.TryGetValue(p.Id, out var tag)
                ? Mappers.ProductSummary(p) with { PromoPrice = tag.Price, PromoName = tag.Name }
                : Mappers.ProductSummary(p)).ToList());
        })
        .RequireAuthorization(Session.ShowroomPolicy);

        app.MapGet("/api/products/{sku}", async (string sku, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            var product = await LoadProduct(db, p => p.Sku == sku, ct);
            if (product is null) return Results.NotFound();
            await BranchPricing.ApplyAsync(db, BranchOf(user), [product], ct);
            var detail = Mappers.ProductDetail(product, BranchOf(user), !Session.IsStaff(user));
            return Results.Ok((await Promotions.ShelfTagsAsync(db, BranchOf(user), [product], ct)).TryGetValue(product.Id, out var tag)
                ? detail with { PromoPrice = tag.Price, PromoName = tag.Name }
                : detail);
        })
        .RequireAuthorization(Session.ShowroomPolicy);

        app.MapPost("/api/products/compare", async (CompareRequest req, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            var skus = (req.Skus ?? [])
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxCompare)
                .ToList();

            if (skus.Count == 0)
                return Results.Problem("Supply at least one SKU to compare.", statusCode: StatusCodes.Status400BadRequest);

            var products = await db.Products.AsNoTracking()
                .Include(p => p.Inventory).ThenInclude(i => i.Branch)
                .Include(p => p.Attributes).Include(p => p.Options)
                .AsSplitQuery()
                .Where(p => skus.Contains(p.Sku))
                .ToListAsync(ct);

            if (products.Count != skus.Count)
                return Results.Problem("One or more SKUs were not found.", statusCode: StatusCodes.Status404NotFound);

            // Preserve the order the client asked for so the matrix columns stay put.
            var ordered = skus.Select(s => products.Single(p => p.Sku.Equals(s, StringComparison.OrdinalIgnoreCase)));
            return Results.Ok(ordered.Select(p => Mappers.ProductDetail(p, BranchOf(user), !Session.IsStaff(user))).ToList());
        })
        .RequireAuthorization(Session.ShowroomPolicy);

        app.MapGet("/api/floorplan", async (ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            var plan = await FloorPlanEndpoints.BuildAsync(db, BranchOf(user), Session.IsStaff(user), ct);
            return plan is null ? Results.NotFound() : Results.Ok(plan);
        })
        .RequireAuthorization(Session.ShowroomPolicy);
    }

    static int BranchOf(ClaimsPrincipal user) => int.Parse(user.FindFirstValue("branchId")!);

    static Task<Product?> LoadProduct(AppDb db, System.Linq.Expressions.Expression<Func<Product, bool>> predicate, CancellationToken ct) =>
        db.Products.AsNoTracking()
            .Include(p => p.Inventory).ThenInclude(i => i.Branch)
            .Include(p => p.Attributes).Include(p => p.Options)
            .AsSplitQuery()
            .SingleOrDefaultAsync(predicate, ct);
}

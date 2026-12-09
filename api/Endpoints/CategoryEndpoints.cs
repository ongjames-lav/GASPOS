using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// The managed list of product categories. A product still carries its category as text, so a rename here
/// renames it on every product, and a category used by no product can be deleted.
/// </summary>
public static class CategoryEndpoints
{
    public static void MapCategoryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/categories").ManagedByHeadOffice();

        group.MapGet("", async (AppDb db, CancellationToken ct) => Results.Ok(await ListAsync(db, ct)));

        group.MapPost("", async (CategoryRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            var name = req.Name?.Trim() ?? "";
            if (NameProblem(name) is { } problem) return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
            if (await db.Categories.AnyAsync(c => c.Name == name, ct))
                return Results.Problem("That category already exists.", statusCode: StatusCodes.Status409Conflict);

            var category = new ProductCategory { Name = name };
            db.Categories.Add(category);
            AuditLog.Add(db, user, "CategoryCreated", "Category", null, null, new { name });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/categories/{category.Id}", (await ListAsync(db, ct)).Single(c => c.Id == category.Id));
        });

        group.MapPut("/{id:int}", async (int id, CategoryRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            var category = await db.Categories.SingleOrDefaultAsync(c => c.Id == id, ct);
            if (category is null) return Results.NotFound();
            var name = req.Name?.Trim() ?? "";
            if (NameProblem(name) is { } problem) return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
            if (await db.Categories.AnyAsync(c => c.Name == name && c.Id != id, ct))
                return Results.Problem("Another category already has that name.", statusCode: StatusCodes.Status409Conflict);

            var old = category.Name;
            category.Name = name;
            // Every product in the old category moves to the new name with it.
            await db.Products.Where(p => p.Category == old).ExecuteUpdateAsync(s => s.SetProperty(p => p.Category, name), ct);
            await db.PromotionItems.Where(i => i.Category == old).ExecuteUpdateAsync(s => s.SetProperty(i => i.Category, name), ct);
            AuditLog.Add(db, user, "CategoryRenamed", "Category", id.ToString(), new { name = old }, new { name });
            await db.SaveChangesAsync(ct);
            return Results.Ok((await ListAsync(db, ct)).Single(c => c.Id == id));
        });

        group.MapDelete("/{id:int}", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            var category = await db.Categories.SingleOrDefaultAsync(c => c.Id == id, ct);
            if (category is null) return Results.NotFound();
            var used = await db.Products.CountAsync(p => p.Category == category.Name, ct);
            if (used > 0)
                return Results.Problem($"{used} products are in this category. Move them first.", statusCode: StatusCodes.Status409Conflict);

            db.Categories.Remove(category);
            // Its special prices go with it; nothing could match them any more.
            await db.PriceRules.Where(r => r.CategoryId == id).ExecuteDeleteAsync(ct);
            AuditLog.Add(db, user, "CategoryDeleted", "Category", id.ToString(), new { category.Name }, null);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    static string? NameProblem(string name) => name.Length is < 1 or > 60 ? "A category name is 1-60 characters." : null;

    static async Task<List<CategoryDto>> ListAsync(AppDb db, CancellationToken ct)
    {
        var counts = await db.Products.AsNoTracking().Where(p => p.Category != "")
            .GroupBy(p => p.Category).Select(g => new { Name = g.Key, Count = g.Count() }).ToListAsync(ct);
        var categories = await db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct);
        return categories.Select(c => new CategoryDto(c.Id, c.Name,
            counts.Where(x => string.Equals(x.Name, c.Name, StringComparison.OrdinalIgnoreCase)).Sum(x => x.Count))).ToList();
    }

    /// <summary>Makes sure each of these names is in the list (a product or an import just used it).</summary>
    internal static async Task EnsureAsync(AppDb db, IEnumerable<string> names, CancellationToken ct)
    {
        var wanted = names.Select(n => n.Trim()).Where(n => n != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (wanted.Count == 0) return;
        var have = (await db.Categories.Select(c => c.Name).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in wanted.Where(n => !have.Contains(n))) db.Categories.Add(new ProductCategory { Name = name });
    }
}

public sealed record CategoryRequest(string? Name);
public sealed record CategoryDto(int Id, string Name, int ProductCount);

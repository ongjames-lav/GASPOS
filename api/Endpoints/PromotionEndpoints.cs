using System.Security.Claims;
using System.Text.RegularExpressions;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>Setting up promotions. The till applies them by itself (<see cref="Promotions.PriceOrderAsync"/>).</summary>
public static partial class PromotionEndpoints
{
    public static void MapPromotionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/promotions");
        group.RequireForWrites(Perm.PromotionsManage);

        group.MapGet("", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            // Coupon codes are listed here, so reading needs the permission too.
            if (await Authz.DenyAsync(db, user, ct, Perm.PromotionsManage) is { } deny) return deny;
            var promotions = await db.Promotions.AsNoTracking().Include(p => p.Items).OrderByDescending(p => p.Id).ToListAsync(ct);
            return Results.Ok(await ToDtosAsync(db, promotions, ct));
        });

        // The spend goals a customer can work towards here and now, for the tablet's "add ₱x more" bar. Automatic ones only:
        // a coupon is never advertised, and limits and usage stay with staff.
        group.MapGet("/goals", async (ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            var branchId = int.Parse(user.FindFirstValue("branchId")!);
            var settings = await BusinessSettings.Load(db, ct);
            var local = BusinessClock.For(settings).Local(DateTime.UtcNow);
            var today = DateOnly.FromDateTime(local);
            var goals = await db.Promotions.AsNoTracking()
                .Where(p => p.Kind == PromotionKind.SpendGoal && p.IsActive && p.Code == null && p.StartsOn <= today && p.EndsOn >= today)
                .ToListAsync(ct);
            return Results.Ok(goals.Where(p => Promotions.IsRunning(p, local, branchId))
                .OrderBy(p => p.MinimumSpend)
                .Select(p => new SpendGoalDto(p.Id, p.Name, p.MinimumSpend, p.Percent)).ToList());
        })
        .RequireAuthorization(Session.ShowroomPolicy);

        group.MapGet("/{id:int}", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.PromotionsManage) is { } deny) return deny;
            var promotion = await db.Promotions.AsNoTracking().Include(p => p.Items).SingleOrDefaultAsync(p => p.Id == id, ct);
            return promotion is null ? Results.NotFound() : Results.Ok((await ToDtosAsync(db, [promotion], ct)).Single());
        });

        group.MapPost("", async (PromotionRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var promotion = new Promotion();
            if (await ApplyAsync(db, promotion, req, ct) is { } problem)
                return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
            db.Promotions.Add(promotion);
            AuditLog.Add(db, user, "PromotionCreated", "Promotion", null, null, new { promotion.Name, promotion.Kind });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/promotions/{promotion.Id}", (await ToDtosAsync(db, [promotion], ct)).Single());
        });

        group.MapPut("/{id:int}", async (int id, PromotionRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var promotion = await db.Promotions.Include(p => p.Items).SingleOrDefaultAsync(p => p.Id == id, ct);
            if (promotion is null) return Results.NotFound();
            var before = new { promotion.Name, promotion.StartsOn, promotion.EndsOn, promotion.IsActive };
            if (await ApplyAsync(db, promotion, req, ct) is { } problem)
                return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
            AuditLog.Add(db, user, "PromotionUpdated", "Promotion", id.ToString(), before,
                new { promotion.Name, promotion.StartsOn, promotion.EndsOn, promotion.IsActive });
            await db.SaveChangesAsync(ct);
            return Results.Ok((await ToDtosAsync(db, [promotion], ct)).Single());
        });

        group.MapDelete("/{id:int}", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var promotion = await db.Promotions.SingleOrDefaultAsync(p => p.Id == id, ct);
            if (promotion is null) return Results.NotFound();
            if (await db.OrderPromotions.AnyAsync(op => op.PromotionId == id, ct))
                return Results.Problem("Orders have used this promotion. Switch it off instead.", statusCode: StatusCodes.Status409Conflict);
            db.Promotions.Remove(promotion);
            AuditLog.Add(db, user, "PromotionDeleted", "Promotion", id.ToString(), new { promotion.Name }, null);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    [GeneratedRegex("^[A-Z0-9-]{3,40}$")]
    private static partial Regex CodePattern();

    /// <summary>Validates the request and copies it onto the promotion; the problem to report, or null.</summary>
    static async Task<string?> ApplyAsync(AppDb db, Promotion p, PromotionRequest req, CancellationToken ct)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 120) return "A promotion name is 1-120 characters.";
        if (req.EndsOn < req.StartsOn) return "The end date is before the start date.";
        if (req.Days is < 0 or > 127) return "Unknown weekdays.";
        if ((req.FromTime is null) != (req.ToTime is null)) return "Give both a start and an end time, or neither.";
        if (req.FromTime is { } from && from == req.ToTime) return "The start and end time are the same.";
        if (req.Limit is < 1) return "A limit is at least 1.";
        if (req.BranchId is { } branchId && !await db.Branches.AnyAsync(b => b.Id == branchId, ct)) return "Unknown branch.";

        var code = string.IsNullOrWhiteSpace(req.Code) ? null : req.Code.Trim().ToUpperInvariant();
        if (code is not null)
        {
            if (!CodePattern().IsMatch(code)) return "A coupon code is 3-40 letters, digits or dashes.";
            if (await db.Promotions.AnyAsync(o => o.Code == code && o.Id != p.Id && o.IsActive
                    && o.StartsOn <= req.EndsOn && o.EndsOn >= req.StartsOn, ct))
                return $"Another promotion uses the code {code} on some of these dates.";
        }

        var items = (req.Items ?? []).ToList();
        var productIds = items.Where(i => i.ProductId is not null).Select(i => i.ProductId!.Value).Distinct().ToList();
        var prices = await db.Products.AsNoTracking().Where(x => productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Price, ct);
        if (productIds.Any(id => !prices.ContainsKey(id))) return "Unknown product.";
        var categoryNames = items.Where(i => i.ProductId is null).Select(i => i.Category?.Trim() ?? "").Distinct().ToList();
        if (categoryNames.Contains("")) return "Each item is a product or a category.";
        var known = await db.Categories.AsNoTracking().Where(c => categoryNames.Contains(c.Name)).Select(c => c.Name).ToListAsync(ct);
        if (known.Count != categoryNames.Count) return "Unknown category.";

        bool Has(PromotionItemRole role) => items.Any(i => i.Role == role);
        var percent = req.Percent;
        switch (req.Kind)
        {
            case PromotionKind.PriceOverride:
                if (!Has(PromotionItemRole.Target) || items.Any(i => i.Role != PromotionItemRole.Target || i.ProductId is null || i.Price is null))
                    return "A promo price needs products, each with its promo price.";
                if (items.FirstOrDefault(i => i.Price < 0m || i.Price >= prices[i.ProductId!.Value]) is not null)
                    return "A promo price is below the product's own price.";
                break;
            case PromotionKind.PercentOff:
                if (!Has(PromotionItemRole.Target) || items.Any(i => i.Role != PromotionItemRole.Target)) return "Percent off needs products or categories.";
                if (percent is <= 0m or > 100m) return "The percent off is between 0 and 100.";
                break;
            case PromotionKind.BuyXGetY:
                if (!Has(PromotionItemRole.Buy) || items.Any(i => i.Role is not (PromotionItemRole.Buy or PromotionItemRole.Get)))
                    return "Buy X get Y needs the products to buy.";
                if (req.BuyQty < 1 || req.GetQty < 1) return "Buy and get quantities are at least 1.";
                if (percent is <= 0m or > 100m) return "The discount on the free items is between 0 and 100 percent.";
                break;
            case PromotionKind.SpendGoal:
                if (items.Count > 0) return "A spend goal is on the whole order, not on products.";
                if (req.MinimumSpend <= 0m) return "Give the amount to spend.";
                if (percent is <= 0m or > 100m) return "The percent off is between 0 and 100.";
                break;
            case PromotionKind.Bundle:
                if (!Has(PromotionItemRole.BundlePart) || items.Any(i => i.Role != PromotionItemRole.BundlePart || i.ProductId is null || i.Quantity < 1))
                    return "A bundle needs products, each with a quantity.";
                if (items.Sum(i => i.Quantity) < 2) return "A bundle has at least two items.";
                if (req.BundlePrice < 0m || req.BundlePrice >= items.Sum(i => prices[i.ProductId!.Value] * i.Quantity))
                    return "The bundle price is below the price of its parts.";
                break;
            default:
                return "Unknown kind of promotion.";
        }

        p.Name = name;
        p.Kind = req.Kind;
        p.StartsOn = req.StartsOn;
        p.EndsOn = req.EndsOn;
        p.Days = req.Days;
        p.FromTime = req.FromTime;
        p.ToTime = req.ToTime;
        p.BranchId = req.BranchId;
        p.Code = code;
        p.Limit = req.Limit;
        p.Percent = req.Kind is PromotionKind.PercentOff or PromotionKind.BuyXGetY or PromotionKind.SpendGoal ? percent : 0m;
        p.MinimumSpend = req.Kind == PromotionKind.SpendGoal ? req.MinimumSpend : 0m;
        p.BuyQty = req.Kind == PromotionKind.BuyXGetY ? req.BuyQty : 0;
        p.GetQty = req.Kind == PromotionKind.BuyXGetY ? req.GetQty : 0;
        p.BundlePrice = req.Kind == PromotionKind.Bundle ? req.BundlePrice : 0m;
        p.IsActive = req.IsActive;
        p.Items.Clear();
        foreach (var i in items)
            p.Items.Add(new PromotionItem
            {
                Role = i.Role,
                ProductId = i.ProductId,
                Category = i.ProductId is null ? i.Category!.Trim() : null,
                Price = req.Kind == PromotionKind.PriceOverride ? i.Price : null,
                Quantity = req.Kind == PromotionKind.Bundle ? i.Quantity : 1,
            });
        return null;
    }

    static async Task<List<PromotionDto>> ToDtosAsync(AppDb db, List<Promotion> promotions, CancellationToken ct)
    {
        var ids = promotions.Select(p => p.Id).ToList();
        var used = await db.OrderPromotions.AsNoTracking()
            .Where(op => ids.Contains(op.PromotionId))
            .Join(db.Orders.Where(o => o.Status == OrderStatus.Completed), op => op.OrderId, o => o.Id, (op, _) => op)
            .GroupBy(op => op.PromotionId)
            .Select(g => new { Id = g.Key, Units = g.Sum(x => x.Units), Saving = g.Sum(x => x.Saving) })
            .ToDictionaryAsync(x => x.Id, ct);
        var productIds = promotions.SelectMany(p => p.Items).Where(i => i.ProductId is not null).Select(i => i.ProductId!.Value).Distinct().ToList();
        var names = await db.Products.AsNoTracking().Where(x => productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => new { x.Name, x.Price }, ct);

        var settings = await BusinessSettings.Load(db, ct);
        var local = BusinessClock.For(settings).Local(DateTime.UtcNow);

        return promotions.Select(p => new PromotionDto(
            p.Id, p.Name, p.Kind, p.StartsOn, p.EndsOn, p.Days, p.FromTime, p.ToTime, p.BranchId, p.Code, p.Limit,
            p.Percent, p.BuyQty, p.GetQty, p.BundlePrice, p.MinimumSpend, p.IsActive,
            p.Items.OrderBy(i => i.Id).Select(i => new PromotionItemDto(
                i.Role, i.ProductId,
                i.ProductId is { } id && names.TryGetValue(id, out var n) ? n.Name : null,
                i.ProductId is { } pid && names.TryGetValue(pid, out var r) ? r.Price : null,
                i.Category, i.Price, i.Quantity)).ToList(),
            used.TryGetValue(p.Id, out var u) ? u.Units : 0,
            used.TryGetValue(p.Id, out var s) ? s.Saving : 0m,
            // Running "anywhere": a branch-only promotion shows as running when its own branch would apply it.
            Promotions.IsRunning(p, local, p.BranchId ?? 0))).ToList();
    }
}

public sealed record PromotionItemInput(PromotionItemRole Role, int? ProductId, string? Category, decimal? Price, int Quantity = 1);

public sealed record PromotionRequest(
    string? Name, PromotionKind Kind, DateOnly StartsOn, DateOnly EndsOn, int Days, TimeOnly? FromTime, TimeOnly? ToTime,
    int? BranchId, string? Code, int? Limit, decimal Percent, int BuyQty, int GetQty, decimal BundlePrice, bool IsActive,
    IReadOnlyList<PromotionItemInput>? Items, decimal MinimumSpend = 0m);

public sealed record PromotionItemDto(
    PromotionItemRole Role, int? ProductId, string? ProductName, decimal? ProductPrice, string? Category, decimal? Price, int Quantity);

/// <summary><c>Used</c> and <c>Saved</c> count paid orders only.</summary>
public sealed record PromotionDto(
    int Id, string Name, PromotionKind Kind, DateOnly StartsOn, DateOnly EndsOn, int Days, TimeOnly? FromTime, TimeOnly? ToTime,
    int? BranchId, string? Code, int? Limit, decimal Percent, int BuyQty, int GetQty, decimal BundlePrice, decimal MinimumSpend,
    bool IsActive, IReadOnlyList<PromotionItemDto> Items, int Used, decimal Saved, bool RunningNow);

/// <summary>A spend goal as the customer's tablet shows it.</summary>
public sealed record SpendGoalDto(int Id, string Name, decimal MinimumSpend, decimal Percent);

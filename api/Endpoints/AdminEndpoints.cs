using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// The head-office area: branch maintenance, per-branch prices and stock levels, and reports across branches. Every handler checks its own
/// permission, so a branch user who types one of these addresses gets a refusal; the branch's own pages are untouched.
/// </summary>
public static class AdminEndpoints
{
    static readonly string[] AnyHeadOffice =
        [Perm.AdminView, Perm.BranchesManage, Perm.PricingManage, Perm.PricingManageOwn, Perm.StockLevelsManage, Perm.ReportsAllBranches];

    public sealed record BranchRowDto(
        int Id, string Code, string Name, string City, string TerminalCode, string PickupPoint, string Address, int PlanWidth, int PlanHeight,
        bool IsActive, string? FooterText, int Staff, string PtuNumber, string MachineId, string SerialNumber, string BirBranchCode,
        bool GeoEnabled = false, double? GeoLat = null, double? GeoLng = null, int GeoRadiusM = 150);

    public sealed record BranchRequest(
        string Code, string Name, string? City, string? TerminalCode, string? PickupPoint, string? Address, int PlanWidth, int PlanHeight,
        bool IsActive, string? FooterText, string? BirBranchCode = null,
        bool GeoEnabled = false, double? GeoLat = null, double? GeoLng = null, int GeoRadiusM = 150);

    public sealed record PriceItem(int ProductId, decimal? Price);
    public sealed record PriceSaveRequest(int BranchId, List<PriceItem>? Items);
    public sealed record BasePriceRequest(decimal Price);
    public sealed record PriceCopyRequest(int FromBranchId, int ToBranchId);

    public sealed record LevelItem(int ProductId, int? Min, int? Max);
    public sealed record LevelSaveRequest(int BranchId, List<LevelItem>? Items);

    /// <summary>One product for the price and stock-level editors. With a branch: its stock there and its own price/levels; without: stock across branches.</summary>
    public sealed record CatalogItemDto(int ProductId, string Sku, string Name, string Category, string ImageUrl, decimal BasePrice, int Quantity, int BranchesStocked,
        decimal? BranchPrice, int? ProductMin, int? ProductMax, int? BranchMin, int? BranchMax);
    public sealed record CatalogPageDto(int Total, List<CatalogItemDto> Items, List<string> Categories);
    public sealed record ProductBranchDto(int BranchId, string Code, string Name, int Quantity, decimal? BranchPrice, int? BranchMin, int? BranchMax);
    public sealed record ProductBranchesDto(CatalogItemDto Product, List<ProductBranchDto> Branches);

    public sealed record OverviewBranchDto(int BranchId, string Code, string Name, int Receipts, decimal Gross, decimal Discount, decimal Sales, decimal Returns,
        decimal NetSales, int Voids, decimal Average);
    public sealed record OverviewDayDto(DateOnly Date, int Receipts, decimal Sales);
    internal sealed record OverviewDto(OverviewBranchDto Totals, List<OverviewBranchDto> Branches, List<OverviewDayDto> Days,
        List<ReportEndpoints.TenderDto> Tenders, List<ReportEndpoints.CategoryDto> Categories, List<string> Unavailable);
    public sealed record BranchStockDto(int BranchId, string Code, string Name, int OutOfStock, int Low, int Over, int Units);
    public sealed record TopProductDto(string Sku, string Name, string Category, int Quantity, decimal Amount);

    const int MaxItems = 500;

    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin");

        // ---------------------------------------------------------------- branches
        group.MapGet("/branches", async (string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(hq, user, ct, AnyHeadOffice);
            if (error is not null) return error;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            return Results.Ok(await db.Branches.AsNoTracking().OrderBy(b => b.Name)
                .Select(b => new BranchRowDto(b.Id, b.Code, b.Name, b.City, b.TerminalCode, b.PickupPoint, b.Address, b.PlanWidth, b.PlanHeight,
                    b.IsActive, b.FooterText, db.Associates.Count(a => a.BranchId == b.Id && a.IsActive), b.PtuNumber, b.MachineId, b.SerialNumber, b.BirBranchCode,
                    b.GeoEnabled, b.GeoLat, b.GeoLng, b.GeoRadiusM))
                .ToListAsync(ct));
        });

        group.MapPost("/branches", async (BranchRequest req, string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(hq, user, ct, Perm.BranchesManage);
            if (error is not null) return error;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            if (await db.Branches.CountAsync(ct) >= 5)
                return Results.Problem("POINT7VEN fuel operations support up to five stations in this installation.", statusCode: StatusCodes.Status409Conflict);
            var branch = new Branch();
            if (await Apply(hq, db, user, branch, req, ct) is { } problem) return problem;
            db.Branches.Add(branch);
            target.Audit("BranchCreated", "Branch", branch.Code, null, new { branch.Code, branch.Name });
            await target.SaveAsync(ct);
            return Results.Created($"/api/admin/branches/{branch.Id}", branch.Id);
        });

        group.MapPut("/branches/{id:int}", async (int id, BranchRequest req, string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(hq, user, ct, Perm.BranchesManage);
            if (error is not null) return error;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            var branch = await db.Branches.SingleOrDefaultAsync(b => b.Id == id, ct);
            if (branch is null) return Results.NotFound();
            if (!req.IsActive && !target.Remote && branch.Id == me!.BranchId)
                return Bad("You cannot close the branch you are signed in to.");
            var before = new { branch.Code, branch.Name, branch.IsActive };
            if (await Apply(hq, db, user, branch, req, ct) is { } problem) return problem;
            target.Audit("BranchUpdated", "Branch", branch.Code, before, new { branch.Code, branch.Name, branch.IsActive });
            await target.SaveAsync(ct);
            return Results.NoContent();
        });

        // ---------------------------------------------------------------- products for the price and stock-level editors
        group.MapGet("/catalog", async (int? branchId, string? q, string? category, bool? stockedOnly, int? page, int? pageSize,
            string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await CatalogAccess(hq, user, branchId, business is not null, ct) is { } denied) return denied;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            if (branchId is { } id && !await db.Branches.AnyAsync(x => x.Id == id, ct)) return Results.NotFound();

            var products = db.Products.AsNoTracking().Where(p => p.IsActive);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                products = products.Where(p => p.Name.Contains(term) || p.Sku.Contains(term) || p.Barcode == term);
            }
            if (!string.IsNullOrWhiteSpace(category)) products = products.Where(p => p.Category == category);
            if (stockedOnly == true)
                products = branchId is { } at
                    ? products.Where(p => db.Inventory.Any(i => i.ProductId == p.Id && i.BranchId == at && i.Quantity > 0))
                    : products.Where(p => db.Inventory.Any(i => i.ProductId == p.Id && i.Quantity > 0));

            var size = Math.Clamp(pageSize ?? 12, 1, 48);
            var total = await products.CountAsync(ct);
            var last = Math.Max(1, (total + size - 1) / size);
            var skip = (Math.Clamp(page ?? 1, 1, last) - 1) * size;
            var items = await products.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(skip).Take(size)
                .Select(p => new CatalogItemDto(p.Id, p.Sku, p.Name, p.Category, p.ImageUrl, p.Price,
                    db.Inventory.Where(i => i.ProductId == p.Id && (branchId == null || i.BranchId == branchId)).Sum(i => (int?)i.Quantity) ?? 0,
                    db.Inventory.Where(i => i.ProductId == p.Id && i.Quantity > 0).Select(i => i.BranchId).Distinct().Count(),
                    branchId == null ? null : db.BranchPrices.Where(x => x.BranchId == branchId && x.ProductId == p.Id).Select(x => (decimal?)x.Price).FirstOrDefault(),
                    p.MinStock, p.MaxStock,
                    branchId == null ? null : db.BranchStockLevels.Where(x => x.BranchId == branchId && x.ProductId == p.Id).Select(x => x.MinStock).FirstOrDefault(),
                    branchId == null ? null : db.BranchStockLevels.Where(x => x.BranchId == branchId && x.ProductId == p.Id).Select(x => x.MaxStock).FirstOrDefault()))
                .ToListAsync(ct);
            var categories = await db.Products.AsNoTracking().Where(p => p.IsActive).Select(p => p.Category).Distinct().OrderBy(c => c).ToListAsync(ct);
            return Results.Ok(new CatalogPageDto(total, items, categories));
        });

        // One product across the branches this person may work on: where it is stocked, and its price and levels at each.
        group.MapGet("/product-branches/{productId:int}", async (int productId, string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(hq, user, ct, Perm.PricingManage, Perm.PricingManageOwn, Perm.StockLevelsManage);
            if (error is not null) return error;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            var product = await db.Products.AsNoTracking().Where(p => p.Id == productId && p.IsActive)
                .Select(p => new CatalogItemDto(p.Id, p.Sku, p.Name, p.Category, p.ImageUrl, p.Price,
                    db.Inventory.Where(i => i.ProductId == p.Id).Sum(i => (int?)i.Quantity) ?? 0,
                    db.Inventory.Where(i => i.ProductId == p.Id && i.Quantity > 0).Select(i => i.BranchId).Distinct().Count(),
                    null, p.MinStock, p.MaxStock, null, null))
                .SingleOrDefaultAsync(ct);
            if (product is null) return Results.NotFound();

            var all = await Authz.HasAsync(hq, user, Perm.PricingManage, ct) || await Authz.HasAsync(hq, user, Perm.StockLevelsManage, ct);
            if (target.Remote && !all) return Results.Problem("Your role may not work on another business.", statusCode: StatusCodes.Status403Forbidden);
            var branches = await db.Branches.AsNoTracking().Where(b => all || b.Id == me!.BranchId).OrderBy(b => b.Name)
                .Select(b => new ProductBranchDto(b.Id, b.Code, b.Name,
                    db.Inventory.Where(i => i.ProductId == productId && i.BranchId == b.Id).Sum(i => (int?)i.Quantity) ?? 0,
                    db.BranchPrices.Where(x => x.BranchId == b.Id && x.ProductId == productId).Select(x => (decimal?)x.Price).FirstOrDefault(),
                    db.BranchStockLevels.Where(x => x.BranchId == b.Id && x.ProductId == productId).Select(x => x.MinStock).FirstOrDefault(),
                    db.BranchStockLevels.Where(x => x.BranchId == b.Id && x.ProductId == productId).Select(x => x.MaxStock).FirstOrDefault()))
                .ToListAsync(ct);
            return Results.Ok(new ProductBranchesDto(product, branches));
        });

        // ---------------------------------------------------------------- prices
        group.MapPut("/prices", async (PriceSaveRequest req, string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await PriceAccess(hq, user, req.BranchId, business is not null, ct) is { } denied) return denied;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            var items = req.Items ?? [];
            if (items.Count == 0 || items.Count > MaxItems) return Bad($"Send between 1 and {MaxItems} prices at a time.");
            if (items.Any(i => i.Price is < 0m or >= 1e13m)) return Bad("A price must be 0 or more.");
            if (!await db.Branches.AnyAsync(b => b.Id == req.BranchId, ct)) return Bad("Unknown branch.");

            var ids = items.Select(i => i.ProductId).Distinct().ToList();
            if (await db.Products.CountAsync(p => ids.Contains(p.Id), ct) != ids.Count) return Bad("Unknown product.");
            var existing = await db.BranchPrices.Where(p => p.BranchId == req.BranchId && ids.Contains(p.ProductId))
                .ToDictionaryAsync(p => p.ProductId, ct);
            var now = DateTime.UtcNow;
            foreach (var item in items)
            {
                existing.TryGetValue(item.ProductId, out var row);
                if (item.Price is not { } price)
                {
                    if (row is not null) db.BranchPrices.Remove(row);
                }
                else if (row is null)
                    db.BranchPrices.Add(new BranchPrice { BranchId = req.BranchId, ProductId = item.ProductId, Price = price, UpdatedAt = now });
                else
                {
                    row.Price = price;
                    row.UpdatedAt = now;
                }
            }
            target.Audit("BranchPricesSaved", "Branch", req.BranchId.ToString(), null, new { Count = items.Count });
            await target.SaveAsync(ct);
            return Results.NoContent();
        });

        // The product's own price: what every branch sells at unless it has a price of its own.
        group.MapPut("/products/{id:int}/base-price", async (int id, BasePriceRequest req, string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(hq, user, ct, Perm.PricingManage);
            if (error is not null) return error;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            if (req.Price is < 0m or >= 1e13m) return Bad("The price must be 0 or more.");
            var product = await db.Products.SingleOrDefaultAsync(p => p.Id == id, ct);
            if (product is null) return Results.NotFound();
            var before = new { product.Price };
            product.Price = Math.Round(req.Price, 2, MidpointRounding.AwayFromZero);
            target.Audit("ProductPriceChanged", "Product", id.ToString(), before, new { product.Price });
            await target.SaveAsync(ct);
            return Results.NoContent();
        });

        // Replaces the target branch's prices with a copy of another branch's.
        group.MapPost("/prices/copy", async (PriceCopyRequest req, string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(hq, user, ct, Perm.PricingManage);
            if (error is not null) return error;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            if (req.FromBranchId == req.ToBranchId) return Bad("Pick two different branches.");
            if (await db.Branches.CountAsync(b => b.Id == req.FromBranchId || b.Id == req.ToBranchId, ct) != 2) return Bad("Unknown branch.");
            await db.BranchPrices.Where(p => p.BranchId == req.ToBranchId).ExecuteDeleteAsync(ct);
            var now = DateTime.UtcNow;
            var copies = await db.BranchPrices.AsNoTracking().Where(p => p.BranchId == req.FromBranchId)
                .Select(p => new { p.ProductId, p.Price }).ToListAsync(ct);
            db.BranchPrices.AddRange(copies.Select(c => new BranchPrice { BranchId = req.ToBranchId, ProductId = c.ProductId, Price = c.Price, UpdatedAt = now }));
            target.Audit("BranchPricesCopied", "Branch", req.ToBranchId.ToString(), null, new { req.FromBranchId, Count = copies.Count });
            await target.SaveAsync(ct);
            return Results.Ok(new { copied = copies.Count });
        });

        // ---------------------------------------------------------------- minimum and maximum stock
        group.MapPut("/stock-levels", async (LevelSaveRequest req, string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(hq, user, ct, Perm.StockLevelsManage);
            if (error is not null) return error;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            var items = req.Items ?? [];
            if (items.Count == 0 || items.Count > MaxItems) return Bad($"Send between 1 and {MaxItems} rows at a time.");
            if (items.Any(i => i.Min is < 0 || i.Max is < 0 || (i.Min is { } lo && i.Max is { } hi && lo > hi)))
                return Bad("Minimum and maximum must be 0 or more, and the minimum cannot be above the maximum.");
            if (!await db.Branches.AnyAsync(b => b.Id == req.BranchId, ct)) return Bad("Unknown branch.");

            var ids = items.Select(i => i.ProductId).Distinct().ToList();
            if (await db.Products.CountAsync(p => ids.Contains(p.Id), ct) != ids.Count) return Bad("Unknown product.");
            var existing = await db.BranchStockLevels.Where(l => l.BranchId == req.BranchId && ids.Contains(l.ProductId))
                .ToDictionaryAsync(l => l.ProductId, ct);
            foreach (var item in items)
            {
                existing.TryGetValue(item.ProductId, out var row);
                if (item.Min is null && item.Max is null)
                {
                    if (row is not null) db.BranchStockLevels.Remove(row);
                }
                else if (row is null)
                    db.BranchStockLevels.Add(new BranchStockLevel { BranchId = req.BranchId, ProductId = item.ProductId, MinStock = item.Min, MaxStock = item.Max });
                else
                {
                    row.MinStock = item.Min;
                    row.MaxStock = item.Max;
                }
            }
            target.Audit("BranchStockLevelsSaved", "Branch", req.BranchId.ToString(), null, new { Count = items.Count });
            await target.SaveAsync(ct);
            return Results.NoContent();
        });

        // ---------------------------------------------------------------- reports across branches
        var reports = group.MapGroup("/reports");

        // Every figure here is a branch's own report (ReportEndpoints.SalesReport) summed, never derived a second way.
        // At head office in multi mode "branches" are the businesses: each one's own database is read in turn.
        reports.MapGet("/overview", async (int? branchId, string? business, DateOnly? from, DateOnly? to, AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.ReportsAllBranches);
            if (error is not null) return error;

            var rows = new List<OverviewBranchDto>();
            var days = new Dictionary<DateOnly, (int Receipts, decimal Sales)>();
            var tenders = new Dictionary<string, (int Count, decimal Amount)>();
            var categories = new Dictionary<string, (int Quantity, decimal Amount)>();
            var unavailable = await EachSource(db, context, registry, business, branchId, async (sdb, branches, code, name) =>
            {
                var (settings, clock, start, end) = await ReportEndpoints.Period(sdb, from, to, ct);
                foreach (var b in branches)
                {
                    var report = await ReportEndpoints.SalesReport(sdb, b.Id, settings, clock, start, end, ct);
                    var f = report.Figures;
                    rows.Add(new OverviewBranchDto(b.Id, code == "" ? b.Code : code, Label(name, b, branches.Count), f.Receipts, f.Gross, f.Discount, f.Sales, f.Returns, f.NetSales, f.VoidCount,
                        f.Receipts == 0 ? 0m : Math.Round(f.Sales / f.Receipts, 2)));
                    foreach (var d in report.Days) days[d.Date] = days.TryGetValue(d.Date, out var x) ? (x.Receipts + d.Receipts, x.Sales + d.Sales) : (d.Receipts, d.Sales);
                    foreach (var t in report.Tenders) tenders[t.Method] = tenders.TryGetValue(t.Method, out var x) ? (x.Count + t.Count, x.Amount + t.Amount) : (t.Count, t.Amount);
                    foreach (var c in report.Categories) categories[c.Category] = categories.TryGetValue(c.Category, out var x) ? (x.Quantity + c.Quantity, x.Amount + c.Amount) : (c.Quantity, c.Amount);
                }
            }, ct);

            var receipts = rows.Sum(r => r.Receipts);
            var sales = rows.Sum(r => r.Sales);
            var totals = new OverviewBranchDto(0, "", "All branches", receipts, rows.Sum(r => r.Gross), rows.Sum(r => r.Discount), sales, rows.Sum(r => r.Returns),
                rows.Sum(r => r.NetSales), rows.Sum(r => r.Voids), receipts == 0 ? 0m : Math.Round(sales / receipts, 2));
            return Results.Ok(new OverviewDto(totals, [.. rows.OrderBy(r => r.Name)],
                [.. days.OrderBy(d => d.Key).Select(d => new OverviewDayDto(d.Key, d.Value.Receipts, d.Value.Sales))],
                [.. tenders.Select(t => new ReportEndpoints.TenderDto(t.Key, t.Value.Count, t.Value.Amount)).OrderByDescending(t => t.Amount)],
                [.. categories.Select(c => new ReportEndpoints.CategoryDto(c.Key, c.Value.Quantity, c.Value.Amount)).OrderByDescending(c => c.Amount)],
                unavailable));
        });

        reports.MapGet("/stock", async (AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.ReportsAllBranches);
            if (error is not null) return error;
            var rows = new List<BranchStockDto>();
            await EachSource(db, context, registry, null, null, async (sdb, branches, code, name) =>
            {
                foreach (var b in branches)
                {
                    var (isOut, isLow, isOver) = ProductEndpoints.StockPredicates(b.Id);
                    var active = sdb.Products.AsNoTracking().Where(p => p.IsActive);
                    rows.Add(new BranchStockDto(b.Id, code == "" ? b.Code : code, Label(name, b, branches.Count),
                        await active.CountAsync(isOut, ct), await active.CountAsync(isLow, ct), await active.CountAsync(isOver, ct),
                        await sdb.Inventory.AsNoTracking().Where(i => i.BranchId == b.Id).SumAsync(i => (int?)i.Quantity, ct) ?? 0));
                }
            }, ct);
            return Results.Ok(rows);
        });

        reports.MapGet("/top-products", async (int? branchId, string? business, DateOnly? from, DateOnly? to, AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.ReportsAllBranches);
            if (error is not null) return error;
            var top = new Dictionary<string, TopProductDto>();
            await EachSource(db, context, registry, business, branchId, async (sdb, branches, _, _) =>
            {
                var (_, _, start, end) = await ReportEndpoints.Period(sdb, from, to, ct);
                var ids = branches.Select(b => b.Id).ToList();
                var found = await sdb.OrderLines.AsNoTracking()
                    .Where(l => l.Order!.Status == OrderStatus.Completed && l.Order.PaidAt >= start && l.Order.PaidAt < end && ids.Contains(l.Order.BranchId))
                    .GroupBy(l => new { l.Product!.Sku, l.Product.Name, l.Product.Category })
                    .Select(g => new { g.Key.Sku, g.Key.Name, g.Key.Category, Quantity = g.Sum(l => l.Quantity), Amount = g.Sum(l => l.Quantity * l.UnitPrice - l.PromoDiscount) })
                    .ToListAsync(ct);
                foreach (var t in found)
                    top[t.Sku] = top.TryGetValue(t.Sku, out var x) ? x with { Quantity = x.Quantity + t.Quantity, Amount = x.Amount + t.Amount } : new TopProductDto(t.Sku, t.Name, t.Category, t.Quantity, t.Amount);
            }, ct);
            return Results.Ok(top.Values.OrderByDescending(t => t.Amount).Take(20).ToList());
        });
    }

    /// <summary>A business's branch is named by the business; a business with several branches adds the branch.</summary>
    static string Label(string business, Branch b, int count) =>
        business == "" ? b.Name : count > 1 ? $"{business} - {b.Name}" : business;

    /// <summary>
    /// Runs <paramref name="body"/> over the books a head-office report reads: this database's own branches (all, or the one asked
    /// for), or at head office in multi mode each open business's own database, one at a time. A business that cannot be reached is
    /// skipped and its name returned, so one bad database never blanks the report. shortcut: sequential and uncached, add parallelism
    /// and a one-minute cache when there are more than about 20 businesses.
    /// </summary>
    static async Task<List<string>> EachSource(AppDb db, TenantContext context, TenantRegistry registry, string? business, int? branchId,
        Func<AppDb, List<Branch>, string, string, Task> body, CancellationToken ct)
    {
        var unavailable = new List<string>();
        if (!registry.Multi || !context.IsHq)
        {
            var branches = db.Branches.AsNoTracking().OrderBy(b => b.Name).AsQueryable();
            if (branchId is { } only) branches = branches.Where(b => b.Id == only);
            await body(db, await branches.ToListAsync(ct), "", "");
            return unavailable;
        }
        foreach (var t in await registry.AllAsync(ct))
        {
            if (t.IsHq || !t.IsActive || (!string.IsNullOrEmpty(business) && !string.Equals(t.Code, business, StringComparison.OrdinalIgnoreCase))) continue;
            try
            {
                await registry.EnsureReadyAsync(t, ct);
                await using var tdb = registry.Open(t);
                var name = (await BusinessSettings.Load(tdb, ct)).BusinessName;
                await body(tdb, await tdb.Branches.AsNoTracking().OrderBy(b => b.Id).ToListAsync(ct), t.Code, string.IsNullOrWhiteSpace(name) ? t.Name : name);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                unavailable.Add(t.Name);
            }
        }
        return unavailable;
    }

    /// <summary>The catalogue editors: any of the price or stock-level permissions; another branch (or all) needs a permission over any branch.</summary>
    static async Task<IResult?> CatalogAccess(AppDb db, ClaimsPrincipal user, int? branchId, bool remote, CancellationToken ct)
    {
        var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.PricingManage, Perm.PricingManageOwn, Perm.StockLevelsManage);
        if (error is not null) return error;
        if (await Authz.HasAsync(db, user, Perm.PricingManage, ct) || await Authz.HasAsync(db, user, Perm.StockLevelsManage, ct)) return null;
        if (!remote && branchId == me!.BranchId) return null;
        return Results.Problem("Your role may only work on this branch.", statusCode: StatusCodes.Status403Forbidden);
    }

    /// <summary>Any branch's price needs pricing.manage; this branch's own price is enough with pricing.manage.own.</summary>
    static async Task<IResult?> PriceAccess(AppDb db, ClaimsPrincipal user, int branchId, bool remote, CancellationToken ct)
    {
        var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.PricingManage, Perm.PricingManageOwn);
        if (error is not null) return error;
        if (await Authz.HasAsync(db, user, Perm.PricingManage, ct) || (!remote && me!.BranchId == branchId)) return null;
        return Results.Problem("Your role may only change this branch's own prices.", statusCode: StatusCodes.Status403Forbidden);
    }

    static async Task<IResult?> Apply(AppDb hq, AppDb db, ClaimsPrincipal user, Branch branch, BranchRequest req, CancellationToken ct)
    {
        var code = (req.Code ?? "").Trim().ToUpperInvariant();
        var name = (req.Name ?? "").Trim();
        if (code.Length is 0 or > 32) return Bad("Enter a branch code of up to 32 characters.");
        if (name.Length is 0 or > 120) return Bad("Enter a branch name of up to 120 characters.");
        if (await db.Branches.AnyAsync(b => b.Code == code && b.Id != branch.Id, ct)) return Bad("Another branch already has this code.");
        if (req.PlanWidth < 0 || req.PlanHeight < 0) return Bad("The floor plan size cannot be negative.");

        var birCode = string.IsNullOrWhiteSpace(req.BirBranchCode) ? "00000" : req.BirBranchCode.Trim();
        if (birCode.Length != 5 || !birCode.All(char.IsAsciiDigit)) return Bad("The BIR branch code is 5 digits, for example 00000 or 00001.");

        if (req.GeoRadiusM is < 50 or > 2000) return Bad("The sign-in radius is between 50 and 2,000 metres.");
        if (req.GeoEnabled && (req.GeoLat is not { } la || req.GeoLng is not { } lo || !Geo.Valid(la, lo)))
            return Bad("Pin the branch on the map before turning the sign-in area on.");

        var footer = string.IsNullOrWhiteSpace(req.FooterText) ? null : req.FooterText.Trim();
        if (footer is { Length: > 300 }) return Bad("The footer can be up to 300 characters.");
        if (footer != branch.FooterText && !await Authz.HasAsync(hq, user, Perm.InvoiceBranchManage, ct))
            return Results.Problem("Your role may not change a branch's invoice footer.", statusCode: StatusCodes.Status403Forbidden);

        branch.Code = code;
        branch.Name = name;
        branch.City = (req.City ?? "").Trim();
        branch.TerminalCode = (req.TerminalCode ?? "").Trim();
        branch.PickupPoint = (req.PickupPoint ?? "").Trim();
        branch.Address = (req.Address ?? "").Trim();
        branch.PlanWidth = req.PlanWidth;
        branch.PlanHeight = req.PlanHeight;
        branch.IsActive = req.IsActive;
        branch.FooterText = footer;
        branch.BirBranchCode = birCode;
        (branch.GeoEnabled, branch.GeoRadiusM) = (req.GeoEnabled, req.GeoRadiusM);
        if (req.GeoLat is { } glat && req.GeoLng is { } glng && Geo.Valid(glat, glng)) (branch.GeoLat, branch.GeoLng) = (glat, glng);
        else (branch.GeoLat, branch.GeoLng) = (null, null);
        return null;
    }

    static IResult Bad(string message) => Results.Problem(message, statusCode: StatusCodes.Status400BadRequest);
}

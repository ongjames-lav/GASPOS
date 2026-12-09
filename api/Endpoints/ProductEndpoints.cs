using System.Security.Claims;
using System.Text;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Catalogue maintenance for managers and admins: create, price, retire and count stock from the app,
/// and export the catalogue and stock as the same CSV the import reads back.
/// </summary>
public static class ProductEndpoints
{
    static int BranchOf(ClaimsPrincipal user) => int.Parse(user.FindFirstValue("branchId")!);

    /// <summary>The business's branch asked for, or its first; 0 when the one asked for does not exist.</summary>
    static async Task<int> BusinessBranchAsync(AppDb db, int? branch, CancellationToken ct) =>
        branch is { } id
            ? await db.Branches.Where(b => b.Id == id).Select(b => b.Id).FirstOrDefaultAsync(ct)
            : await db.Branches.OrderBy(b => b.Id).Select(b => b.Id).FirstOrDefaultAsync(ct);

    /// <summary>At or below this many on hand (and above none) a product with no minimum of its own is running low; the low-stock report's default too.</summary>
    internal const int LowStock = 5;

    /// <summary>Out, low and over, at one branch. Nothing recorded at the branch counts as none on hand.</summary>
    internal static (System.Linq.Expressions.Expression<Func<Product, bool>> Out, System.Linq.Expressions.Expression<Func<Product, bool>> Low, System.Linq.Expressions.Expression<Func<Product, bool>> Over)
        StockPredicates(int branchId) =>
    (
        p => (p.Inventory.Where(i => i.BranchId == branchId).Sum(i => (int?)i.Quantity) ?? 0) <= 0,
        p => p.Inventory.Where(i => i.BranchId == branchId).Sum(i => (int?)i.Quantity) > 0
          && p.Inventory.Where(i => i.BranchId == branchId).Sum(i => (int?)i.Quantity)
             < (p.BranchLevels.Where(l => l.BranchId == branchId).Select(l => l.MinStock).FirstOrDefault() ?? p.MinStock ?? LowStock + 1),
        p => (p.BranchLevels.Where(l => l.BranchId == branchId).Select(l => l.MaxStock).FirstOrDefault() ?? p.MaxStock) != null
          && p.Inventory.Where(i => i.BranchId == branchId).Sum(i => (int?)i.Quantity)
             > (p.BranchLevels.Where(l => l.BranchId == branchId).Select(l => l.MaxStock).FirstOrDefault() ?? p.MaxStock)
    );

    public static void MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/manage/products").ManagedByHeadOffice("/stock");

        // One page of the catalogue with this branch's counts. "stock" is "low" or "out"; Low and Out count the
        // same search ignoring that filter, so the filter chips can show how many each would list.
        // With a business named (head office, separate-businesses mode) the page is that business's own catalogue and its first branch's counts.
        group.MapGet("", async (string? q, bool? includeInactive, string? category, string? stock, int? page, int? size, string? business, int? branch,
            ClaimsPrincipal user, AppDb hq, TenantContext context, TenantRegistry registry, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(hq, user, ct, Perm.ProductsManage) is { } deny) return deny;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            var branchId = target.Remote ? await BusinessBranchAsync(db, branch, ct) : BranchOf(user);

            var query = db.Products.AsNoTracking().Where(p => !p.FuelOnly);
            if (includeInactive != true) query = query.Where(p => p.IsActive);
            if (!string.IsNullOrWhiteSpace(category)) query = query.Where(p => p.Category == category);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                query = query.Where(p => p.Name.Contains(term) || p.Sku.Contains(term) || p.Barcode.Contains(term) || p.Category.Contains(term));
            }

            var (isOut, isLow, isOver) = StockPredicates(branchId);
            var low = await query.CountAsync(isLow, ct);
            var none = await query.CountAsync(isOut, ct);
            if (stock == "low") query = query.Where(isLow);
            else if (stock == "out") query = query.Where(isOut);
            else if (stock == "over") query = query.Where(isOver);

            var total = await query.CountAsync(ct);
            var take = Math.Clamp(size ?? 50, 1, 200);
            var rows = await query.OrderBy(p => p.Name).ThenBy(p => p.Id)
                .Skip((Math.Max(page ?? 1, 1) - 1) * take).Take(take)
                // The count on this branch's shelf; null when the branch keeps no record of the product.
                .Select(p => new ProductRowDto(p.Id, p.Sku, p.Name, p.Category, p.Price, p.Cost, p.Barcode, p.Unit, p.IsActive,
                    p.Inventory.Where(i => i.BranchId == branchId).Sum(i => (int?)i.Quantity), p.ImageUrl, p.TaxClassId, p.MinStock, p.MaxStock))
                .ToListAsync(ct);

            return Results.Ok(new ProductListDto(total, rows, low, none));
        });

        group.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            var product = await Load(db, id, ct);
            return product is null ? Results.NotFound() : Results.Ok(await ToAdminDto(db, product, BranchOf(user), ct));
        });

        group.MapPost("", async (ProductWriteRequest req, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            if (string.IsNullOrWhiteSpace(req.Sku)) req = req with { Sku = await NextSkuAsync(db, req.Category, ct) };
            if (await Check(req, null, db, ct) is { } problem) return problem;

            var product = new Product();
            Fill(db, product, req);
            db.Products.Add(product);
            await CategoryEndpoints.EnsureAsync(db, [product.Category], ct);
            await db.SaveChangesAsync(ct);

            AuditLog.Add(db, user, "ProductCreated", "Product", product.Id.ToString(), null, Snapshot(product));
            await db.SaveChangesAsync(ct);

            var saved = await Load(db, product.Id, ct);
            return Results.Created($"/api/manage/products/{product.Id}", await ToAdminDto(db, saved!, BranchOf(user), ct));
        });

        group.MapPut("/{id:int}", async (int id, ProductWriteRequest req, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            var product = await Load(db, id, ct, track: true);
            if (product is null) return Results.NotFound();
            if (await Check(req, id, db, ct) is { } problem) return problem;

            var old = Snapshot(product);
            Fill(db, product, req);
            await CategoryEndpoints.EnsureAsync(db, [product.Category], ct);
            AuditLog.Add(db, user, "ProductUpdated", "Product", id.ToString(), old, Snapshot(product));
            await db.SaveChangesAsync(ct);

            return Results.Ok(await ToAdminDto(db, product, BranchOf(user), ct));
        });

        // Sets the count of one stock row at the caller's branch (a stock take, a delivery, a write-off).
        group.MapPost("/{id:int}/stock", async (int id, StockAdjustRequest req, string? business, int? branch, ClaimsPrincipal user, AppDb hq, TenantContext context, TenantRegistry registry, QueueSignals signals, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(hq, user, ct, Perm.ProductsManage) is { } deny) return deny;
            if (string.IsNullOrWhiteSpace(req.Reason))
                return Results.Problem("Say why the count changed (stock take, delivery, damaged...).", statusCode: StatusCodes.Status400BadRequest);
            if (req.Quantity is < 0 or > 1_000_000)
                return Results.Problem("The count must be between 0 and 1,000,000.", statusCode: StatusCodes.Status400BadRequest);

            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;
            var product = await Load(db, id, ct);
            if (product is null) return Results.NotFound();

            var variant = "";
            if (!string.IsNullOrWhiteSpace(req.Variant))
            {
                var choice = Catalogue.ChoiceOf(req.Variant);
                var (encoded, error) = Catalogue.Resolve(product, choice);
                if (error is not null || choice.Count != product.Options.Count)
                    return Results.Problem(error ?? "Name every option of the variant.", statusCode: StatusCodes.Status400BadRequest);
                variant = encoded;
            }

            var branchId = target.Remote ? await BusinessBranchAsync(db, branch, ct) : BranchOf(user);
            if (branchId == 0) return Results.Problem("Unknown branch.", statusCode: StatusCodes.Status400BadRequest);
            var rows = await db.Inventory.Where(i => i.ProductId == id && i.BranchId == branchId).ToListAsync(ct);
            var row = rows.FirstOrDefault(i => i.Variant == variant);
            var whole = rows.FirstOrDefault(i => i.Variant == "");

            // A branch counts a product either as a whole or per variant; mixing would hide one of the two.
            if (variant == "" && rows.Any(i => i.Variant != ""))
                return Results.Problem("This product is counted per variant here; set a variant's count.", statusCode: StatusCodes.Status400BadRequest);
            if (variant != "" && whole is { Quantity: > 0 })
                return Results.Problem("This product is counted as a whole here; set that count to 0 before counting variants.", statusCode: StatusCodes.Status400BadRequest);
            if (variant != "" && whole is not null) db.Inventory.Remove(whole);

            var old = row?.Quantity;
            if (row is null) db.Inventory.Add(row = new Inventory { ProductId = id, BranchId = branchId, Variant = variant, Quantity = req.Quantity });
            else row.Quantity = req.Quantity;

            target.Audit("StockAdjusted", "Product", id.ToString(),
                new { variant, quantity = old, branchId }, new { variant, quantity = req.Quantity, branchId }, req.Reason.Trim());
            await target.SaveAsync(ct);
            await Backorders.FillAsync(db, signals, branchId, ct); // new stock goes to the advance orders waiting for it

            return Results.Ok(RowDto(row));
        });

        // Where a stock row sits at the caller's branch: zone, bay and map pin. The count is left as it is.
        group.MapPut("/{id:int}/location", async (int id, ProductLocationRequest req, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            static IResult Bad(string text) => Results.Problem(text, statusCode: StatusCodes.Status400BadRequest);

            var product = await Load(db, id, ct);
            if (product is null) return Results.NotFound();

            var variant = "";
            if (!string.IsNullOrWhiteSpace(req.Variant))
            {
                var choice = Catalogue.ChoiceOf(req.Variant);
                var (encoded, error) = Catalogue.Resolve(product, choice);
                if (error is not null || choice.Count != product.Options.Count) return Bad(error ?? "Name every option of the variant.");
                variant = encoded;
            }

            var branchId = BranchOf(user);
            var branch = await db.Branches.AsNoTracking().SingleAsync(b => b.Id == branchId, ct);
            var aisle = req.Aisle?.Trim() ?? "";
            if (aisle.Length > 80) return Bad("The bay can be up to 80 characters.");
            if ((req.PinX is null) != (req.PinY is null)) return Bad("A pin needs both its across and its down position.");
            if (req.PinX is { } px && (px < 0 || px > branch.PlanWidth || req.PinY! < 0 || req.PinY > branch.PlanHeight)) return Bad("The pin is outside the room.");
            if (req.ZoneId is { } zoneId && !await db.FloorZones.AnyAsync(z => z.Id == zoneId && z.BranchId == branchId, ct)) return Bad("That zone is not on this branch's plan.");

            var rows = await db.Inventory.Where(i => i.ProductId == id && i.BranchId == branchId).ToListAsync(ct);
            var row = rows.FirstOrDefault(i => i.Variant == variant);
            if (row is null)
            {
                if (rows.Count > 0) return Bad("Set its count first.");
                db.Inventory.Add(row = new Inventory { ProductId = id, BranchId = branchId, Variant = variant, Quantity = 0 });
            }

            var old = new { row.Aisle, row.ZoneId, row.PinX, row.PinY };
            row.Aisle = aisle; row.ZoneId = req.ZoneId; row.PinX = req.PinX; row.PinY = req.PinY;
            AuditLog.Add(db, user, "StockLocationChanged", "Product", id.ToString(), old, new { variant, row.Aisle, row.ZoneId, row.PinX, row.PinY, branchId });
            await db.SaveChangesAsync(ct);
            return Results.Ok(RowDto(row));
        });

        group.MapPost("/{id:int}/image", async (int id, HttpRequest http, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            var (data, problem) = await ReadImageAsync(http, ct);
            if (problem is not null) return problem;
            var product = await Load(db, id, ct, track: true);
            if (product is null) return Results.NotFound();

            await SaveImageAsync(db, user, product, data!, ct);
            return Results.Ok(await ToAdminDto(db, product, BranchOf(user), ct));
        }).DisableAntiforgery(); // the session cookie is SameSite=Strict, so a cross-site form cannot carry it

        // Bulk photos: the file name (without extension) is the product's SKU or barcode.
        group.MapPost("/images", async (HttpRequest http, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            var (data, problem) = await ReadImageAsync(http, ct);
            if (problem is not null) return problem;

            var code = Path.GetFileNameWithoutExtension(http.Form.Files["file"]!.FileName).Trim();
            var product = code == "" ? null
                : await db.Products.SingleOrDefaultAsync(p => p.Sku == code, ct)
                  ?? await db.Products.FirstOrDefaultAsync(p => p.Barcode == code, ct);
            if (product is null)
                return Results.Problem($"No product has SKU or barcode \"{code}\".", statusCode: StatusCodes.Status404NotFound);

            await SaveImageAsync(db, user, product, data!, ct);
            return Results.Ok(new { product.Id, product.Sku, product.Name, product.ImageUrl });
        }).DisableAntiforgery();

        group.MapDelete("/{id:int}/image", async (int id, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;
            var product = await Load(db, id, ct, track: true);
            if (product is null) return Results.NotFound();

            await db.ProductImages.Where(i => i.ProductId == id).ExecuteDeleteAsync(ct);
            product.ImageUrl = "";
            AuditLog.Add(db, user, "ProductImageRemoved", "Product", id.ToString(), null, null);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await ToAdminDto(db, product, BranchOf(user), ct));
        });

        // Anyone may see a product photo (the showroom shows them to customers); the version in the URL makes it immutable.
        app.MapGet("/api/product-images/{id:int}", async (int id, HttpContext http, AppDb db, CancellationToken ct) =>
        {
            var image = await db.ProductImages.AsNoTracking().SingleOrDefaultAsync(i => i.ProductId == id, ct);
            if (image is null) return Results.NotFound();
            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            return Results.File(image.Data, image.ContentType);
        }).AllowAnonymous();

        // The same shape the import reads, so an exported file can be edited in a spreadsheet and loaded back.
        app.MapGet("/api/export/products", async (ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;

            var products = await db.Products.AsNoTracking().Include(p => p.Attributes).Include(p => p.Options)
                .AsSplitQuery().OrderBy(p => p.Id).ToListAsync(ct);
            var attributes = products.SelectMany(p => p.Attributes.OrderBy(a => a.Sort)).Select(a => a.Name).Distinct().ToList();
            var options = products.SelectMany(p => p.Options.OrderBy(o => o.Sort)).Select(o => o.Name).Distinct().ToList();

            var csv = new StringBuilder();
            AppendRow(csv, ["sku", "name", "category", "price", "image", "barcode", "unit", "cost", "active", "description", "rooms",
                .. attributes.Select(a => "attr:" + a), .. options.Select(o => "opt:" + o)]);
            const string imagePrefix = "/img/products/";
            foreach (var p in products)
                AppendRow(csv, [p.Sku, p.Name, p.Category, p.Price.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    p.ImageUrl.StartsWith(imagePrefix) ? p.ImageUrl[imagePrefix.Length..] : "",
                    p.Barcode, p.Unit, p.Cost.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    p.IsActive ? "yes" : "no", p.Description, p.Rooms,
                    .. attributes.Select(a => p.Attributes.FirstOrDefault(x => x.Name == a)?.Value ?? ""),
                    .. options.Select(o => p.Options.FirstOrDefault(x => x.Name == o)?.Values ?? "")]);
            return Csv(csv, "products.csv");
        });

        app.MapGet("/api/export/stock", async (ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } deny) return deny;

            var rows = await db.Inventory.AsNoTracking().Include(i => i.Product).Include(i => i.Branch).Include(i => i.Zone)
                .OrderBy(i => i.ProductId).ThenBy(i => i.BranchId).ThenBy(i => i.Variant).ToListAsync(ct);
            var csv = new StringBuilder();
            AppendRow(csv, ["sku", "branch", "quantity", "aisle", "zone", "pinX", "pinY", "variant"]);
            foreach (var i in rows)
                AppendRow(csv, [i.Product!.Sku, i.Branch!.Code, i.Quantity.ToString(), i.Aisle, i.Zone?.Name ?? "",
                    i.PinX?.ToString() ?? "", i.PinY?.ToString() ?? "", i.Variant]);
            return Csv(csv, "stock.csv");
        });
    }

    // ---------------------------------------------------------------- helpers

    static Task<Product?> Load(AppDb db, int id, CancellationToken ct, bool track = false)
    {
        var query = db.Products.Include(p => p.Attributes).Include(p => p.Options).AsSplitQuery();
        return (track ? query : query.AsNoTracking()).SingleOrDefaultAsync(p => p.Id == id, ct);
    }

    const int MaxImageBytes = 2 * 1024 * 1024;

    /// <summary>The uploaded "file", checked by its bytes like the logo (PNG, JPEG or WebP; never SVG).</summary>
    static async Task<(byte[]? Data, IResult? Problem)> ReadImageAsync(HttpRequest http, CancellationToken ct)
    {
        IResult Bad(string text) => Results.Problem(text, statusCode: StatusCodes.Status400BadRequest);
        var file = http.HasFormContentType ? (await http.ReadFormAsync(ct)).Files["file"] : null;
        if (file is null || file.Length == 0) return (null, Bad("Choose an image file."));
        if (file.Length > MaxImageBytes) return (null, Bad("A photo must be 2 MB or smaller."));

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var data = buffer.ToArray();
        return SettingsEndpoints.ImageType(data) is null ? (null, Bad("A photo must be a PNG, JPEG or WebP image.")) : (data, null);
    }

    /// <summary>Stores the photo and points the product at it; <paramref name="product"/> must be tracked.</summary>
    static async Task SaveImageAsync(AppDb db, ClaimsPrincipal user, Product product, byte[] data, CancellationToken ct)
    {
        var image = await db.ProductImages.SingleOrDefaultAsync(i => i.ProductId == product.Id, ct);
        if (image is null) db.ProductImages.Add(image = new ProductImage { ProductId = product.Id });
        image.Data = data;
        image.ContentType = SettingsEndpoints.ImageType(data)!;
        image.UpdatedAt = DateTime.UtcNow;
        var old = product.ImageUrl;
        product.ImageUrl = $"api/product-images/{product.Id}?v={image.UpdatedAt.Ticks}";
        AuditLog.Add(db, user, "ProductImageUploaded", "Product", product.Id.ToString(), new { imageUrl = old }, new { image.ContentType, bytes = data.Length });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// A SKU for a product saved without one: the category's initials and the next free number ("CL-0042"),
    /// counting only SKUs this scheme made, so imported SKUs never clash with it.
    /// </summary>
    internal static async Task<string> NextSkuAsync(AppDb db, string? category, CancellationToken ct)
    {
        var initials = new string((category ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => char.ToUpperInvariant(w[0])).Where(char.IsAsciiLetterOrDigit).Take(3).ToArray());
        var prefix = (initials == "" ? "P" : initials) + "-";
        var taken = await db.Products.Where(p => p.Sku.StartsWith(prefix)).Select(p => p.Sku).ToListAsync(ct);
        var next = taken.Select(s => int.TryParse(s[prefix.Length..], out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1;
        return prefix + next.ToString("D4");
    }

    static object Snapshot(Product p) => new { p.Sku, p.Name, p.Category, p.Price, p.Cost, p.Barcode, p.Unit, p.TaxClassId, Active = p.IsActive, p.MinStock, p.MaxStock };

    internal static string VariantLabel(string variant) => string.Join(" • ", Catalogue.Decode(variant).Select(c => c.Value));

    static async Task<ProductAdminDto> ToAdminDto(AppDb db, Product p, int branchId, CancellationToken ct)
    {
        var stock = await db.Inventory.AsNoTracking().Where(i => i.ProductId == p.Id && i.BranchId == branchId)
            .OrderBy(i => i.Variant).ToListAsync(ct);
        var elsewhere = await db.Inventory.AsNoTracking().Where(i => i.ProductId == p.Id && i.BranchId != branchId)
            .GroupBy(i => i.Branch!.Name).OrderBy(g => g.Key)
            .Select(g => new BranchStockDto(g.Key, g.Sum(i => i.Quantity))).ToListAsync(ct);
        return new ProductAdminDto(
            p.Id, p.Sku, p.Name, p.Category, p.Price, p.Cost, p.Barcode, p.Unit, p.TaxClassId, p.IsActive, p.Description,
            string.Join("\n", p.Attributes.OrderBy(a => a.Sort).Select(a => $"{a.Name}: {a.Value}")),
            string.Join("\n", p.Options.OrderBy(o => o.Sort).Select(o => $"{o.Name}: {o.Values}")),
            stock.Select(RowDto).ToList(), p.ImageUrl, elsewhere, p.MinStock, p.MaxStock);
    }

    static StockRowDto RowDto(Inventory i) => new(i.Variant, VariantLabel(i.Variant), i.Quantity, i.Aisle, i.ZoneId, i.PinX, i.PinY);

    /// <summary>The checks both create and update share; <paramref name="selfId"/> is the product being edited.</summary>
    static async Task<IResult?> Check(ProductWriteRequest r, int? selfId, AppDb db, CancellationToken ct)
    {
        IResult Bad(string text) => Results.Problem(text, statusCode: StatusCodes.Status400BadRequest);
        IResult Clash(string text) => Results.Problem(text, statusCode: StatusCodes.Status409Conflict);

        var sku = r.Sku?.Trim() ?? "";
        var barcode = r.Barcode?.Trim() ?? "";
        if (sku == "" || sku.Length > 48) return Bad("The SKU is required (up to 48 characters).");
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 160) return Bad("The name is required (up to 160 characters).");
        if ((r.Category?.Trim().Length ?? 0) > 60) return Bad("The category is too long (max 60).");
        if (barcode.Length > 64) return Bad("The barcode is too long (max 64).");
        var unit = string.IsNullOrWhiteSpace(r.Unit) ? "PC" : r.Unit.Trim().ToUpperInvariant();
        if (unit == "L" || !await db.UnitsOfMeasure.AnyAsync(u => u.Code == unit, ct))
            return Bad("Choose a merchandise unit set up under Maintenance → Units of measure.");
        if (r.Price < 0 || r.Price >= 1e13m) return Bad("The price must be 0 or more.");
        if (r.Cost < 0 || r.Cost >= 1e13m) return Bad("The cost must be 0 or more.");
        if (r.MinStock is < 0 or > 1_000_000 || r.MaxStock is < 0 or > 1_000_000) return Bad("The minimum and maximum stock must be between 0 and 1,000,000.");
        if (r.MinStock is { } least && r.MaxStock is { } most && most < least) return Bad("The maximum stock cannot be below the minimum.");
        if ((r.Description?.Length ?? 0) > 4000) return Bad("The description is too long.");

        if (r.TaxClassId is { } taxId && !await db.TaxClasses.AnyAsync(t => t.Id == taxId, ct))
            return Bad("Unknown tax class.");

        // A scanner must resolve to one product, so SKU and barcode are each unique (SKU ignoring case).
        if (await db.Products.AnyAsync(p => p.Sku == sku && p.Id != selfId, ct))
            return Clash($"Another product already uses SKU {sku}.");
        if (barcode != "" && await db.Products.AnyAsync(p => p.Barcode == barcode && p.Id != selfId, ct))
            return Clash($"Another product already uses barcode {barcode}.");

        if (ParseAttributes(r.Attributes, []) is { Error: { } attrError }) return Bad(attrError);
        if (ParseOptions(r.Options) is { Error: { } optError }) return Bad(optError);
        return null;
    }

    static void Fill(AppDb db, Product p, ProductWriteRequest r)
    {
        p.Sku = r.Sku!.Trim();
        p.Name = r.Name!.Trim();
        p.Category = r.Category?.Trim() ?? "";
        p.Price = r.Price;
        p.Cost = r.Cost;
        p.Barcode = r.Barcode?.Trim() ?? "";
        p.Unit = string.IsNullOrWhiteSpace(r.Unit) ? "PC" : r.Unit.Trim().ToUpperInvariant();
        p.TaxClassId = r.TaxClassId;
        p.IsActive = r.Active;
        p.MinStock = r.MinStock;
        p.MaxStock = r.MaxStock;
        p.Description = r.Description?.Trim() ?? "";

        // Replaced as a whole; an attribute keeps whether it shows on the compare sheet when its name is unchanged.
        var attributes = ParseAttributes(r.Attributes, p.Attributes).Items!;
        db.ProductAttributes.RemoveRange(p.Attributes.ToList());
        p.Attributes.Clear();
        foreach (var a in attributes) p.Attributes.Add(a);

        db.ProductOptions.RemoveRange(p.Options.ToList());
        p.Options.Clear();
        foreach (var o in ParseOptions(r.Options).Items!) p.Options.Add(o);
    }

    /// <summary>"Name: Value" lines.</summary>
    static (List<ProductAttribute>? Items, string? Error) ParseAttributes(string? text, IEnumerable<ProductAttribute> existing)
    {
        var items = new List<ProductAttribute>();
        foreach (var line in Lines(text))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0 || colon == line.Length - 1)
                return (null, $"Specification lines look like \"Material: Brass\" (got \"{line}\").");
            var name = line[..colon].Trim();
            if (items.Any(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                return (null, $"The specification \"{name}\" appears twice.");
            items.Add(new ProductAttribute
            {
                Name = name, Value = line[(colon + 1)..].Trim(), Sort = items.Count,
                InCompare = existing.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.InCompare ?? true,
            });
        }
        return (items, null);
    }

    /// <summary>"Name: Value|Value|Value" lines, the choices a customer makes.</summary>
    static (List<ProductOption>? Items, string? Error) ParseOptions(string? text)
    {
        var items = new List<ProductOption>();
        foreach (var line in Lines(text))
        {
            var colon = line.IndexOf(':');
            var name = colon > 0 ? line[..colon].Trim() : "";
            var values = colon > 0 ? line[(colon + 1)..].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
            if (name == "" || values.Length == 0)
                return (null, $"Option lines look like \"Size: S|M|L\" (got \"{line}\").");
            if (name.Contains('|')) return (null, "An option name cannot contain \"|\".");
            if (items.Any(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                return (null, $"The option \"{name}\" appears twice.");
            items.Add(new ProductOption { Name = name, Values = string.Join("|", values), Sort = items.Count });
        }
        return (items, null);
    }

    static IEnumerable<string> Lines(string? text) =>
        (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l != "");

    static void AppendRow(StringBuilder csv, IEnumerable<string> cells) =>
        csv.Append(string.Join(',', cells.Select(c =>
            c.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + c.Replace("\"", "\"\"") + "\"" : c))).Append("\r\n");

    /// <summary>With a byte-order mark, so Excel opens it as UTF-8 and keeps symbols like ₱.</summary>
    static IResult Csv(StringBuilder csv, string fileName) =>
        Results.File([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())], "text/csv; charset=utf-8", fileName);
}

using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>
/// Head office's catalogue copied into a business's own database, matched by SKU (products) or name (the lists), so
/// running it again changes nothing that is already the same. A new product starts at its branch's price at head
/// office (the branch whose code equals the business code) or else the product's own price, and takes min/max likewise;
/// an existing product keeps the price, cost, min/max and retired state head office set on the business.
/// Products the business has that head office does not are left alone. A preview runs the same code without saving.
/// </summary>
public static class Publisher
{
    const int Samples = 8;

    /// <summary>What a publish adds or changes in one business: counts for everything, a few names for what a person will want to check.</summary>
    public sealed record Detail(
        int NewProducts, int ChangedProducts, int UnchangedProducts, List<string> NewSamples, List<string> ChangedSamples,
        List<string> CategoriesAdded, List<string> TaxClassesAdded, int TaxClassesChanged, List<string> GroupsAdded, int GroupsChanged);

    public sealed record Result(string Code, string Name, bool Ok, int Created, int Updated, string? Error, Detail? Detail = null);

    public static async Task<Result> PublishAsync(AppDb hq, TenantInfo tenant, AppDb tdb, bool apply, CancellationToken ct)
    {
        try
        {
            tdb.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
            // No transaction: every step is an upsert, so a run that stops half way is finished by running it again.
            var d = await CopyAsync(hq, tenant.Code, tdb, apply, ct);
            return new Result(tenant.Code, tenant.Name, true, d.NewProducts, d.ChangedProducts + d.UnchangedProducts, null, d);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new Result(tenant.Code, tenant.Name, false, 0, 0, ex.Message);
        }
    }

    static async Task<Detail> CopyAsync(AppDb hq, string code, AppDb tdb, bool apply, CancellationToken ct)
    {
        // Lists first: names are the key, so a rename at head office arrives as a new entry.
        var taxes = await tdb.TaxClasses.ToDictionaryAsync(t => t.Name, StringComparer.OrdinalIgnoreCase, ct);
        var hqTaxes = await hq.TaxClasses.AsNoTracking().ToListAsync(ct);
        List<string> taxAdded = [], groupsAdded = [], categoriesAdded = [];
        int taxChanged = 0, groupsChanged = 0;
        foreach (var t in hqTaxes)
        {
            if (taxes.TryGetValue(t.Name, out var own))
            {
                if (own.Rate != t.Rate) taxChanged++;
                own.Rate = t.Rate;
            }
            else
            {
                tdb.TaxClasses.Add(taxes[t.Name] = new TaxClass { Name = t.Name, Rate = t.Rate });
                taxAdded.Add(t.Name);
            }
        }

        var groups = await tdb.CustomerGroups.ToDictionaryAsync(g => g.Name, StringComparer.OrdinalIgnoreCase, ct);
        foreach (var g in await hq.CustomerGroups.AsNoTracking().ToListAsync(ct))
        {
            if (groups.TryGetValue(g.Name, out var own))
            {
                if (own.DefaultDiscountPercent != g.DefaultDiscountPercent || own.Sort != g.Sort) groupsChanged++;
                own.DefaultDiscountPercent = g.DefaultDiscountPercent;
                own.Sort = g.Sort;
            }
            else
            {
                tdb.CustomerGroups.Add(new CustomerGroup { Name = g.Name, DefaultDiscountPercent = g.DefaultDiscountPercent, Sort = g.Sort });
                groupsAdded.Add(g.Name);
            }
        }

        var categories = (await tdb.Categories.Select(c => c.Name).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var c in await hq.Categories.AsNoTracking().ToListAsync(ct))
            if (categories.Add(c.Name))
            {
                tdb.Categories.Add(new ProductCategory { Name = c.Name });
                categoriesAdded.Add(c.Name);
            }
        if (apply) await tdb.SaveChangesAsync(ct); // tax classes need their ids below

        var hqBranch = await hq.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Code == code, ct);
        var hqSettings = await BusinessSettings.Load(hq, ct);
        var prices = hqBranch is not null && hqSettings.BranchPricing
            ? await hq.BranchPrices.AsNoTracking().Where(p => p.BranchId == hqBranch.Id).ToDictionaryAsync(p => p.ProductId, p => p.Price, ct)
            : [];
        var levels = hqBranch is not null
            ? await hq.BranchStockLevels.AsNoTracking().Where(l => l.BranchId == hqBranch.Id).ToDictionaryAsync(l => l.ProductId, ct)
            : [];
        var hqTaxName = hqTaxes.ToDictionary(t => t.Id, t => t.Name);

        var source = await hq.Products.AsNoTracking().Include(p => p.Attributes).Include(p => p.Options).ToListAsync(ct);
        var images = await hq.ProductImages.AsNoTracking().ToDictionaryAsync(i => i.ProductId, ct);
        var existing = await tdb.Products.Include(p => p.Attributes).Include(p => p.Options).ToDictionaryAsync(p => p.Sku, StringComparer.OrdinalIgnoreCase, ct);
        var ownImages = await tdb.ProductImages.AsNoTracking().ToDictionaryAsync(i => i.ProductId, i => i.UpdatedAt, ct);
        var ownTaxName = taxes.Values.Where(t => t.Id != 0).ToDictionary(t => t.Id, t => t.Name);

        int created = 0, changedCount = 0, unchanged = 0;
        List<string> newSamples = [], changedSamples = [];
        var pairs = new List<(Product Hq, Product Own)>();
        foreach (var p in source)
        {
            var isNew = !existing.TryGetValue(p.Sku, out var own);
            var changes = new List<string>();
            if (isNew)
            {
                tdb.Products.Add(own = new Product { Sku = p.Sku });
                created++;
                if (newSamples.Count < Samples) newSamples.Add($"{p.Sku} {p.Name}");
            }
            else
            {
                if (own!.Name != p.Name) changes.Add("name");
                if (own.Category != p.Category) changes.Add("category");
                if (own.Barcode != p.Barcode) changes.Add("barcode");
                if (own.Unit != p.Unit) changes.Add("unit");
                if (own.Description != p.Description) changes.Add("description");
                var wantTax = p.TaxClassId is int w && hqTaxName.TryGetValue(w, out var wn) ? wn : null;
                var haveTax = own.TaxClassId is int h && ownTaxName.TryGetValue(h, out var hn) ? hn : null;
                if (!string.Equals(wantTax, haveTax, StringComparison.OrdinalIgnoreCase)) changes.Add("tax class");
                if (Sig(own.Attributes.Select(a => $"{a.Name}={a.Value}|{a.Sort}|{a.InCompare}")) != Sig(p.Attributes.Select(a => $"{a.Name}={a.Value}|{a.Sort}|{a.InCompare}"))) changes.Add("specifications");
                if (Sig(own.Options.Select(o => $"{o.Name}={o.Values}|{o.Sort}")) != Sig(p.Options.Select(o => $"{o.Name}={o.Values}|{o.Sort}"))) changes.Add("options");
                if (images.TryGetValue(p.Id, out var hqImage) ? !(ownImages.TryGetValue(own.Id, out var at0) && at0 == hqImage.UpdatedAt) : own.ImageUrl != p.ImageUrl) changes.Add("photo");
                if (changes.Count == 0) unchanged++;
                else
                {
                    changedCount++;
                    if (changedSamples.Count < Samples) changedSamples.Add($"{p.Sku} {p.Name}: {string.Join(", ", changes)}");
                }
            }
            own!.Name = p.Name;
            own.Category = p.Category;
            // What head office set on a business itself (price, cost, min/max, retired) stays: publishing only fills these in for a new product.
            if (isNew)
            {
                own.Price = prices.TryGetValue(p.Id, out var price) ? price : p.Price;
                own.Cost = p.Cost;
                own.IsActive = p.IsActive;
            }
            own.Barcode = p.Barcode;
            own.Unit = p.Unit;
            own.Description = p.Description;
            levels.TryGetValue(p.Id, out var level);
            if (isNew)
            {
                own.MinStock = level?.MinStock ?? p.MinStock;
                own.MaxStock = level?.MaxStock ?? p.MaxStock;
            }
            own.TaxClassId = p.TaxClassId is int tid && hqTaxName.TryGetValue(tid, out var tname) && taxes.TryGetValue(tname, out var tc) ? tc.Id : null;
            tdb.ProductAttributes.RemoveRange(own.Attributes);
            tdb.ProductOptions.RemoveRange(own.Options);
            own.Attributes = [.. p.Attributes.Select(a => new ProductAttribute { Name = a.Name, Value = a.Value, Sort = a.Sort, InCompare = a.InCompare })];
            own.Options = [.. p.Options.Select(o => new ProductOption { Name = o.Name, Values = o.Values, Sort = o.Sort })];
            if (!images.ContainsKey(p.Id)) own.ImageUrl = p.ImageUrl;
            pairs.Add((p, own));
        }

        var detail = new Detail(created, changedCount, unchanged, newSamples, changedSamples, categoriesAdded, taxAdded, taxChanged, groupsAdded, groupsChanged);
        if (!apply) return detail; // a preview: the changes above live only in this context, which is discarded

        await tdb.SaveChangesAsync(ct); // new products need their ids for the photos
        foreach (var (p, own) in pairs)
        {
            if (!images.TryGetValue(p.Id, out var image)) continue;
            if (ownImages.TryGetValue(own.Id, out var at) && at == image.UpdatedAt) continue;
            var row = await tdb.ProductImages.SingleOrDefaultAsync(i => i.ProductId == own.Id, ct);
            if (row is null) tdb.ProductImages.Add(row = new ProductImage { ProductId = own.Id });
            row.Data = image.Data;
            row.ContentType = image.ContentType;
            row.UpdatedAt = image.UpdatedAt;
            own.ImageUrl = $"api/product-images/{own.Id}?v={image.UpdatedAt.Ticks}";
        }
        await tdb.SaveChangesAsync(ct);
        return detail;
    }

    static string Sig(IEnumerable<string> parts) => string.Join("\n", parts.OrderBy(x => x, StringComparer.Ordinal));

    /// <summary>
    /// In multi mode a business's catalogue (products, categories, tax classes, customer groups) comes from head office,
    /// so those writes are refused at a business unless head office switched <c>BranchEditsCatalogue</c> on for it; stock counts stay its own. Does nothing in single mode or at head office.
    /// </summary>
    public static TBuilder ManagedByHeadOffice<TBuilder>(this TBuilder builder, params string[] exceptSuffix) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            if (HttpMethods.IsGet(http.Request.Method) || exceptSuffix.Any(s => http.Request.Path.Value!.EndsWith(s, StringComparison.OrdinalIgnoreCase)))
                return await next(ctx);
            var registry = http.RequestServices.GetRequiredService<TenantRegistry>();
            if (registry.Multi && !http.RequestServices.GetRequiredService<TenantContext>().IsHq
                && !(await BusinessSettings.Load(http.RequestServices.GetRequiredService<AppDb>(), http.RequestAborted)).BranchEditsCatalogue)
                return Results.Problem("The catalogue is managed by head office. Ask head office to change it.", statusCode: StatusCodes.Status403Forbidden);
            return await next(ctx);
        });
}

using System.Globalization;
using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace IlawAtbp.Api.Endpoints;

public static class ImportEndpoints
{
    const string ProductsHeader = "sku,name,category,price,image,rooms,finishes,colortemps,sizes,typology,materials,dimensions,wattage,lumens,cct,cri,dimming,voltage,iprating,leadtime";
    // The two text columns are optional: an older 20-column file still imports and leaves them untouched.
    const string ProductsHeaderWithText = ProductsHeader + ",description,extraspecs";
    // Any other header that starts with these five columns is the generic shape (see GenericColumns).
    const string GenericHeaderStart = "sku,name,category,price,image";
    const string StockHeader = "sku,branch,quantity,aisle,zone,pinx,piny";
    // Optional last column: the option combination the row counts ("Size: M|Colour: Red").
    const string StockHeaderWithVariant = StockHeader + ",variant";
    const string ZonesHeader = "branch,zone,x,y,width,height,sort";

    public static void MapImportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/api/import").ManagedByHeadOffice().MapPost("/products", async (HttpRequest http, AppDb db, QueueSignals signals, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, http.HttpContext.User, ct, Perm.ProductsManage) is { } deny)
                return deny;

            var file = http.Form.Files["file"];
            if (file is null)
                return Results.Problem("Choose a CSV file to import.", statusCode: StatusCodes.Status400BadRequest);

            // shortcut: the whole file is read into memory, fine for a catalogue-sized CSV.
            var rows = new List<string[]>();
            await using (var stream = file.OpenReadStream())
            using (var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true))
            using (var parser = new TextFieldParser(reader) { HasFieldsEnclosedInQuotes = true, Delimiters = [","], TrimWhiteSpace = false })
            {
                try { while (!parser.EndOfData) rows.Add(parser.ReadFields() ?? []); }
                catch (MalformedLineException)
                {
                    return Results.Problem($"The CSV is malformed near line {parser.ErrorLineNumber}.", statusCode: StatusCodes.Status400BadRequest);
                }
            }

            var head = rows.Count == 0 ? [] : rows[0].Select(h => h.Trim().TrimStart('﻿')).ToArray();
            var header = string.Join(',', head.Select(h => h.ToLowerInvariant()));
            var generic = header != ProductsHeader && header != ProductsHeaderWithText
                && (header == GenericHeaderStart || header.StartsWith(GenericHeaderStart + ","));
            var kind = header switch
            {
                ProductsHeader or ProductsHeaderWithText => "products",
                StockHeader or StockHeaderWithVariant => "stock",
                ZonesHeader => "zones",
                _ => generic ? "products" : null,
            };
            if (kind is null)
                return Results.Problem("Unrecognised CSV header.", statusCode: StatusCodes.Status400BadRequest);
            if (generic && GenericColumnError(head) is { } columnError)
                return Results.Problem(columnError, statusCode: StatusCodes.Status400BadRequest);

            // ?preview=true runs the whole import and reports what it would do, but saves nothing.
            var preview = string.Equals(http.Query["preview"], "true", StringComparison.OrdinalIgnoreCase);
            var data = rows.Skip(1).ToList();
            var skipped = new List<ImportSkipDto>();
            var (inserted, updated) = kind switch
            {
                "products" when generic => await GenericProducts(db, head, data, skipped, ct),
                "products" => await Products(db, data, skipped, header == ProductsHeaderWithText, ct),
                "stock" => await Stock(db, data, skipped, ct),
                _ => await Zones(db, data, skipped, ct),
            };

            if (preview) return Results.Ok(new ImportResultDto(kind, inserted, updated, skipped, Preview: true));

            if (kind == "products")
                await CategoryEndpoints.EnsureAsync(db, db.ChangeTracker.Entries<Product>().Select(e => e.Entity.Category), ct);
            await db.SaveChangesAsync(ct);
            await Backorders.FillAsync(db, signals, branchId: null, ct); // counted-in stock goes to the advance orders waiting for it
            return Results.Ok(new ImportResultDto(kind, inserted, updated, skipped));
        }).DisableAntiforgery(); // the session cookie is SameSite=Strict, so a cross-site form cannot carry it
    }

    static string Cell(string[] r, int i) => i >= 0 && i < r.Length ? r[i].Trim() : "";

    // A value over its column's max is reported, never silently cut.
    static string? TooLong(string[] r, params (int Col, string Name, int Max)[] limits)
    {
        foreach (var (col, name, max) in limits)
            if (Cell(r, col).Length > max) return $"{name} is too long (max {max})";
        return null;
    }

    static bool Blank(string[] r) => r.All(string.IsNullOrWhiteSpace);

    static bool Int(string[] r, int i, out int v) =>
        int.TryParse(Cell(r, i), NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

    static async Task<(int, int)> Products(AppDb db, List<string[]> data, List<ImportSkipDto> skipped, bool withText, CancellationToken ct)
    {
        var bySku = await LoadBySku(db, ct);
        int ins = 0, upd = 0;
        for (var n = 0; n < data.Count; n++)
        {
            var r = data[n];
            if (Blank(r)) continue;
            if (TooLong(r, (5, "rooms", 200), (6, "finishes", 500), (7, "colorTemps", 200), (8, "sizes", 200)) is { } tooLong)
            { skipped.Add(new(n + 1, tooLong)); continue; }
            if (Upsert(db, bySku, r, n, skipped, ref ins, ref upd) is not { } p) continue;

            p.Rooms = Cell(r, 5); p.Finishes = Cell(r, 6); p.ColorTemps = Cell(r, 7); p.Sizes = Cell(r, 8);
            p.Typology = Cell(r, 9); p.Materials = Cell(r, 10); p.Dimensions = Cell(r, 11); p.Wattage = Cell(r, 12);
            p.Lumens = Cell(r, 13); p.CctLabel = Cell(r, 14); p.Cri = Cell(r, 15); p.Dimming = Cell(r, 16);
            p.Voltage = Cell(r, 17); p.IpRating = Cell(r, 18); p.LeadTime = Cell(r, 19);
            if (withText) { p.Description = Cell(r, 20); p.ExtraSpecs = Cell(r, 21); }

            // The old file still drives the generic shape: its columns become attributes and options.
            Replace(p.Attributes, Catalogue.LegacyAttributes(p).ToList(), db.ProductAttributes);
            Replace(p.Options, Catalogue.LegacyOptions(p).ToList(), db.ProductOptions);
        }
        return (ins, upd);
    }

    static readonly string[] GenericExtras = ["barcode", "unit", "description", "rooms", "cost", "active"];

    static string? GenericColumnError(string[] head)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in head.Skip(5))
        {
            var name = h.Contains(':') ? h[(h.IndexOf(':') + 1)..].Trim() : "";
            var known = GenericExtras.Contains(h.ToLowerInvariant())
                || (h.StartsWith("attr:", StringComparison.OrdinalIgnoreCase) || h.StartsWith("opt:", StringComparison.OrdinalIgnoreCase)) && name != "";
            if (!known) return $"Unrecognised column '{h}'. Use barcode, unit, cost, active, description, rooms, attr:<name> or opt:<name>.";
            if (!seen.Add(h)) return $"Column '{h}' appears twice.";
        }
        return null;
    }

    /// <summary>
    /// sku,name,category,price,image then any of barcode, unit, description, rooms, attr:Name, opt:Name.
    /// A column that is absent leaves that field alone; attributes/options are replaced only when the file has some.
    /// </summary>
    static async Task<(int, int)> GenericProducts(AppDb db, string[] head, List<string[]> data, List<ImportSkipDto> skipped, CancellationToken ct)
    {
        int Col(string name) => Array.FindIndex(head, h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        var (barcode, unit, description, rooms) = (Col("barcode"), Col("unit"), Col("description"), Col("rooms"));
        var (cost, active) = (Col("cost"), Col("active"));
        var attrs = head.Select((h, i) => (h, i)).Where(x => x.h.StartsWith("attr:", StringComparison.OrdinalIgnoreCase))
            .Select(x => (Name: x.h[5..].Trim(), Col: x.i)).ToList();
        var opts = head.Select((h, i) => (h, i)).Where(x => x.h.StartsWith("opt:", StringComparison.OrdinalIgnoreCase))
            .Select(x => (Name: x.h[4..].Trim(), Col: x.i)).ToList();

        var bySku = await LoadBySku(db, ct);
        int ins = 0, upd = 0;
        for (var n = 0; n < data.Count; n++)
        {
            var r = data[n];
            if (Blank(r)) continue;
            if (TooLong(r, (barcode, "barcode", 64), (unit, "unit", 16), (rooms, "rooms", 200)) is { } tooLong)
            { skipped.Add(new(n + 1, tooLong)); continue; }
            decimal? newCost = null;
            if (Cell(r, cost) != "")
            {
                if (!decimal.TryParse(Cell(r, cost), NumberStyles.Number, CultureInfo.InvariantCulture, out var c) || c < 0 || c >= 1e13m)
                { skipped.Add(new(n + 1, "cost is not a number")); continue; }
                newCost = c;
            }
            bool? newActive = Cell(r, active).ToLowerInvariant() switch
            {
                "yes" or "y" or "true" or "1" => true, "no" or "n" or "false" or "0" => false, _ => null,
            };
            if (Cell(r, active) != "" && newActive is null) { skipped.Add(new(n + 1, "active must be yes or no")); continue; }
            if (Upsert(db, bySku, r, n, skipped, ref ins, ref upd) is not { } p) continue;

            if (newCost is { } costValue) p.Cost = costValue;
            if (newActive is { } activeValue) p.IsActive = activeValue;
            if (barcode >= 0) p.Barcode = Cell(r, barcode);
            if (unit >= 0) p.Unit = Cell(r, unit) == "" ? "pc" : Cell(r, unit);
            if (description >= 0) p.Description = Cell(r, description);
            if (rooms >= 0) p.Rooms = Cell(r, rooms);
            if (attrs.Count > 0)
                // An existing attribute keeps whether it shows on the compare sheet.
                Replace(p.Attributes, attrs.Where(a => Cell(r, a.Col) != "").Select((a, i) =>
                    new ProductAttribute
                    {
                        Name = a.Name, Value = Cell(r, a.Col), Sort = i,
                        InCompare = p.Attributes.FirstOrDefault(x => x.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase))?.InCompare ?? true,
                    }).ToList(), db.ProductAttributes);
            if (opts.Count > 0)
                Replace(p.Options, opts.Where(o => Cell(r, o.Col) != "").Select((o, i) =>
                    new ProductOption { Name = o.Name, Values = Cell(r, o.Col), Sort = i }).ToList(), db.ProductOptions);
        }
        return (ins, upd);
    }

    static Task<Dictionary<string, Product>> LoadBySku(AppDb db, CancellationToken ct) =>
        db.Products.Include(p => p.Attributes).Include(p => p.Options).AsSplitQuery()
            .ToDictionaryAsync(p => p.Sku, StringComparer.OrdinalIgnoreCase, ct);

    /// <summary>The five columns every product file shares; null (with the reason in skipped) when the row is unusable.</summary>
    static Product? Upsert(AppDb db, Dictionary<string, Product> bySku, string[] r, int n, List<ImportSkipDto> skipped, ref int ins, ref int upd)
    {
        var sku = Cell(r, 0);
        if (sku == "") { skipped.Add(new(n + 1, "missing sku")); return null; }
        if (TooLong(r, (0, "sku", 48), (1, "name", 160), (2, "category", 60), (4, "image", 2048 - "/img/products/".Length)) is { } tooLong)
        { skipped.Add(new(n + 1, tooLong)); return null; }
        if (new[] { "/", "\\", "..", "?", "#" }.Any(Cell(r, 4).Contains))
        { skipped.Add(new(n + 1, "image must be a plain file name")); return null; }
        if (Cell(r, 1) == "") { skipped.Add(new(n + 1, "missing name")); return null; }
        if (!decimal.TryParse(Cell(r, 3), NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0 || price >= 1e13m)
        { skipped.Add(new(n + 1, "price is not a number")); return null; }

        if (bySku.TryGetValue(sku, out var p)) upd++;
        else { p = new Product { Sku = sku }; db.Products.Add(p); bySku[sku] = p; ins++; }

        var image = Cell(r, 4);
        p.Name = Cell(r, 1); p.Category = Cell(r, 2); p.Price = price;
        // A blank image leaves the picture alone, so an exported file loads back without clearing photos.
        if (image != "") p.ImageUrl = "/img/products/" + image;
        return p;
    }

    static void Replace<T>(ICollection<T> current, List<T> next, DbSet<T> set) where T : class
    {
        set.RemoveRange(current);
        current.Clear();
        foreach (var item in next) current.Add(item);
    }

    static async Task<(int, int)> Stock(AppDb db, List<string[]> data, List<ImportSkipDto> skipped, CancellationToken ct)
    {
        var branches = await db.Branches.ToDictionaryAsync(b => b.Code, StringComparer.OrdinalIgnoreCase, ct);
        var products = await db.Products.Include(p => p.Options).ToDictionaryAsync(p => p.Sku, StringComparer.OrdinalIgnoreCase, ct);
        var zones = await db.FloorZones.ToDictionaryAsync(z => (z.BranchId, z.Name.ToLowerInvariant()), ct);
        var stock = await db.Inventory.ToDictionaryAsync(i => (i.ProductId, i.BranchId, i.Variant), ct);
        var added = new Dictionary<(int, int, string), Inventory>();
        int ins = 0, upd = 0;
        for (var n = 0; n < data.Count; n++)
        {
            var r = data[n];
            if (Blank(r)) continue;
            var sku = Cell(r, 0); var code = Cell(r, 1); var zoneName = Cell(r, 4);
            if (sku == "") { skipped.Add(new(n + 1, "missing sku")); continue; }
            if (!branches.TryGetValue(code, out var branch)) { skipped.Add(new(n + 1, $"unknown branch code {code}")); continue; }
            if (!products.TryGetValue(sku, out var product)) { skipped.Add(new(n + 1, $"unknown SKU {sku}")); continue; }
            FloorZone? zone = null;
            if (TooLong(r, (3, "aisle", 40), (4, "zone", 60)) is { } tooLong) { skipped.Add(new(n + 1, tooLong)); continue; }
            if (zoneName != "" && !zones.TryGetValue((branch.Id, zoneName.ToLowerInvariant()), out zone))
            { skipped.Add(new(n + 1, $"unknown zone {zoneName} at {branch.Code}")); continue; }
            if (!Int(r, 2, out var qty) || qty < 0) { skipped.Add(new(n + 1, "quantity is not a number")); continue; }
            int? pinX = null, pinY = null;
            if (Cell(r, 5) != "" || Cell(r, 6) != "")
            {
                if (!Int(r, 5, out var x) || !Int(r, 6, out var y)) { skipped.Add(new(n + 1, "pin is not a number")); continue; }
                pinX = x; pinY = y;
            }

            // Checked against the product's options and stored in their order, as order lines store them.
            var variant = "";
            if (Cell(r, 7) != "")
            {
                var choice = Catalogue.ChoiceOf(Cell(r, 7));
                var (encoded, error) = Catalogue.Resolve(product, choice);
                if (error is not null) { skipped.Add(new(n + 1, error)); continue; }
                if (choice.Count != product.Options.Count)
                { skipped.Add(new(n + 1, $"variant must name every option: {string.Join(", ", product.Options.OrderBy(o => o.Sort).Select(o => o.Name))}")); continue; }
                variant = encoded;
            }

            var key = (product.Id, branch.Id, variant);
            if (stock.TryGetValue(key, out var inv) || added.TryGetValue(key, out inv)) upd++;
            else
            {
                inv = new Inventory { ProductId = product.Id, BranchId = branch.Id, Variant = variant };
                db.Inventory.Add(inv);
                added[key] = inv;
                ins++;
            }
            inv.Quantity = qty; inv.Aisle = Cell(r, 3); inv.Zone = zone; inv.PinX = pinX; inv.PinY = pinY;
        }
        return (ins, upd);
    }

    static async Task<(int, int)> Zones(AppDb db, List<string[]> data, List<ImportSkipDto> skipped, CancellationToken ct)
    {
        var branches = await db.Branches.ToDictionaryAsync(b => b.Code, StringComparer.OrdinalIgnoreCase, ct);
        var zones = await db.FloorZones.ToDictionaryAsync(z => (z.BranchId, z.Name.ToLowerInvariant()), ct);
        int ins = 0, upd = 0;
        for (var n = 0; n < data.Count; n++)
        {
            var r = data[n];
            if (Blank(r)) continue;
            var code = Cell(r, 0); var name = Cell(r, 1);
            if (!branches.TryGetValue(code, out var branch)) { skipped.Add(new(n + 1, $"unknown branch code {code}")); continue; }
            if (TooLong(r, (1, "zone", 60)) is { } tooLong) { skipped.Add(new(n + 1, tooLong)); continue; }
            if (name == "") { skipped.Add(new(n + 1, "missing zone")); continue; }
            if (!Int(r, 2, out var x) || !Int(r, 3, out var y) || !Int(r, 4, out var w) || !Int(r, 5, out var h))
            { skipped.Add(new(n + 1, "x, y, width and height must be whole numbers")); continue; }
            _ = Int(r, 6, out var sort);

            if (name == "_plan") { branch.PlanWidth = w; branch.PlanHeight = h; upd++; continue; }

            var key = (branch.Id, name.ToLowerInvariant());
            if (zones.TryGetValue(key, out var z)) upd++;
            else
            {
                z = new FloorZone { BranchId = branch.Id, Name = name };
                db.FloorZones.Add(z);
                zones[key] = z;
                ins++;
            }
            z.X = x; z.Y = y; z.Width = w; z.Height = h; z.SortOrder = sort;
        }
        return (ins, upd);
    }
}

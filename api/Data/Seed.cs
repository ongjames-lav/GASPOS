using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Data;

/// <summary>
/// Creates the schema if missing and loads the showroom baseline: five branches, three
/// staff, the six catalogue fixtures with per-branch stock, twelve clients and a slice
/// of order history including the receipt the returns workflow works against.
///
/// Order money is computed by <see cref="Pricing"/> rather than hardcoded, so seed totals
/// cannot drift from what the API returns at runtime.
/// </summary>
public static class Seed
{
    /// <summary>Public demo PINs. Printed in the README; change before this leaves a dev machine.</summary>
    public const string AssociatePin = "1234";
    public const string CashierPin = "4321";
    public const string ManagerPin = "9999";
    public const string AdminPin = "8888";

    /// <summary>The ilaw atbp. showroom demo; the default, so existing installs and tests are unchanged.</summary>
    public const string IlawProfile = "ilaw";

    /// <summary>One plain store for a new client: a few products, an Admin and a Cashier, no showroom.</summary>
    public const string GenericProfile = "generic";

    /// <summary>A business made by head office: one branch, one admin chosen by head office, no demo data.</summary>
    public const string TenantProfile = "tenant";

    /// <summary>The profile only decides what an empty database is filled with; schema patches always run.</summary>
    public static async Task EnsureSeededAsync(AppDb db, string profile = IlawProfile, TenantSeed? tenant = null, CancellationToken ct = default)
    {
        if (profile is not (IlawProfile or GenericProfile or TenantProfile))
            throw new ArgumentException($"Unknown Seed:Profile '{profile}'. Use '{IlawProfile}' or '{GenericProfile}'.", nameof(profile));

        await db.Database.EnsureCreatedAsync(ct);
        await Schema.EnsureDatabaseSettingsAsync(db, ct);
        await Schema.EnsurePaymentSchemaAsync(db, ct);
        await Schema.EnsureWalkInSchemaAsync(db, ct);
        await Schema.EnsureStockReservationSchemaAsync(db, ct);
        await Schema.EnsureTillSchemaAsync(db, ct);
        await Schema.EnsureStaffManagementSchemaAsync(db, ct);
        await Schema.EnsureBusinessSettingsAsync(db, ct);
        await Schema.EnsureTaxSchemaAsync(db, ct);
        await Schema.EnsureCustomerGroupsAsync(db, ct);
        await Schema.EnsureGenericCatalogueAsync(db, ct);
        await Schema.EnsureStockVariantSchemaAsync(db, ct);
        await Schema.EnsureLogoSchemaAsync(db, ct);
        await Schema.EnsureProductImageSchemaAsync(db, ct);
        await Schema.EnsureProductAdminSchemaAsync(db, ct);
        await Schema.EnsureLoginSchemaAsync(db, ct);
        await Schema.EnsurePromotionSchemaAsync(db, ct);
        await Schema.EnsurePriceRuleSchemaAsync(db, ct);
        await Schema.EnsureCustomerCardSchemaAsync(db, ct);
        await Schema.EnsurePointsSchemaAsync(db, ct);
        await Schema.EnsureTenderSchemaAsync(db, ct);
        await Schema.EnsureStockLevelsSchemaAsync(db, ct);
        await Schema.EnsureDashboardPermissionAsync(db, ct);
        await Schema.EnsureDeliveryReceiptSchemaAsync(db, ct);
        await Schema.EnsureOrderCardSchemaAsync(db, ct);
        await Schema.EnsureRolesTablesAsync(db, ct);
        await Authz.EnsureSystemRolesAsync(db, ct);
        await Schema.FinishRolesSchemaAsync(db, ct);

        if (profile == TenantProfile)
        {
            if (!await db.Branches.AnyAsync(ct))
                await SeedTenantAsync(db, tenant ?? throw new InvalidOperationException("First run requires Bootstrap__Password and a four-digit Bootstrap__Pin."), ct);
        }
        else if (!await db.Products.AnyAsync(ct))
        {
            if (profile == GenericProfile) await SeedGenericAsync(db, ct);
            else await SeedIlawAsync(db, ct);
        }

        // Seed data is written in the old lighting shape; the migration turns it into attributes/options.
        await Schema.MigrateGenericCatalogueAsync(db, ct);
        await Schema.EnsureCategoriesAsync(db, ct);
        // After the profile: the default discounts depend on the currency it set.
        await Schema.EnsureSpecialDiscountsAsync(db, ct);
        await Schema.EnsureInvoiceSchemaAsync(db, ct);
        await Schema.EnsureBirComplianceSchemaAsync(db, ct);
        await Schema.EnsureStockroomSchemaAsync(db, ct);
        await Schema.EnsureAdvanceOrdersSchemaAsync(db, ct);
        // After the stock room patch, which makes the Stockman role this one gives the receive permission to.
        await Schema.EnsureTransferSchemaAsync(db, ct);
        await Schema.EnsureBranchAdminSchemaAsync(db, ct);
        await Schema.EnsureTenantSchemaAsync(db, ct);
        await Schema.EnsureLicensingSchemaAsync(db, ct);
        await Schema.EnsureSessionSchemaAsync(db, ct);
        await Schema.EnsureGeofenceSchemaAsync(db, ct);
        await Schema.EnsureCrossBusinessTransferSchemaAsync(db, ct);
        await Schema.EnsureFloorPlanSchemaAsync(db, ct);
        await Schema.EnsureFuelOperationsSchemaAsync(db, ct);
        await Schema.EnsurePerformanceIndexesAsync(db, ct);
        if (profile == TenantProfile)
            await db.Settings.Where(s => s.ShowroomEnabled || s.QuotesEnabled || s.StockroomEnabled || s.AdvanceOrdersEnabled || s.DrEnabled)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.ShowroomEnabled, false)
                    .SetProperty(x => x.QuotesEnabled, false)
                    .SetProperty(x => x.StockroomEnabled, false)
                    .SetProperty(x => x.AdvanceOrdersEnabled, false)
                    .SetProperty(x => x.DrEnabled, false), ct);
    }

    /// <summary>One business: its settings, its branch, and the admin head office named. No products, no demo staff.</summary>
    static async Task SeedTenantAsync(AppDb db, TenantSeed seed, CancellationToken ct)
    {
        var roles = await Authz.EnsureSystemRolesAsync(db, ct);
        var branch = new Branch
        {
            Code = seed.BranchCode, Name = seed.BranchName, TerminalCode = "Till 1", PickupPoint = "Counter", BirBranchCode = seed.BirBranchCode,
        };
        db.Branches.Add(branch);
        await db.SaveChangesAsync(ct);

        var (pinHash, pinSalt) = PinHasher.Create(seed.AdminPin);
        var (passwordHash, passwordSalt) = PinHasher.Create(seed.AdminPassword);
        db.Associates.Add(new Associate
        {
            EmployeeCode = "EMP-0001", Username = seed.AdminUsername, Name = "Administrator",
            PinHash = pinHash, PinSalt = pinSalt, PasswordHash = passwordHash, PasswordSalt = passwordSalt,
            Role = AssociateRole.Admin, RoleId = roles[AssociateRole.Admin.ToString()], BranchId = branch.Id,
        });
        db.Counters.Add(new Counter { Key = "employee", Value = 1 });
        await db.SaveChangesAsync(ct);

        await db.Settings.Where(s => s.Id == 1).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.BusinessName, seed.BusinessName)
            .SetProperty(x => x.TaxId, seed.TaxId)
            .SetProperty(x => x.VatRegistered, seed.VatRegistered)
            .SetProperty(x => x.ShowroomEnabled, false)
            .SetProperty(x => x.QuotesEnabled, false)
            .SetProperty(x => x.ReceiptFooter, "Thank you!"), ct);
    }

    static async Task SeedIlawAsync(AppDb db, CancellationToken ct)
    {
        var roles = await Authz.EnsureSystemRolesAsync(db, ct);
        var now = DateTime.UtcNow;

        // ---------------------------------------------------------- branches

        var bgc = new Branch { Code = "BGC", Name = "BGC Flagship Showroom", City = "Taguig", TerminalCode = "Terminal 04", PickupPoint = "Counter 2 • Warehouse Release Bay A", PlanWidth = 300, PlanHeight = 150 };
        var meg = new Branch { Code = "MEG", Name = "SM Megamall Showroom", City = "Mandaluyong", TerminalCode = "Terminal 07", PickupPoint = "Counter 1 • Megamall Release Desk" };
        var qc = new Branch { Code = "QC", Name = "QC Main Showroom", City = "Quezon City", TerminalCode = "Terminal 02", PickupPoint = "Counter 3 • QC Dispatch Bay" };
        var mak = new Branch { Code = "MAK", Name = "Makati Showroom", City = "Makati", TerminalCode = "Terminal 05", PickupPoint = "Counter 1 • Makati Release Desk" };
        var ceb = new Branch { Code = "CEB", Name = "Cebu Showroom", City = "Cebu", TerminalCode = "Terminal 09", PickupPoint = "Counter 1 • Cebu Dispatch" };

        db.Branches.AddRange(bgc, meg, qc, mak, ceb);
        await db.SaveChangesAsync(ct);

        // ---------------------------------------------------------- staff

        db.Associates.AddRange(
            NewAssociate("EMP-1042", "rafael", "Rafael M.", AssociatePin, AssociateRole.Associate, bgc, roles),
            NewAssociate("EMP-2001", "liza", "Liza Santos", CashierPin, AssociateRole.Cashier, bgc, roles),
            NewAssociate("EMP-9001", "marisol", "Marisol Cruz", ManagerPin, AssociateRole.Manager, bgc, roles),
            NewAssociate("EMP-9999", "dana", "Dana Reyes", AdminPin, AssociateRole.Admin, bgc, roles));
        await db.SaveChangesAsync(ct);

        var rafael = await db.Associates.SingleAsync(a => a.EmployeeCode == "EMP-1042", ct);

        // ---------------------------------------------------------- catalogue

        var palawan = new Product
        {
            Rooms = "Living|Dining",
            Sku = "ILAW-PLW-40-NAT", Name = "Palawan woven pendant", Category = "Pendant", Price = 4_850m,
            ImageUrl = "/img/palawan.jpg",
            Typology = "Single Pendant",
            Materials = "Handwoven rattan • Internal steel reinforcement",
            Dimensions = "Ø 40cm × H 45cm • Max drop 180cm (fabric cord)",
            Wattage = "24W • Integrated LED", Lumens = "2,100 lm", CctLabel = "3000K Warm White",
            Cri = "92", Dimming = "TRIAC / Trailing Edge", Voltage = "220V–240V, 50/60Hz",
            IpRating = "IP20 (Indoor dry areas)", LeadTime = "14 units in depot",
            Finishes = "Natural Rattan|Smoked Ash", ColorTemps = "2700K Warm|3000K Soft|4000K", Sizes = "40cm|50cm",
        };

        var aura = new Product
        {
            Rooms = "Dining|Living",
            Sku = "ILAW-AUR-12-BRS", Name = "Aura brass chandelier", Category = "Chandeliers", Price = 12_400m,
            ImageUrl = "/img/aura.jpg",
            Typology = "Radial Chandelier",
            Materials = "Solid Brushed Brass • Hand-blown smoked glass",
            Dimensions = "Ø 95cm × H 65cm • Segmented brass downrods (120cm)",
            Wattage = "72W • 6W × 12 G9 LED", Lumens = "5,800 lm", CctLabel = "2700K–4000K Tunable",
            Cri = "95+", Dimming = "0-10V & DALI 2", Voltage = "220V–240V, 50/60Hz",
            IpRating = "IP20 (Indoor dry areas)", LeadTime = "3 units left",
            Finishes = "Brass|Matte Black|Brushed Nickel", ColorTemps = "2700K Warm|3000K Soft|4000K", Sizes = "8-Light|12-Light|16-Light",
        };

        var kawayan = new Product
        {
            Rooms = "Bedroom|Kitchen",
            Sku = "ILAW-KWY-08-ASH", Name = "Kawayan ceiling flush", Category = "Ceiling Lamps", Price = 8_950m,
            ImageUrl = "/img/kawayan.jpg",
            Typology = "Flush Mount",
            Materials = "Brushed teak bezel • Frosted diffused lens",
            Dimensions = "Ø 60cm × H 12cm",
            Wattage = "36W • Integrated LED", Lumens = "3,200 lm", CctLabel = "2700K Warm White",
            Cri = "90", Dimming = "TRIAC", Voltage = "220V–240V, 50/60Hz",
            IpRating = "IP20", LeadTime = "18 units in depot",
            Finishes = "Smoked Ash|Natural Teak", ColorTemps = "2700K Warm|4000K", Sizes = "60cm|80cm",
        };

        var lupa = new Product
        {
            Rooms = "Bedroom|Outdoor",
            Sku = "ILAW-LUP-04-TER", Name = "Lupa terracotta spot", Category = "Table and Floor", Price = 3_200m,
            ImageUrl = "/img/lupa.jpg",
            Typology = "Surface Downlight",
            Materials = "Raw terracotta • Aluminium heatsink",
            Dimensions = "Ø 12cm × H 22cm",
            Wattage = "12W", Lumens = "1,050 lm", CctLabel = "3000K Warm White",
            Cri = "90", Dimming = "Phase dimmable", Voltage = "220V–240V, 50/60Hz",
            IpRating = "IP20", LeadTime = "32 units in depot",
            Finishes = "Raw Terracotta|Matte Charcoal", ColorTemps = "3000K Soft|4000K", Sizes = "Ø 12cm",
        };

        var mayari = new Product
        {
            Rooms = "Living|Dining",
            Sku = "ILAW-MYR-06-WHT", Name = "Mayari grand mobile", Category = "Chandeliers", Price = 16_500m,
            ImageUrl = "/img/mayari.jpg",
            Typology = "Asymmetric Mobile",
            Materials = "Powder-Coated Steel • Matte white triplex opal glass",
            Dimensions = "W 140cm × H 80cm • Aircraft cable suspension (200cm)",
            Wattage = "48W • 8W × 6 E27 LED", Lumens = "4,200 lm", CctLabel = "4000K Neutral Glow",
            Cri = "90", Dimming = "TRIAC / Phase dimmable", Voltage = "220V–240V, 50/60Hz",
            IpRating = "IP20", LeadTime = "Made to order (2 wks)",
            Finishes = "Matte White|Matte Charcoal", ColorTemps = "3000K Soft|4000K", Sizes = "6-Globe|9-Globe",
        };

        var habagat = new Product
        {
            Rooms = "Bedroom|Living",
            Sku = "ILAW-HAB-03-ASH", Name = "Hanging habagat fan", Category = "Ceiling Fans", Price = 6_750m,
            ImageUrl = "/img/habagat.jpg",
            Typology = "Ceiling Fan",
            Materials = "Solid oiled ash • Satin brass hub",
            Dimensions = "Ø 132cm × H 38cm",
            Wattage = "28W motor + 18W LED", Lumens = "1,800 lm", CctLabel = "3000K Warm White",
            Cri = "85", Dimming = "Remote (3-step)", Voltage = "220V–240V, 50/60Hz",
            IpRating = "IP20", LeadTime = "11 units in depot",
            Finishes = "Light Oiled Ash|Walnut", ColorTemps = "3000K Soft|4000K", Sizes = "132cm|152cm",
        };

        db.Products.AddRange(palawan, aura, kawayan, lupa, mayari, habagat);
        await db.SaveChangesAsync(ct);

        db.Inventory.AddRange(
            Stock(palawan, bgc, 6, "Aisle 4, Bay B-12"), Stock(palawan, qc, 14, "Aisle 2, Bay A-04"),
            Stock(palawan, mak, 9, "Aisle 1, Bay C-02"), Stock(palawan, ceb, 4, "Aisle 3, Bay A-01"),

            Stock(aura, bgc, 6, "Aisle 4, Bay B-14"), Stock(aura, qc, 14, "Aisle 2, Bay A-07"),
            Stock(aura, mak, 3, "Aisle 1, Bay C-05"), Stock(aura, ceb, 8, "Aisle 3, Bay A-03"),

            Stock(kawayan, bgc, 18, "Aisle 1, Bay A-02"), Stock(kawayan, qc, 6, "Aisle 3, Bay B-01"),
            Stock(kawayan, mak, 5, "Aisle 2, Bay C-08"), Stock(kawayan, ceb, 2, "Aisle 1, Bay A-05"),

            Stock(lupa, bgc, 32, "Aisle 6, Bay D-03"), Stock(lupa, qc, 20, "Aisle 5, Bay A-09"),
            Stock(lupa, mak, 12, "Aisle 4, Bay B-02"), Stock(lupa, ceb, 6, "Aisle 2, Bay D-01"),

            Stock(mayari, bgc, 2, "Aisle 4, Bay B-20"), Stock(mayari, qc, 3, "Aisle 2, Bay A-11"),
            Stock(mayari, mak, 0, "—"), Stock(mayari, ceb, 1, "Aisle 3, Bay A-06"),

            Stock(habagat, bgc, 11, "Aisle 3, Bay C-01"), Stock(habagat, qc, 7, "Aisle 1, Bay B-06"),
            Stock(habagat, mak, 4, "Aisle 2, Bay C-03"), Stock(habagat, ceb, 3, "Aisle 4, Bay A-02"));
        await db.SaveChangesAsync(ct);

        // ---------------------------------------------------------- BGC floor plan

        FloorZone Zone(string name, int x, int y, int w, int h, int order) =>
            new() { BranchId = bgc.Id, Name = name, X = x, Y = y, Width = w, Height = h, SortOrder = order };
        var zones = new Dictionary<string, FloorZone>
        {
            ["Pendant"] = Zone("Pendants", 12, 12, 80, 55, 0),
            ["Chandeliers"] = Zone("Chandeliers", 100, 12, 90, 55, 1),
            ["Ceiling Fans"] = Zone("Ceiling fans", 198, 12, 90, 55, 2),
            ["Table and Floor"] = Zone("Table & floor", 12, 78, 120, 40, 3),
        };
        db.FloorZones.AddRange(zones.Values);
        db.FloorZones.Add(Zone("Counter", 198, 78, 90, 40, 4));
        await db.SaveChangesAsync(ct);

        // "Ceiling Lamps" (the Kawayan flush) has no zone of its own; it hangs from the ceiling, so it sits with the fans.
        var bgcStock = await db.Inventory.Include(i => i.Product).Where(i => i.BranchId == bgc.Id).ToListAsync(ct);
        foreach (var inv in bgcStock)
        {
            var zone = zones[inv.Product!.Category == "Ceiling Lamps" ? "Ceiling Fans" : inv.Product.Category];
            inv.ZoneId = zone.Id;
            inv.PinX = zone.X + zone.Width / 2;
            inv.PinY = zone.Y + zone.Height / 2;
        }
        await db.SaveChangesAsync(ct);

        // ---------------------------------------------------------- clients

        var sofia = NewCustomer("Arch. Sofia Ramos", CustomerType.Architect, "Ramos Design Workshop",
            "+63 917 555 0192", "sofia@ramosdesign.ph", "Unit 14B, One Bonifacio High Street, BGC, Taguig",
            "244-889-102-000", 10m, "Prefers 2700K warm dim for residential living suites. Confirm lead time before quoting custom brass wall sconces.");
        var maria = NewCustomer("Arch. Maria Santos", CustomerType.Architect, "Studio Arkipelago (BGC Design Center)",
            "+63 917 554 9021", "m.santos@arkipelago.ph", "Unit 14B, One Bonifacio High Street, BGC, Taguig",
            "244-889-102-001", 15m, "Prefers 2700K warm dim for residential living suites. Remind about lead time for 8 custom brass wall sconces.");
        var enrique = NewCustomer("Enrique Zobel de Ayala", CustomerType.Retail, "Residential Project • Forbes Park",
            "+63 918 890 1234", "ez@zobel.ph", "Forbes Park, Makati City", "", 0m, "");
        var mateo = NewCustomer("Engr. Mateo Delgado", CustomerType.Contractor, "Delgado Construction Corp.",
            "+63 920 331 4872", "mateo@delgadocon.com", "Cebu Business Park, Cebu City", "244-771-880-002", 10m, "");
        var mateoCruz = NewCustomer("Engr. Mateo Cruz", CustomerType.Contractor, "Cruz Builders • Cebu Project",
            "+63 917 220 4410", "mcruz@cruzbuilders.ph", "Cebu Business Park, Cebu City", "244-552-119-004", 10m, "");
        var clarissa = NewCustomer("Clarissa Reyes-Aquino", CustomerType.Retail, "Private Residence • Valle Verde",
            "+63 917 882 0451", "clarissa.ra@gmail.com", "Valle Verde 2, Pasig City", "", 0m, "");
        var ramon = NewCustomer("Ar. Ramon Bautista", CustomerType.Contractor, "Bautista & Partners",
            "+63 919 445 7710", "ramon@bautistapartners.ph", "Ortigas Center, Pasig City", "244-330-771-005", 15m, "Hospitality track fixtures.");
        var eduardo = NewCustomer("Arch. Eduardo Santos", CustomerType.Contractor, "Studio Santos",
            "+63 917 842 9910", "eduardo.santos@studiosantos.ph", "Studio Santos, Makati City",
            "244-889-102-003", 15m, "Contractor pricing applied automatically.");
        var angelica = NewCustomer("Maria Angelica Ramos", CustomerType.Retail, "",
            "+63 928 554 1283", "angelica.ramos@gmail.com", "Ayala Alabang, Muntinlupa", "", 0m, "");
        var dcbuilders = NewCustomer("D.C. Builders & Interiors", CustomerType.Contractor, "D.C. Builders & Interiors",
            "+63 908 312 4478", "projects@dcbuilders.ph", "Quezon City", "244-119-882-006", 10m, "");
        var kristine = NewCustomer("Kristine Lim-Teodoro", CustomerType.Retail, "",
            "+63 919 720 1888", "kristine.lt@gmail.com", "Rockwell, Makati City", "", 0m, "");
        var roberto = NewCustomer("Roberto Bautista", CustomerType.Retail, "",
            "+63 947 220 9041", "rbautista@gmail.com", "San Juan City", "", 0m, "");
        var patricia = NewCustomer("Atty. Patricia Lim", CustomerType.Retail, "",
            "+63 917 555 0111", "patricia.lim@limlaw.ph", "Bel-Air, Makati City", "", 0m, "");
        var studioG = NewCustomer("Studio G Architecture (Dave L.)", CustomerType.Architect, "Studio G Architecture",
            "+63 917 660 2201", "dave@studiog.ph", "Bonifacio Global City, Taguig", "244-660-220-007", 10m, "");

        db.Customers.AddRange(sofia, maria, enrique, mateo, mateoCruz, clarissa, ramon, eduardo,
            angelica, dcbuilders, kristine, roberto, patricia, studioG);
        await db.SaveChangesAsync(ct);
        await Schema.BackfillCustomerGroupsAsync(db, ct);

        // ---------------------------------------------------------- order history

        var orders = new List<Order>
        {
            // The active floor order. Totals must land on ₱30,375.00 (₱33,750 less 10%).
            NewOrder("PH-0842", OrderStatus.Draft, rafael, bgc, sofia, Fulfillment.TakeHome,
                now.AddMinutes(-14), Guid.Parse("11111111-1111-1111-1111-000000000842"),
                (palawan, 1, "Natural Rattan", "3000K Soft", "40cm"),
                (aura, 1, "Brass", "2700K Warm", "12-Light"),
                (mayari, 1, "Matte White", "4000K", "6-Globe")),

            NewOrder("PH-0841", OrderStatus.SentToCashier, rafael, bgc, mateoCruz, Fulfillment.Delivery,
                now.AddMinutes(-42), Guid.Parse("11111111-1111-1111-1111-000000000841"),
                (aura, 4, "Brass", "2700K Warm", "12-Light"),
                (mayari, 2, "Matte White", "4000K", "6-Globe"),
                (kawayan, 2, "Smoked Ash", "2700K Warm", "60cm")),

            NewOrder("PH-0840", OrderStatus.Draft, rafael, bgc, studioG, Fulfillment.TakeHome,
                now.AddHours(-1), Guid.Parse("11111111-1111-1111-1111-000000000840"),
                (mayari, 2, "Matte White", "4000K", "6-Globe")),

            NewOrder("PH-0839", OrderStatus.Quote, rafael, bgc, patricia, Fulfillment.TakeHome,
                now.AddHours(-2), Guid.Parse("11111111-1111-1111-1111-000000000839"),
                (palawan, 2, "Natural Rattan", "2700K Warm", "40cm"),
                (kawayan, 1, "Smoked Ash", "2700K Warm", "60cm"),
                (lupa, 3, "Raw Terracotta", "3000K Soft", "Ø 12cm")),

            // Returns source: issued five days ago, inside the seven-day policy window.
            NewOrder("PH-0838", OrderStatus.Completed, rafael, bgc, sofia, Fulfillment.TakeHome,
                now.AddDays(-5), Guid.Parse("11111111-1111-1111-1111-000000000838"),
                (palawan, 2, "Natural Rattan", "2700K Warm", "40cm"),
                (aura, 1, "Brass", "2700K Warm", "12-Light"),
                (kawayan, 1, "Smoked Ash", "2700K Warm", "60cm")),

            NewOrder("PH-0836", OrderStatus.Completed, rafael, bgc, null, Fulfillment.TakeHome,
                now.AddHours(-3), Guid.Parse("11111111-1111-1111-1111-000000000836"),
                (lupa, 1, "Raw Terracotta", "3000K Soft", "Ø 12cm")),

            NewOrder("PH-0792", OrderStatus.Completed, rafael, bgc, maria, Fulfillment.Delivery,
                now.AddDays(-155), Guid.Parse("11111111-1111-1111-1111-000000000792"),
                (lupa, 4, "Raw Terracotta", "3000K Soft", "Ø 12cm"),
                (mayari, 1, "Matte White", "4000K", "6-Globe")),

            NewOrder("PH-0641", OrderStatus.Completed, rafael, bgc, maria, Fulfillment.TakeHome,
                now.AddDays(-220), Guid.Parse("11111111-1111-1111-1111-000000000641"),
                (kawayan, 3, "Natural Teak", "2700K Warm", "60cm"),
                (habagat, 1, "Light Oiled Ash", "3000K Soft", "132cm")),
        };

        foreach (var o in orders.Where(o => o.Status is OrderStatus.Completed or OrderStatus.SentToCashier))
        {
            o.SentAt = o.CreatedAt.AddMinutes(12);
        }

        db.Orders.AddRange(orders);
        await db.SaveChangesAsync(ct);

        // Receipts and the quote expiry need the orders to exist first.
        var byNumber = orders.ToDictionary(o => o.Number);
        byNumber["PH-0838"].ReceiptNumber = "REC-2024-8492";
        byNumber["PH-0836"].ReceiptNumber = "REC-2024-8490";
        byNumber["PH-0841"].ReceiptNumber = "REC-2024-8501";
        byNumber["PH-0792"].ReceiptNumber = "REC-2024-8410";
        byNumber["PH-0641"].ReceiptNumber = "REC-2024-8120";
        byNumber["PH-0839"].ValidUntil = now.AddDays(14);

        // Seeded references occupy 0836–0842, so new orders continue from 0850.
        db.Counters.AddRange(
            new Counter { Key = "order", Value = 850 },
            new Counter { Key = "receipt", Value = 8500 },
            new Counter { Key = "return", Value = 1000 });

        await db.SaveChangesAsync(ct);
    }

    static async Task SeedGenericAsync(AppDb db, CancellationToken ct)
    {
        var roles = await Authz.EnsureSystemRolesAsync(db, ct);
        var store = new Branch { Code = "MAIN", Name = "Main Store", City = "", TerminalCode = "Till 1", PickupPoint = "Counter" };
        db.Branches.Add(store);
        await db.SaveChangesAsync(ct);

        db.Associates.AddRange(
            NewAssociate("EMP-0001", "admin", "Store Admin", AdminPin, AssociateRole.Admin, store, roles),
            NewAssociate("EMP-0002", "cashier", "Store Cashier", CashierPin, AssociateRole.Cashier, store, roles));

        Product Item(string sku, string name, string category, decimal price, string barcode, string unit,
            (string Name, string Value)[] attributes, (string Name, string Values)[]? options = null) => new()
        {
            Sku = sku, Name = name, Category = category, Price = price, Barcode = barcode, Unit = unit,
            Attributes = attributes.Select((a, i) => new ProductAttribute { Name = a.Name, Value = a.Value, Sort = i, InCompare = true }).ToList(),
            Options = (options ?? []).Select((o, i) => new ProductOption { Name = o.Name, Values = o.Values, Sort = i }).ToList(),
        };

        var products = new[]
        {
            Item("TEE-001", "Plain cotton tee", "Apparel", 350m, "4800000000011", "pc",
                [("Material", "Cotton")], [("Size", "S|M|L|XL"), ("Colour", "White|Black|Navy")]),
            Item("MUG-001", "Ceramic mug", "Home", 220m, "4800000000028", "pc", [("Capacity", "350 ml")]),
            Item("RICE-5", "Jasmine rice", "Grocery", 320m, "4800000000035", "bag", [("Weight", "5 kg")]),
            Item("PEN-12", "Gel pens, box of 12", "Stationery", 180m, "4800000000042", "box", [("Ink", "Black")]),
            Item("CABLE-USBC", "USB-C cable", "Electronics", 290m, "4800000000059", "pc", [("Length", "1 m")]),
        };
        db.Products.AddRange(products);
        await db.SaveChangesAsync(ct);

        // The tee is stocked per size and colour; everything else as a whole.
        var tee = products[0];
        db.Inventory.AddRange(products.Skip(1).Select(p => Stock(p, store, 50, "")));
        foreach (var size in tee.Options.First(o => o.Name == "Size").ValueList())
            foreach (var colour in tee.Options.First(o => o.Name == "Colour").ValueList())
            {
                var row = Stock(tee, store, 5, "");
                row.Variant = Catalogue.Encode([("Size", size), ("Colour", colour)]);
                db.Inventory.Add(row);
            }

        // A new client starts from its own name, no showroom, and only the plain customer group.
        await db.Settings.Where(s => s.Id == 1).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.BusinessName, "My Store")
            .SetProperty(x => x.ShowroomEnabled, false)
            .SetProperty(x => x.ReceiptFooter, "Thank you!"), ct);
        await db.CustomerGroups.Where(g => g.Name != "Retail").ExecuteDeleteAsync(ct);

        await db.SaveChangesAsync(ct);
    }

    /// <summary>A demo account: its password is "demo" plus its PIN (demo1234, demo4321...). Change both before real use.</summary>
    static Associate NewAssociate(string code, string username, string name, string pin, AssociateRole role, Branch branch, Dictionary<string, int> roles)
    {
        var (hash, salt) = PinHasher.Create(pin);
        var (passwordHash, passwordSalt) = PinHasher.Create("demo" + pin);
        return new Associate
        {
            EmployeeCode = code,
            Username = username,
            Name = name,
            PinHash = hash,
            PinSalt = salt,
            PasswordHash = passwordHash,
            PasswordSalt = passwordSalt,
            Role = role,
            RoleId = roles[role.ToString()],
            BranchId = branch.Id,
        };
    }

    static Inventory Stock(Product product, Branch branch, int quantity, string aisle) => new()
    {
        ProductId = product.Id,
        BranchId = branch.Id,
        Quantity = quantity,
        Aisle = aisle,
    };

    static Customer NewCustomer(string name, CustomerType type, string company, string mobile, string email,
        string address, string tin, decimal tradeDiscount, string notes) => new()
    {
        Name = name,
        Type = type,
        Company = company,
        Mobile = mobile,
        Email = email,
        Address = address,
        Tin = tin,
        TradeDiscountPercent = tradeDiscount,
        Notes = notes,
        CreatedAt = DateTime.UtcNow.AddDays(-Random.Shared.Next(30, 400)),
    };

    static Order NewOrder(string number, OrderStatus status, Associate associate, Branch branch,
        Customer? customer, Fulfillment fulfillment, DateTime createdAt, Guid clientRef,
        params (Product Product, int Quantity, string Finish, string ColorTemp, string Size)[] lines)
    {
        var order = new Order
        {
            Number = number,
            Status = status,
            ClientRef = clientRef,
            AssociateId = associate.Id,
            BranchId = branch.Id,
            CustomerId = customer?.Id,
            Fulfillment = fulfillment,
            TradeDiscountPercent = customer?.TradeDiscountPercent ?? 0m,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };

        foreach (var (product, quantity, finish, colorTemp, size) in lines)
        {
            order.Lines.Add(new OrderLine
            {
                ProductId = product.Id,
                Quantity = quantity,
                UnitPrice = product.Price,
                TaxRate = 0.12m,
                Finish = finish,
                ColorTemp = colorTemp,
                Size = size,
            });
        }

        // One source of truth for money, including in the seed.
        var totals = Pricing.Calculate(
            order.Lines.Select(l => new PricedLine(l.Quantity, l.UnitPrice, l.TaxRate)),
            order.TradeDiscountPercent, pricesIncludeTax: true);

        order.Subtotal = totals.Subtotal;
        order.Discount = totals.Discount;
        order.Tax = totals.Tax;
        order.Total = totals.Total;

        return order;
    }
}

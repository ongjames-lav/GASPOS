using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Data;

/// <summary>
/// Incremental schema for databases that already exist.
///
/// The project builds its schema with <c>EnsureCreated</c>, which is a no-op once the
/// database is there — so a new entity would silently never appear for anyone who had
/// already run the app. These statements are idempotent, run after EnsureCreated, and are
/// harmless on a fresh database where the model already created everything.
/// </summary>
public static class Schema
{
    public static async Task EnsurePaymentSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Orders', 'PaidAt') IS NULL
                ALTER TABLE dbo.Orders ADD PaidAt datetime2 NULL;

            IF OBJECT_ID('dbo.Payments', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Payments (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Payments PRIMARY KEY,
                    OrderId int NOT NULL,
                    Method int NOT NULL,
                    Amount decimal(18,2) NOT NULL,
                    Tendered decimal(18,2) NOT NULL,
                    ChangeGiven decimal(18,2) NOT NULL,
                    ClientRef uniqueidentifier NOT NULL,
                    ReceivedById int NOT NULL,
                    ReceivedAt datetime2 NOT NULL,
                    CONSTRAINT FK_Payments_Orders_OrderId
                        FOREIGN KEY (OrderId) REFERENCES dbo.Orders (Id) ON DELETE CASCADE,
                    CONSTRAINT FK_Payments_Associates_ReceivedById
                        FOREIGN KEY (ReceivedById) REFERENCES dbo.Associates (Id)
                );

                CREATE UNIQUE INDEX IX_Payments_ClientRef ON dbo.Payments (ClientRef);
                CREATE INDEX IX_Payments_OrderId ON dbo.Payments (OrderId);
                CREATE INDEX IX_Payments_ReceivedById ON dbo.Payments (ReceivedById);
            END;
            """,
            ct);
    }

    /// <summary>Rooms, floor plan, wishlists, client consent and return approver.</summary>
    public static async Task EnsureWalkInSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Products', 'Description') IS NULL
                ALTER TABLE dbo.Products ADD Description nvarchar(max) NOT NULL CONSTRAINT DF_Products_Description DEFAULT '';
            IF COL_LENGTH('dbo.Products', 'ExtraSpecs') IS NULL
                ALTER TABLE dbo.Products ADD ExtraSpecs nvarchar(max) NOT NULL CONSTRAINT DF_Products_ExtraSpecs DEFAULT '';
            IF COL_LENGTH('dbo.Products', 'Rooms') IS NULL
                ALTER TABLE dbo.Products ADD Rooms nvarchar(200) NOT NULL CONSTRAINT DF_Products_Rooms DEFAULT '';
            IF COL_LENGTH('dbo.Branches', 'PlanWidth') IS NULL
                ALTER TABLE dbo.Branches ADD PlanWidth int NOT NULL CONSTRAINT DF_Branches_PlanWidth DEFAULT 0;
            IF COL_LENGTH('dbo.Branches', 'PlanHeight') IS NULL
                ALTER TABLE dbo.Branches ADD PlanHeight int NOT NULL CONSTRAINT DF_Branches_PlanHeight DEFAULT 0;
            IF COL_LENGTH('dbo.Customers', 'ConsentAt') IS NULL
                ALTER TABLE dbo.Customers ADD ConsentAt datetime2 NULL;

            IF OBJECT_ID('dbo.FloorZones', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FloorZones (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FloorZones PRIMARY KEY,
                    BranchId int NOT NULL,
                    Name nvarchar(60) NOT NULL,
                    X int NOT NULL,
                    Y int NOT NULL,
                    Width int NOT NULL,
                    Height int NOT NULL,
                    SortOrder int NOT NULL,
                    CONSTRAINT FK_FloorZones_Branches_BranchId
                        FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id)
                );
                CREATE UNIQUE INDEX IX_FloorZones_BranchId_Name ON dbo.FloorZones (BranchId, Name);
            END;

            IF COL_LENGTH('dbo.Inventory', 'ZoneId') IS NULL
                ALTER TABLE dbo.Inventory ADD ZoneId int NULL;
            IF COL_LENGTH('dbo.Inventory', 'PinX') IS NULL
                ALTER TABLE dbo.Inventory ADD PinX int NULL;
            IF COL_LENGTH('dbo.Inventory', 'PinY') IS NULL
                ALTER TABLE dbo.Inventory ADD PinY int NULL;
            IF OBJECT_ID('dbo.FK_Inventory_FloorZones_ZoneId', 'F') IS NULL
                ALTER TABLE dbo.Inventory ADD CONSTRAINT FK_Inventory_FloorZones_ZoneId
                    FOREIGN KEY (ZoneId) REFERENCES dbo.FloorZones (Id);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Inventory_ZoneId' AND object_id = OBJECT_ID('dbo.Inventory'))
                CREATE INDEX IX_Inventory_ZoneId ON dbo.Inventory (ZoneId);

            IF COL_LENGTH('dbo.ReturnRequests', 'ApprovedById') IS NULL
                ALTER TABLE dbo.ReturnRequests ADD ApprovedById int NULL;
            IF OBJECT_ID('dbo.FK_ReturnRequests_Associates_ApprovedById', 'F') IS NULL
                ALTER TABLE dbo.ReturnRequests ADD CONSTRAINT FK_ReturnRequests_Associates_ApprovedById
                    FOREIGN KEY (ApprovedById) REFERENCES dbo.Associates (Id);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ReturnRequests_ApprovedById' AND object_id = OBJECT_ID('dbo.ReturnRequests'))
                CREATE INDEX IX_ReturnRequests_ApprovedById ON dbo.ReturnRequests (ApprovedById);

            IF OBJECT_ID('dbo.Wishlists', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Wishlists (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Wishlists PRIMARY KEY,
                    ClientRef uniqueidentifier NOT NULL,
                    BranchId int NOT NULL,
                    CreatedAt datetime2 NOT NULL,
                    ExpiresAt datetime2 NOT NULL,
                    Mobile nvarchar(40) NULL,
                    ConsentAt datetime2 NULL,
                    ClaimedByCustomerId int NULL,
                    ClaimedById int NULL,
                    ClaimedAt datetime2 NULL,
                    OrderId int NULL,
                    CONSTRAINT FK_Wishlists_Branches_BranchId
                        FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id),
                    CONSTRAINT FK_Wishlists_Customers_ClaimedByCustomerId
                        FOREIGN KEY (ClaimedByCustomerId) REFERENCES dbo.Customers (Id),
                    CONSTRAINT FK_Wishlists_Associates_ClaimedById
                        FOREIGN KEY (ClaimedById) REFERENCES dbo.Associates (Id),
                    CONSTRAINT FK_Wishlists_Orders_OrderId
                        FOREIGN KEY (OrderId) REFERENCES dbo.Orders (Id)
                );
                CREATE UNIQUE INDEX IX_Wishlists_ClientRef ON dbo.Wishlists (ClientRef);
                CREATE INDEX IX_Wishlists_BranchId ON dbo.Wishlists (BranchId);
                CREATE INDEX IX_Wishlists_ClaimedByCustomerId ON dbo.Wishlists (ClaimedByCustomerId);
                CREATE INDEX IX_Wishlists_ClaimedById ON dbo.Wishlists (ClaimedById);
                CREATE INDEX IX_Wishlists_OrderId ON dbo.Wishlists (OrderId);
            END;

            IF OBJECT_ID('dbo.WishlistLines', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.WishlistLines (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_WishlistLines PRIMARY KEY,
                    WishlistId int NOT NULL,
                    ProductId int NOT NULL,
                    Finish nvarchar(120) NOT NULL,
                    ColorTemp nvarchar(60) NOT NULL,
                    Size nvarchar(60) NOT NULL,
                    Quantity int NOT NULL,
                    CONSTRAINT FK_WishlistLines_Wishlists_WishlistId
                        FOREIGN KEY (WishlistId) REFERENCES dbo.Wishlists (Id) ON DELETE CASCADE,
                    CONSTRAINT FK_WishlistLines_Products_ProductId
                        FOREIGN KEY (ProductId) REFERENCES dbo.Products (Id)
                );
                CREATE INDEX IX_WishlistLines_WishlistId ON dbo.WishlistLines (WishlistId);
                CREATE INDEX IX_WishlistLines_ProductId ON dbo.WishlistLines (ProductId);
            END;
            """,
            ct);
    }

    public static async Task EnsureStockReservationSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Orders', 'ReservationExpiresAt') IS NULL
                ALTER TABLE dbo.Orders ADD ReservationExpiresAt datetime2 NULL;
            """,
            ct);
    }

    public static async Task EnsureTillSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Payments', 'ShiftId') IS NULL
                ALTER TABLE dbo.Payments ADD ShiftId int NULL;
            IF COL_LENGTH('dbo.ReturnRequests', 'ShiftId') IS NULL
                ALTER TABLE dbo.ReturnRequests ADD ShiftId int NULL;

            IF OBJECT_ID('dbo.Shifts', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Shifts (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Shifts PRIMARY KEY,
                    BranchId int NOT NULL,
                    AssociateId int NOT NULL,
                    OpenedAt datetime2 NOT NULL,
                    ClosedAt datetime2 NULL,
                    OpeningCash decimal(18,2) NOT NULL,
                    ExpectedCash decimal(18,2) NOT NULL,
                    ActualCash decimal(18,2) NULL,
                    Variance decimal(18,2) NULL,
                    Status int NOT NULL,
                    ClosingReason nvarchar(500) NULL,
                    CONSTRAINT FK_Shifts_Branches_BranchId FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id),
                    CONSTRAINT FK_Shifts_Associates_AssociateId FOREIGN KEY (AssociateId) REFERENCES dbo.Associates (Id)
                );
                CREATE INDEX IX_Shifts_BranchId ON dbo.Shifts (BranchId);
                CREATE INDEX IX_Shifts_AssociateId ON dbo.Shifts (AssociateId);
            END;

            IF OBJECT_ID('dbo.CashMovements', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.CashMovements (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CashMovements PRIMARY KEY,
                    ShiftId int NOT NULL,
                    AssociateId int NOT NULL,
                    Type int NOT NULL,
                    Amount decimal(18,2) NOT NULL,
                    Reason nvarchar(500) NOT NULL,
                    CreatedAt datetime2 NOT NULL,
                    CONSTRAINT FK_CashMovements_Shifts_ShiftId FOREIGN KEY (ShiftId) REFERENCES dbo.Shifts (Id),
                    CONSTRAINT FK_CashMovements_Associates_AssociateId FOREIGN KEY (AssociateId) REFERENCES dbo.Associates (Id)
                );
                CREATE INDEX IX_CashMovements_ShiftId ON dbo.CashMovements (ShiftId);
            END;

            IF OBJECT_ID('dbo.AuditEvents', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.AuditEvents (
                    Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditEvents PRIMARY KEY,
                    ActorAssociateId int NULL,
                    CreatedAt datetime2 NOT NULL,
                    Action nvarchar(100) NOT NULL,
                    EntityType nvarchar(100) NOT NULL,
                    EntityId nvarchar(100) NULL,
                    OldValuesJson nvarchar(max) NULL,
                    NewValuesJson nvarchar(max) NULL,
                    Reason nvarchar(500) NULL
                );
                CREATE INDEX IX_AuditEvents_EntityType_Action ON dbo.AuditEvents (EntityType, Action);
            END;
            """,
            ct);
    }

    public static async Task EnsureStaffManagementSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Associates', 'IsActive') IS NULL
                ALTER TABLE dbo.Associates ADD IsActive bit NOT NULL CONSTRAINT DF_Associates_IsActive DEFAULT 1 WITH VALUES;
            """,
            ct);
    }

    /// <summary>The settings table, filled with today's ilaw atbp. values so an upgrade changes nothing.</summary>
    public static async Task EnsureBusinessSettingsAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.BusinessSettings', 'U') IS NULL
                CREATE TABLE dbo.BusinessSettings (
                    Id int NOT NULL CONSTRAINT PK_BusinessSettings PRIMARY KEY,
                    BusinessName nvarchar(max) NOT NULL, TaxIdLabel nvarchar(max) NOT NULL, TaxId nvarchar(max) NOT NULL,
                    Address nvarchar(max) NOT NULL, Phone nvarchar(max) NOT NULL,
                    CurrencyCode nvarchar(max) NOT NULL, CurrencySymbol nvarchar(max) NOT NULL,
                    Locale nvarchar(max) NOT NULL, TimeZone nvarchar(max) NOT NULL,
                    PricesIncludeTax bit NOT NULL, TaxLabel nvarchar(max) NOT NULL,
                    ReceiptHeader nvarchar(max) NOT NULL, ReceiptFooter nvarchar(max) NOT NULL,
                    ConsentText nvarchar(max) NOT NULL, BrandColor nvarchar(max) NOT NULL, LogoUrl nvarchar(max) NOT NULL,
                    ShowroomEnabled bit NOT NULL, QuotesEnabled bit NOT NULL, MerchandiseEnabled bit NOT NULL DEFAULT 1);

            IF COL_LENGTH('dbo.BusinessSettings', 'MerchandiseEnabled') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD MerchandiseEnabled bit NOT NULL DEFAULT 1 WITH VALUES;
            IF COL_LENGTH('dbo.BusinessSettings', 'HeadingFont') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD HeadingFont nvarchar(24) NOT NULL DEFAULT N'playfair' WITH VALUES;
            IF COL_LENGTH('dbo.BusinessSettings', 'InterfaceFont') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD InterfaceFont nvarchar(24) NOT NULL DEFAULT N'inter' WITH VALUES;

            IF NOT EXISTS (SELECT 1 FROM dbo.BusinessSettings)
                INSERT INTO dbo.BusinessSettings (Id, BusinessName, TaxIdLabel, TaxId, Address, Phone, CurrencyCode,
                    CurrencySymbol, Locale, TimeZone, PricesIncludeTax, TaxLabel, ReceiptHeader, ReceiptFooter,
                    ConsentText, BrandColor, LogoUrl, ShowroomEnabled, QuotesEnabled, MerchandiseEnabled)
                VALUES (1, N'Gas Station POS', N'TIN', N'', N'', N'', N'PHP', N'₱', N'en-PH', N'Asia/Manila', 1, N'VAT',
                    N'', N'Thank you!', N'', N'#0F6B3A', N'', 0, 0, 1);

            """,
            ct);
    }

    /// <summary>Tax classes. Existing data is all Philippine VAT, so it gets one 12% class as the default.</summary>
    public static async Task EnsureTaxSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.TaxClasses', 'U') IS NULL
                CREATE TABLE dbo.TaxClasses (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TaxClasses PRIMARY KEY,
                    Name nvarchar(max) NOT NULL,
                    Rate decimal(9,4) NOT NULL);
            IF NOT EXISTS (SELECT 1 FROM dbo.TaxClasses)
                INSERT INTO dbo.TaxClasses (Name, Rate) VALUES (N'VAT 12%', 0.12);

            IF COL_LENGTH('dbo.Products', 'TaxClassId') IS NULL
                ALTER TABLE dbo.Products ADD TaxClassId int NULL;
            IF COL_LENGTH('dbo.OrderLines', 'TaxRate') IS NULL
                ALTER TABLE dbo.OrderLines ADD TaxRate decimal(9,4) NOT NULL CONSTRAINT DF_OrderLines_TaxRate DEFAULT 0.12 WITH VALUES;
            IF COL_LENGTH('dbo.BusinessSettings', 'DefaultTaxClassId') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD DefaultTaxClassId int NULL;
            """,
            ct);

        await db.Database.ExecuteSqlRawAsync(
            "UPDATE dbo.BusinessSettings SET DefaultTaxClassId = (SELECT MIN(Id) FROM dbo.TaxClasses) WHERE DefaultTaxClassId IS NULL;",
            ct);
    }

    /// <summary>Customer groups, seeded from the three fixed types every existing customer already has.</summary>
    public static async Task EnsureCustomerGroupsAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.CustomerGroups', 'U') IS NULL
                CREATE TABLE dbo.CustomerGroups (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CustomerGroups PRIMARY KEY,
                    Name nvarchar(max) NOT NULL,
                    DefaultDiscountPercent decimal(5,2) NOT NULL,
                    Sort int NOT NULL);
            IF NOT EXISTS (SELECT 1 FROM dbo.CustomerGroups)
                INSERT INTO dbo.CustomerGroups (Name, DefaultDiscountPercent, Sort)
                VALUES (N'Retail', 0, 0), (N'Contractor', 10, 1), (N'Architect', 15, 2);

            IF COL_LENGTH('dbo.Customers', 'GroupId') IS NULL
                ALTER TABLE dbo.Customers ADD GroupId int NULL
                    CONSTRAINT FK_Customers_CustomerGroups_GroupId REFERENCES dbo.CustomerGroups (Id);
            """,
            ct);
        await BackfillCustomerGroupsAsync(db, ct);
    }

    /// <summary>Old Type values (Retail 0, Contractor 1, Architect 2) map to the groups of the same name.</summary>
    public static Task BackfillCustomerGroupsAsync(AppDb db, CancellationToken ct = default) =>
        db.Database.ExecuteSqlRawAsync(
            """
            UPDATE c SET GroupId = g.Id
            FROM dbo.Customers c
            JOIN dbo.CustomerGroups g ON g.Name = CASE c.Type WHEN 1 THEN N'Contractor' WHEN 2 THEN N'Architect' ELSE N'Retail' END
            WHERE c.GroupId IS NULL;
            """,
            ct);

    /// <summary>Tables and columns for the generic catalogue (data is moved by <see cref="MigrateGenericCatalogueAsync"/>).</summary>
    public static async Task EnsureGenericCatalogueAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.ProductAttributes', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ProductAttributes (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ProductAttributes PRIMARY KEY,
                    ProductId int NOT NULL CONSTRAINT FK_ProductAttributes_Products_ProductId REFERENCES dbo.Products (Id),
                    Name nvarchar(max) NOT NULL, Value nvarchar(max) NOT NULL, Sort int NOT NULL, InCompare bit NOT NULL);
                CREATE INDEX IX_ProductAttributes_ProductId ON dbo.ProductAttributes (ProductId);
            END;
            IF OBJECT_ID('dbo.ProductOptions', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ProductOptions (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ProductOptions PRIMARY KEY,
                    ProductId int NOT NULL CONSTRAINT FK_ProductOptions_Products_ProductId REFERENCES dbo.Products (Id),
                    Name nvarchar(max) NOT NULL, [Values] nvarchar(max) NOT NULL, Sort int NOT NULL);
                CREATE INDEX IX_ProductOptions_ProductId ON dbo.ProductOptions (ProductId);
            END;
            IF COL_LENGTH('dbo.Products', 'Barcode') IS NULL
            BEGIN
                ALTER TABLE dbo.Products ADD Barcode nvarchar(64) NOT NULL CONSTRAINT DF_Products_Barcode DEFAULT N'' WITH VALUES;
                EXEC('CREATE INDEX IX_Products_Barcode ON dbo.Products (Barcode)');
            END;
            IF COL_LENGTH('dbo.Products', 'Unit') IS NULL
                ALTER TABLE dbo.Products ADD Unit nvarchar(16) NOT NULL CONSTRAINT DF_Products_Unit DEFAULT N'pc' WITH VALUES;
            IF COL_LENGTH('dbo.OrderLines', 'Options') IS NULL
                ALTER TABLE dbo.OrderLines ADD Options nvarchar(max) NOT NULL CONSTRAINT DF_OrderLines_Options DEFAULT N'' WITH VALUES;
            IF COL_LENGTH('dbo.WishlistLines', 'Options') IS NULL
                ALTER TABLE dbo.WishlistLines ADD Options nvarchar(max) NOT NULL CONSTRAINT DF_WishlistLines_Options DEFAULT N'' WITH VALUES;
            """,
            ct);
    }

    const string GenericCatalogueMarker = "migration:generic-catalogue";

    /// <summary>
    /// Moves the lighting columns into attributes/options and old line choices into Options, once. A
    /// Counters row marks it done, so a restart (or a crash before the commit) never doubles rows.
    /// </summary>
    public static async Task MigrateGenericCatalogueAsync(AppDb db, CancellationToken ct = default)
    {
        if (await db.Counters.AnyAsync(c => c.Key == GenericCatalogueMarker, ct)) return;

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            var migrated = (await db.ProductAttributes.Select(a => a.ProductId).Distinct().ToListAsync(ct))
                .Concat(await db.ProductOptions.Select(o => o.ProductId).Distinct().ToListAsync(ct))
                .ToHashSet();
            foreach (var product in await db.Products.Where(p => !migrated.Contains(p.Id)).ToListAsync(ct))
            {
                foreach (var a in Catalogue.LegacyAttributes(product)) product.Attributes.Add(a);
                foreach (var o in Catalogue.LegacyOptions(product)) product.Options.Add(o);
            }

            foreach (var line in await db.OrderLines.Where(l => l.Options == "").ToListAsync(ct))
                line.Options = Catalogue.Encode(Catalogue.LegacyChoice(line.Finish, line.ColorTemp, line.Size).Select(kv => (kv.Key, kv.Value)));
            foreach (var line in await db.WishlistLines.Where(l => l.Options == "").ToListAsync(ct))
                line.Options = Catalogue.Encode(Catalogue.LegacyChoice(line.Finish, line.ColorTemp, line.Size).Select(kv => (kv.Key, kv.Value)));

            db.Counters.Add(new Counter { Key = GenericCatalogueMarker, Value = 1 });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        });
    }

    /// <summary>Inventory.Variant, and the unique index widened from (product, branch) to include it.</summary>
    public static async Task EnsureStockVariantSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Inventory', 'Variant') IS NULL
                ALTER TABLE dbo.Inventory ADD Variant nvarchar(400) NOT NULL CONSTRAINT DF_Inventory_Variant DEFAULT N'' WITH VALUES;
            IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Inventory_ProductId_BranchId' AND object_id = OBJECT_ID('dbo.Inventory'))
                DROP INDEX IX_Inventory_ProductId_BranchId ON dbo.Inventory;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Inventory_ProductId_BranchId_Variant' AND object_id = OBJECT_ID('dbo.Inventory'))
                EXEC('CREATE UNIQUE INDEX IX_Inventory_ProductId_BranchId_Variant ON dbo.Inventory (ProductId, BranchId, Variant)');
            """,
            ct);
    }

    public static async Task EnsureLogoSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.BusinessLogos', 'U') IS NULL
                CREATE TABLE dbo.BusinessLogos (
                    Id int NOT NULL CONSTRAINT PK_BusinessLogos PRIMARY KEY,
                    ContentType nvarchar(40) NOT NULL,
                    Data varbinary(max) NOT NULL,
                    UpdatedAt datetime2 NOT NULL);
            """,
            ct);
    }

    public static async Task EnsureProductImageSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.ProductImages', 'U') IS NULL
                CREATE TABLE dbo.ProductImages (
                    ProductId int NOT NULL CONSTRAINT PK_ProductImages PRIMARY KEY,
                    ContentType nvarchar(40) NOT NULL,
                    Data varbinary(max) NOT NULL,
                    UpdatedAt datetime2 NOT NULL);
            """,
            ct);
    }

    public static async Task EnsureProductAdminSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Products', 'Cost') IS NULL
                ALTER TABLE dbo.Products ADD Cost decimal(18,2) NOT NULL CONSTRAINT DF_Products_Cost DEFAULT 0 WITH VALUES;
            IF COL_LENGTH('dbo.Products', 'IsActive') IS NULL
                ALTER TABLE dbo.Products ADD IsActive bit NOT NULL CONSTRAINT DF_Products_IsActive DEFAULT 1 WITH VALUES;
            """,
            ct);
    }

    /// <summary>
    /// Turns AUTO_CLOSE off. With it on, SQL Server closes the database when its last connection drops and the
    /// next request waits 10-40 s for it to reopen. Needs ALTER on the database; without it the app still runs.
    /// </summary>
    public static async Task EnsureDatabaseSettingsAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF EXISTS (SELECT 1 FROM sys.databases WHERE name = DB_NAME() AND is_auto_close_on = 1)
            BEGIN TRY
                DECLARE @sql nvarchar(400) = N'ALTER DATABASE ' + QUOTENAME(DB_NAME()) + N' SET AUTO_CLOSE OFF';
                EXEC (@sql);
            END TRY
            BEGIN CATCH
            END CATCH
            """,
            ct);
    }

    /// <summary>
    /// Username and password columns. An existing account gets its employee code, lower case, as its username
    /// and no password yet: it signs in with that username and its PIN, then must choose a password.
    /// </summary>
    public static async Task EnsureLoginSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Associates', 'PasswordHash') IS NULL
                ALTER TABLE dbo.Associates ADD PasswordHash nvarchar(max) NOT NULL CONSTRAINT DF_Associates_PasswordHash DEFAULT N'' WITH VALUES;
            IF COL_LENGTH('dbo.Associates', 'PasswordSalt') IS NULL
                ALTER TABLE dbo.Associates ADD PasswordSalt nvarchar(max) NOT NULL CONSTRAINT DF_Associates_PasswordSalt DEFAULT N'' WITH VALUES;
            IF COL_LENGTH('dbo.Associates', 'Username') IS NULL
            BEGIN
                ALTER TABLE dbo.Associates ADD Username nvarchar(50) NULL;
                EXEC('UPDATE dbo.Associates SET Username = LOWER(EmployeeCode)');
                EXEC('ALTER TABLE dbo.Associates ALTER COLUMN Username nvarchar(50) NOT NULL');
                EXEC('CREATE UNIQUE INDEX IX_Associates_Username ON dbo.Associates (Username)');
            END;
            """,
            ct);
    }

    /// <summary>Roles tables and Associates.RoleId (nullable until the built-in roles exist and accounts are linked).</summary>
    public static async Task EnsureRolesTablesAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.Roles', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Roles (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Roles PRIMARY KEY,
                    Name nvarchar(40) NOT NULL, SystemKey nvarchar(20) NULL, Sort int NOT NULL);
                CREATE UNIQUE INDEX IX_Roles_Name ON dbo.Roles (Name);
            END;
            IF OBJECT_ID('dbo.RolePermissions', 'U') IS NULL
                CREATE TABLE dbo.RolePermissions (
                    RoleId int NOT NULL CONSTRAINT FK_RolePermissions_Roles_RoleId REFERENCES dbo.Roles (Id) ON DELETE CASCADE,
                    Permission nvarchar(64) NOT NULL,
                    CONSTRAINT PK_RolePermissions PRIMARY KEY (RoleId, Permission));
            IF COL_LENGTH('dbo.Associates', 'RoleId') IS NULL
                ALTER TABLE dbo.Associates ADD RoleId int NULL;
            """,
            ct);
    }

    /// <summary>Links each account to the built-in role of its old role value, then makes the link required.</summary>
    public static async Task FinishRolesSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Associates') AND name = 'RoleId' AND is_nullable = 1)
            BEGIN
                EXEC('UPDATE a SET a.RoleId = r.Id FROM dbo.Associates a JOIN dbo.Roles r ON r.SystemKey = CASE a.Role WHEN 0 THEN N''Associate'' WHEN 1 THEN N''Manager'' WHEN 2 THEN N''Cashier'' WHEN 3 THEN N''Admin'' WHEN 4 THEN N''SuperAdmin'' END WHERE a.RoleId IS NULL');
                EXEC('ALTER TABLE dbo.Associates ALTER COLUMN RoleId int NOT NULL');
                EXEC('ALTER TABLE dbo.Associates ADD CONSTRAINT FK_Associates_Roles_RoleId FOREIGN KEY (RoleId) REFERENCES dbo.Roles (Id)');
                EXEC('CREATE INDEX IX_Associates_RoleId ON dbo.Associates (RoleId)');
            END;
            """,
            ct);
    }

    /// <summary>The categories table, filled from the categories products already use (and topped up on each start).</summary>
    public static async Task EnsureCategoriesAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.Categories', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Categories (Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Categories PRIMARY KEY, Name nvarchar(60) NOT NULL);
                CREATE UNIQUE INDEX IX_Categories_Name ON dbo.Categories (Name);
            END;
            INSERT INTO dbo.Categories (Name)
                SELECT DISTINCT LEFT(p.Category, 60) FROM dbo.Products p
                WHERE p.Category <> N'' AND NOT EXISTS (SELECT 1 FROM dbo.Categories c WHERE c.Name = LEFT(p.Category, 60));
            """,
            ct);
    }

    /// <summary>Promotions, their items, the promotions applied to each order, and the promo columns on orders.</summary>
    public static async Task EnsurePointsSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.BusinessSettings', 'PointsEnabled') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD PointsEnabled bit NOT NULL CONSTRAINT DF_BusinessSettings_PointsEnabled DEFAULT 0,
                    SpendPerPoint decimal(18,2) NOT NULL CONSTRAINT DF_BusinessSettings_SpendPerPoint DEFAULT 100,
                    PointValue decimal(18,2) NOT NULL CONSTRAINT DF_BusinessSettings_PointValue DEFAULT 1;
            IF COL_LENGTH('dbo.Orders', 'PointsEarned') IS NULL
                ALTER TABLE dbo.Orders ADD PointsEarned int NOT NULL CONSTRAINT DF_Orders_PointsEarned DEFAULT 0;
            IF OBJECT_ID('dbo.PointsEntries', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.PointsEntries (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PointsEntries PRIMARY KEY,
                    CustomerId int NOT NULL, OrderId int NULL, Kind int NOT NULL, Points int NOT NULL,
                    Note nvarchar(200) NOT NULL, ClientRef uniqueidentifier NULL, AssociateId int NULL,
                    CreatedAt datetime2 NOT NULL);
                CREATE INDEX IX_PointsEntries_CustomerId ON dbo.PointsEntries (CustomerId);
                CREATE UNIQUE INDEX IX_PointsEntries_ClientRef ON dbo.PointsEntries (ClientRef) WHERE ClientRef IS NOT NULL;
            END;
            """,
            ct);
    }

    public static async Task EnsureTenderSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Payments', 'Reference') IS NULL
                ALTER TABLE dbo.Payments ADD Reference nvarchar(60) NULL, Bank nvarchar(60) NULL, PaidOn date NULL;
            IF OBJECT_ID('dbo.TenderSetups', 'U') IS NULL
                CREATE TABLE dbo.TenderSetups (
                    Method int NOT NULL CONSTRAINT PK_TenderSetups PRIMARY KEY,
                    Enabled bit NOT NULL, AskReference bit NOT NULL, AskBank bit NOT NULL, AskDate bit NOT NULL);
            IF COL_LENGTH('dbo.Payments', 'MethodName') IS NULL
                ALTER TABLE dbo.Payments ADD MethodName nvarchar(40) NULL;
            IF OBJECT_ID('dbo.OtherTenders', 'U') IS NULL
                CREATE TABLE dbo.OtherTenders (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OtherTenders PRIMARY KEY,
                    Name nvarchar(40) NOT NULL, Enabled bit NOT NULL, AskReference bit NOT NULL, AskBank bit NOT NULL, AskDate bit NOT NULL);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_OtherTenders_Name' AND object_id = OBJECT_ID('dbo.OtherTenders'))
                EXEC('CREATE UNIQUE INDEX IX_OtherTenders_Name ON dbo.OtherTenders (Name)');
            """,
            ct);
    }

    /// <summary>The Dashboard permission is given once to the built-in Manager, Admin and SuperAdmin; a role the owner edited later is left alone.</summary>
    /// <summary>Delivery receipts: the order flag, the settings, the two tables, and the permissions (given once to the built-in roles).</summary>
    public static async Task EnsureDeliveryReceiptSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Orders', 'StockTaken') IS NULL
                ALTER TABLE dbo.Orders ADD StockTaken bit NOT NULL CONSTRAINT DF_Orders_StockTaken DEFAULT 0;
            IF COL_LENGTH('dbo.Orders', 'DrNumber') IS NULL
                ALTER TABLE dbo.Orders ADD DrNumber nvarchar(24) NULL;
            IF COL_LENGTH('dbo.BusinessSettings', 'DrEnabled') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD
                    DrEnabled bit NOT NULL CONSTRAINT DF_BusinessSettings_DrEnabled DEFAULT 0,
                    DrPrefix nvarchar(10) NOT NULL CONSTRAINT DF_BusinessSettings_DrPrefix DEFAULT N'DR',
                    DrFooter nvarchar(max) NOT NULL CONSTRAINT DF_BusinessSettings_DrFooter DEFAULT N'';

            IF OBJECT_ID('dbo.DeliveryReceipts', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.DeliveryReceipts (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DeliveryReceipts PRIMARY KEY,
                    BranchId int NOT NULL, No int NOT NULL, Prefix nvarchar(10) NOT NULL, OrderId int NOT NULL,
                    CustomerId int NULL, IssuedById int NOT NULL, IssuedAt datetime2 NOT NULL,
                    Reference nvarchar(60) NULL, Notes nvarchar(300) NULL,
                    Subtotal decimal(18,2) NOT NULL, Discount decimal(18,2) NOT NULL, Total decimal(18,2) NOT NULL,
                    Status int NOT NULL, BilledAt datetime2 NULL, CancelledAt datetime2 NULL, CancelledById int NULL, CancelReason nvarchar(200) NULL,
                    CONSTRAINT FK_DeliveryReceipts_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id),
                    CONSTRAINT FK_DeliveryReceipts_Orders FOREIGN KEY (OrderId) REFERENCES dbo.Orders (Id),
                    CONSTRAINT FK_DeliveryReceipts_Customers FOREIGN KEY (CustomerId) REFERENCES dbo.Customers (Id),
                    CONSTRAINT FK_DeliveryReceipts_IssuedBy FOREIGN KEY (IssuedById) REFERENCES dbo.Associates (Id),
                    CONSTRAINT FK_DeliveryReceipts_CancelledBy FOREIGN KEY (CancelledById) REFERENCES dbo.Associates (Id));
                CREATE UNIQUE INDEX IX_DeliveryReceipts_BranchId_No ON dbo.DeliveryReceipts (BranchId, No);
                CREATE UNIQUE INDEX IX_DeliveryReceipts_OrderId ON dbo.DeliveryReceipts (OrderId);
                CREATE INDEX IX_DeliveryReceipts_BranchId_Status ON dbo.DeliveryReceipts (BranchId, Status);
            END;

            IF OBJECT_ID('dbo.DeliveryReceiptItems', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.DeliveryReceiptItems (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DeliveryReceiptItems PRIMARY KEY,
                    ReceiptId int NOT NULL, ProductId int NOT NULL, Name nvarchar(160) NOT NULL, Options nvarchar(max) NOT NULL,
                    Quantity int NOT NULL, UnitPrice decimal(18,2) NOT NULL, LineTotal decimal(18,2) NOT NULL,
                    CONSTRAINT FK_DeliveryReceiptItems_Receipts FOREIGN KEY (ReceiptId) REFERENCES dbo.DeliveryReceipts (Id) ON DELETE CASCADE,
                    CONSTRAINT FK_DeliveryReceiptItems_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products (Id));
                CREATE INDEX IX_DeliveryReceiptItems_ReceiptId ON dbo.DeliveryReceiptItems (ReceiptId);
            END;

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'dr-permission')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'dr.use' FROM dbo.Roles r
                    WHERE r.SystemKey IN (N'Cashier', N'Manager', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions p WHERE p.RoleId = r.Id AND p.Permission = N'dr.use');
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'dr.manage' FROM dbo.Roles r
                    WHERE r.SystemKey IN (N'Manager', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions p WHERE p.RoleId = r.Id AND p.Permission = N'dr.manage');
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'dr-permission', 1);
            END;
            """,
            ct);
    }

    /// <summary>The card that identified the customer on a sale, and their points after it, for the receipts.</summary>
    public static async Task EnsureOrderCardSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Orders', 'CardLast4') IS NULL
                ALTER TABLE dbo.Orders ADD CardLast4 nvarchar(4) NULL, PointsBalance int NULL;
            """,
            ct);
    }

    /// <summary>Stock transfers between branches: the two tables and the permissions (given once: Manager and SuperAdmin both, the Stockman role receive).</summary>
    public static async Task EnsureTransferSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.StockTransfers', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.StockTransfers (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_StockTransfers PRIMARY KEY,
                    No int NOT NULL, Number nvarchar(30) NOT NULL, FromBranchId int NOT NULL, ToBranchId int NOT NULL, Status int NOT NULL,
                    CreatedById int NOT NULL, CreatedAt datetime2 NOT NULL,
                    SentAt datetime2 NULL, SentById int NULL, DispatchedAt datetime2 NULL, DispatchedById int NULL,
                    ReceivedAt datetime2 NULL, ReceivedById int NULL, CancelledAt datetime2 NULL, CancelledById int NULL, CancelReason nvarchar(200) NULL,
                    Reference nvarchar(60) NULL, Notes nvarchar(300) NULL,
                    CONSTRAINT FK_StockTransfers_From FOREIGN KEY (FromBranchId) REFERENCES dbo.Branches (Id),
                    CONSTRAINT FK_StockTransfers_To FOREIGN KEY (ToBranchId) REFERENCES dbo.Branches (Id),
                    CONSTRAINT FK_StockTransfers_CreatedBy FOREIGN KEY (CreatedById) REFERENCES dbo.Associates (Id),
                    CONSTRAINT FK_StockTransfers_SentBy FOREIGN KEY (SentById) REFERENCES dbo.Associates (Id),
                    CONSTRAINT FK_StockTransfers_DispatchedBy FOREIGN KEY (DispatchedById) REFERENCES dbo.Associates (Id),
                    CONSTRAINT FK_StockTransfers_ReceivedBy FOREIGN KEY (ReceivedById) REFERENCES dbo.Associates (Id));
                CREATE UNIQUE INDEX IX_StockTransfers_Number ON dbo.StockTransfers (Number);
                CREATE UNIQUE INDEX IX_StockTransfers_FromBranchId_No ON dbo.StockTransfers (FromBranchId, No);
                CREATE INDEX IX_StockTransfers_ToBranchId_Status ON dbo.StockTransfers (ToBranchId, Status);
            END;

            IF OBJECT_ID('dbo.StockTransferLines', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.StockTransferLines (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_StockTransferLines PRIMARY KEY,
                    TransferId int NOT NULL, ProductId int NOT NULL, Name nvarchar(200) NOT NULL, Options nvarchar(max) NOT NULL,
                    SentQty int NOT NULL, ReceivedQty int NULL, Reason nvarchar(200) NULL,
                    CONSTRAINT FK_StockTransferLines_Transfers FOREIGN KEY (TransferId) REFERENCES dbo.StockTransfers (Id) ON DELETE CASCADE,
                    CONSTRAINT FK_StockTransferLines_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products (Id));
                CREATE INDEX IX_StockTransferLines_TransferId ON dbo.StockTransferLines (TransferId);
            END;

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'transfer-permission')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, p.Permission FROM dbo.Roles r CROSS JOIN (VALUES (N'transfer.send'), (N'transfer.receive')) p (Permission)
                    WHERE r.SystemKey IN (N'Manager', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.Permission = p.Permission);
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'transfer.receive' FROM dbo.Roles r
                    WHERE r.Name = N'Stockman'
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.Permission = N'transfer.receive');
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'transfer-permission', 1);
            END;
            """,
            ct);
    }

    public static async Task EnsureDashboardPermissionAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'dashboard-permission')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'dashboard.view' FROM dbo.Roles r
                    WHERE r.SystemKey IN (N'Manager', N'Admin', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions p WHERE p.RoleId = r.Id AND p.Permission = N'dashboard.view');
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'dashboard-permission', 1);
            END;
            """,
            ct);
    }

    public static async Task EnsureStockLevelsSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Products', 'MinStock') IS NULL
                ALTER TABLE dbo.Products ADD MinStock int NULL, MaxStock int NULL;
            """,
            ct);
    }

    public static async Task EnsureCustomerCardSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Customers', 'CardUid') IS NULL
                ALTER TABLE dbo.Customers ADD CardUid nvarchar(64) NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Customers_CardUid' AND object_id = OBJECT_ID('dbo.Customers'))
                EXEC('CREATE UNIQUE INDEX IX_Customers_CardUid ON dbo.Customers (CardUid) WHERE CardUid IS NOT NULL');
            """,
            ct);
    }

    public static async Task EnsurePriceRuleSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.PriceRules', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.PriceRules (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PriceRules PRIMARY KEY,
                    CustomerGroupId int NULL, CustomerId int NULL, ProductId int NULL, CategoryId int NULL,
                    Kind int NOT NULL, Value decimal(18,2) NOT NULL);
                CREATE UNIQUE INDEX IX_PriceRules_CustomerGroupId_CustomerId_ProductId_CategoryId
                    ON dbo.PriceRules (CustomerGroupId, CustomerId, ProductId, CategoryId);
            END;
            """,
            ct);
    }

    public static async Task EnsurePromotionSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.Promotions', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Promotions (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Promotions PRIMARY KEY,
                    Name nvarchar(120) NOT NULL, Kind int NOT NULL,
                    StartsOn date NOT NULL, EndsOn date NOT NULL, Days int NOT NULL,
                    FromTime time NULL, ToTime time NULL, BranchId int NULL,
                    Code nvarchar(40) NULL, Limit int NULL,
                    [Percent] decimal(5,2) NOT NULL, BuyQty int NOT NULL, GetQty int NOT NULL,
                    BundlePrice decimal(18,2) NOT NULL, IsActive bit NOT NULL);
                CREATE INDEX IX_Promotions_Code ON dbo.Promotions (Code);
                -- Built-in roles that already exist would never get the new permission otherwise.
                IF OBJECT_ID('dbo.RolePermissions', 'U') IS NOT NULL
                    EXEC('INSERT INTO dbo.RolePermissions (RoleId, Permission) SELECT r.Id, N''promotions.manage'' FROM dbo.Roles r
                          WHERE r.SystemKey IN (N''Manager'', N''Admin'', N''SuperAdmin'')
                          AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions p WHERE p.RoleId = r.Id AND p.Permission = N''promotions.manage'')');
            END;
            IF OBJECT_ID('dbo.PromotionItems', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.PromotionItems (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PromotionItems PRIMARY KEY,
                    PromotionId int NOT NULL CONSTRAINT FK_PromotionItems_Promotions_PromotionId
                        REFERENCES dbo.Promotions (Id) ON DELETE CASCADE,
                    Role int NOT NULL, ProductId int NULL, Category nvarchar(60) NULL,
                    Price decimal(18,2) NULL, Quantity int NOT NULL);
                CREATE INDEX IX_PromotionItems_PromotionId ON dbo.PromotionItems (PromotionId);
            END;
            IF OBJECT_ID('dbo.OrderPromotions', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.OrderPromotions (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OrderPromotions PRIMARY KEY,
                    OrderId int NOT NULL CONSTRAINT FK_OrderPromotions_Orders_OrderId
                        REFERENCES dbo.Orders (Id) ON DELETE CASCADE,
                    PromotionId int NOT NULL, Name nvarchar(120) NOT NULL,
                    Saving decimal(18,2) NOT NULL, Units int NOT NULL);
                CREATE INDEX IX_OrderPromotions_OrderId ON dbo.OrderPromotions (OrderId);
                CREATE INDEX IX_OrderPromotions_PromotionId ON dbo.OrderPromotions (PromotionId);
            END;
            IF COL_LENGTH('dbo.Promotions', 'MinimumSpend') IS NULL
                ALTER TABLE dbo.Promotions ADD MinimumSpend decimal(18,2) NOT NULL CONSTRAINT DF_Promotions_MinimumSpend DEFAULT 0;
            IF COL_LENGTH('dbo.OrderLines', 'PromoDiscount') IS NULL
                ALTER TABLE dbo.OrderLines ADD PromoDiscount decimal(18,2) NOT NULL CONSTRAINT DF_OrderLines_PromoDiscount DEFAULT 0;
            IF COL_LENGTH('dbo.Orders', 'PromoDiscount') IS NULL
                ALTER TABLE dbo.Orders ADD PromoDiscount decimal(18,2) NOT NULL CONSTRAINT DF_Orders_PromoDiscount DEFAULT 0;
            IF COL_LENGTH('dbo.Orders', 'CouponCode') IS NULL
                ALTER TABLE dbo.Orders ADD CouponCode nvarchar(40) NULL;
            """,
            ct);
    }

    /// <summary>
    /// Statutory discounts (SC, PWD ...) and their snapshot on orders. A Philippine business starts with the five the law
    /// names; percent and VAT treatment stay editable under Maintenance.
    /// </summary>
    public static async Task EnsureSpecialDiscountsAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.SpecialDiscounts', 'U') IS NULL
                CREATE TABLE dbo.SpecialDiscounts (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SpecialDiscounts PRIMARY KEY,
                    Code nvarchar(10) NOT NULL, Name nvarchar(60) NOT NULL, [Percent] decimal(5,2) NOT NULL,
                    VatExempt bit NOT NULL, IsActive bit NOT NULL, Sort int NOT NULL);
            IF COL_LENGTH('dbo.Orders', 'SpecialCode') IS NULL
                ALTER TABLE dbo.Orders ADD
                    SpecialCode nvarchar(10) NULL, SpecialName nvarchar(60) NULL,
                    SpecialPercent decimal(5,2) NOT NULL CONSTRAINT DF_Orders_SpecialPercent DEFAULT 0,
                    SpecialVatExempt bit NOT NULL CONSTRAINT DF_Orders_SpecialVatExempt DEFAULT 0,
                    HolderName nvarchar(120) NULL, HolderIdNumber nvarchar(60) NULL, HolderTin nvarchar(30) NULL,
                    SpecialDiscount decimal(18,2) NOT NULL CONSTRAINT DF_Orders_SpecialDiscount DEFAULT 0,
                    VatAdjustment decimal(18,2) NOT NULL CONSTRAINT DF_Orders_VatAdjustment DEFAULT 0;
            IF NOT EXISTS (SELECT 1 FROM dbo.SpecialDiscounts)
                AND EXISTS (SELECT 1 FROM dbo.BusinessSettings WHERE Id = 1 AND CurrencyCode = N'PHP')
                INSERT INTO dbo.SpecialDiscounts (Code, Name, [Percent], VatExempt, IsActive, Sort) VALUES
                    (N'SC', N'Senior citizen', 20, 1, 1, 1),
                    (N'PWD', N'Person with disability', 20, 1, 1, 2),
                    (N'NAAC', N'National athlete or coach', 20, 0, 1, 3),
                    (N'MOV', N'Medal of Valor', 20, 0, 1, 4),
                    (N'SP', N'Solo parent', 10, 1, 1, 5);
            """,
            ct);
    }

    /// <summary>
    /// The BIR sales invoice: its wording (one row), each terminal's PTU / MIN / serial number, and the number, snapshot and
    /// print count on each order. The filtered unique index is the guarantee that a branch never issues a number twice.
    /// </summary>
    public static async Task EnsureInvoiceSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.InvoiceTemplates', 'U') IS NULL
                CREATE TABLE dbo.InvoiceTemplates (
                    Id int NOT NULL CONSTRAINT PK_InvoiceTemplates PRIMARY KEY,
                    Title nvarchar(60) NOT NULL, OperatedBy nvarchar(160) NOT NULL, FooterText nvarchar(250) NOT NULL,
                    ShowLogo bit NOT NULL, ShowCashier bit NOT NULL, ShowTerminal bit NOT NULL, ShowSoldTo bit NOT NULL,
                    ShowVatBreakdown bit NOT NULL, ShowWithholding bit NOT NULL, AutoPrint bit NOT NULL);
            IF NOT EXISTS (SELECT 1 FROM dbo.InvoiceTemplates WHERE Id = 1)
                INSERT INTO dbo.InvoiceTemplates (Id, Title, OperatedBy, FooterText, ShowLogo, ShowCashier, ShowTerminal, ShowSoldTo, ShowVatBreakdown, ShowWithholding, AutoPrint)
                VALUES (1, N'SALES INVOICE', N'', N'THIS SERVES AS YOUR SALES INVOICE', 1, 1, 1, 1, 1, 0, 1);

            IF COL_LENGTH('dbo.Branches', 'PtuNumber') IS NULL
                ALTER TABLE dbo.Branches ADD
                    Address nvarchar(250) NOT NULL CONSTRAINT DF_Branches_Address DEFAULT N'',
                    PtuNumber nvarchar(60) NOT NULL CONSTRAINT DF_Branches_PtuNumber DEFAULT N'',
                    PtuDateIssued date NULL,
                    MachineId nvarchar(60) NOT NULL CONSTRAINT DF_Branches_MachineId DEFAULT N'',
                    SerialNumber nvarchar(60) NOT NULL CONSTRAINT DF_Branches_SerialNumber DEFAULT N'',
                    InvoiceReset int NOT NULL CONSTRAINT DF_Branches_InvoiceReset DEFAULT 0;

            IF COL_LENGTH('dbo.Orders', 'InvoiceNo') IS NULL
                ALTER TABLE dbo.Orders ADD
                    InvoiceNo int NULL, InvoiceJson nvarchar(max) NULL,
                    InvoicePrints int NOT NULL CONSTRAINT DF_Orders_InvoicePrints DEFAULT 0,
                    InvoiceLastPrintedAt datetime2 NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Orders_BranchId_InvoiceNo' AND object_id = OBJECT_ID('dbo.Orders'))
                EXEC('CREATE UNIQUE INDEX IX_Orders_BranchId_InvoiceNo ON dbo.Orders (BranchId, InvoiceNo) WHERE InvoiceNo IS NOT NULL');
            """,
            ct);
    }

    /// <summary>
    /// What the BIR checklists need beyond the invoice: running void and cancel numbers (with their reset counters), the
    /// end-of-day Z-reading table, zero-rated tax classes and lines, and the supplier / accreditation lines of the invoice.
    /// </summary>
    public static async Task EnsureBirComplianceSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Branches', 'VoidReset') IS NULL
                ALTER TABLE dbo.Branches ADD
                    VoidReset int NOT NULL CONSTRAINT DF_Branches_VoidReset DEFAULT 0,
                    CancelReset int NOT NULL CONSTRAINT DF_Branches_CancelReset DEFAULT 0;

            IF COL_LENGTH('dbo.Orders', 'VoidNo') IS NULL
                ALTER TABLE dbo.Orders ADD VoidNo int NULL, VoidReset int NULL, CancelNo int NULL, CancelReset int NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Orders_BranchId_VoidNo' AND object_id = OBJECT_ID('dbo.Orders'))
                EXEC('CREATE UNIQUE INDEX IX_Orders_BranchId_VoidNo ON dbo.Orders (BranchId, VoidNo) WHERE VoidNo IS NOT NULL');
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Orders_BranchId_CancelNo' AND object_id = OBJECT_ID('dbo.Orders'))
                EXEC('CREATE UNIQUE INDEX IX_Orders_BranchId_CancelNo ON dbo.Orders (BranchId, CancelNo) WHERE CancelNo IS NOT NULL');

            IF COL_LENGTH('dbo.Orders', 'VoidReason') IS NULL
                ALTER TABLE dbo.Orders ADD VoidReason nvarchar(250) NULL, VoidApprovedBy nvarchar(120) NULL;

            IF COL_LENGTH('dbo.TaxClasses', 'ZeroRated') IS NULL
                ALTER TABLE dbo.TaxClasses ADD ZeroRated bit NOT NULL CONSTRAINT DF_TaxClasses_ZeroRated DEFAULT 0;
            IF COL_LENGTH('dbo.OrderLines', 'ZeroRated') IS NULL
                ALTER TABLE dbo.OrderLines ADD ZeroRated bit NOT NULL CONSTRAINT DF_OrderLines_ZeroRated DEFAULT 0;

            IF COL_LENGTH('dbo.InvoiceTemplates', 'SupplierName') IS NULL
                ALTER TABLE dbo.InvoiceTemplates ADD
                    BusinessStyle nvarchar(160) NOT NULL CONSTRAINT DF_InvoiceTemplates_BusinessStyle DEFAULT N'',
                    SupplierName nvarchar(160) NOT NULL CONSTRAINT DF_InvoiceTemplates_SupplierName DEFAULT N'',
                    SupplierAddress nvarchar(250) NOT NULL CONSTRAINT DF_InvoiceTemplates_SupplierAddress DEFAULT N'',
                    SupplierTin nvarchar(30) NOT NULL CONSTRAINT DF_InvoiceTemplates_SupplierTin DEFAULT N'',
                    AccreditationNo nvarchar(60) NOT NULL CONSTRAINT DF_InvoiceTemplates_AccreditationNo DEFAULT N'',
                    AccreditationIssued date NULL, AccreditationValidUntil date NULL;

            IF COL_LENGTH('dbo.InvoiceTemplates', 'ShowSupplier') IS NULL
                ALTER TABLE dbo.InvoiceTemplates ADD ShowSupplier bit NOT NULL CONSTRAINT DF_InvoiceTemplates_ShowSupplier DEFAULT 1;

            IF OBJECT_ID('dbo.ZReadings', 'U') IS NULL
                CREATE TABLE dbo.ZReadings (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ZReadings PRIMARY KEY,
                    BranchId int NOT NULL CONSTRAINT FK_ZReadings_Branches FOREIGN KEY REFERENCES dbo.Branches (Id),
                    BusinessDate date NOT NULL, ZCounter int NOT NULL, ResetCounter int NOT NULL,
                    PrevAccum decimal(18,2) NOT NULL, PresAccum decimal(18,2) NOT NULL,
                    ClosedAt datetime2 NOT NULL,
                    ClosedById int NULL CONSTRAINT FK_ZReadings_Associates FOREIGN KEY REFERENCES dbo.Associates (Id),
                    ManualInvoiceFrom nvarchar(30) NULL, ManualInvoiceTo nvarchar(30) NULL, Remarks nvarchar(250) NULL,
                    Prints int NOT NULL, LastPrintedAt datetime2 NULL);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ZReadings_BranchId_ZCounter' AND object_id = OBJECT_ID('dbo.ZReadings'))
                CREATE UNIQUE INDEX IX_ZReadings_BranchId_ZCounter ON dbo.ZReadings (BranchId, ZCounter);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ZReadings_BranchId_BusinessDate' AND object_id = OBJECT_ID('dbo.ZReadings'))
                CREATE UNIQUE INDEX IX_ZReadings_BranchId_BusinessDate ON dbo.ZReadings (BranchId, BusinessDate);

            IF COL_LENGTH('dbo.Shifts', 'ZReadingId') IS NULL
                ALTER TABLE dbo.Shifts ADD ZReadingId int NULL CONSTRAINT FK_Shifts_ZReadings FOREIGN KEY REFERENCES dbo.ZReadings (Id);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Shifts_ZReadingId' AND object_id = OBJECT_ID('dbo.Shifts'))
                EXEC('CREATE INDEX IX_Shifts_ZReadingId ON dbo.Shifts (ZReadingId)');
            """,
            ct);
        // A tax class already named zero-rated keeps meaning that; a fresh 0% class stays VAT-exempt until the admin says otherwise.
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE dbo.TaxClasses SET ZeroRated = 1 WHERE Rate = 0 AND ZeroRated = 0 AND Name LIKE N'%zero%'", ct);
    }

    /// <summary>
    /// Indexes for the busiest reads on a grown database: reports by branch, status and paid time (and their lines), stock by branch,
    /// the product list by name and category, stock-count history in the audit log, and customers by name.
    /// </summary>
    public static async Task EnsurePerformanceIndexesAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Orders_BranchId_Status_PaidAt' AND object_id = OBJECT_ID('dbo.Orders'))
                CREATE INDEX IX_Orders_BranchId_Status_PaidAt ON dbo.Orders (BranchId, Status, PaidAt) INCLUDE (AssociateId, CustomerId, Total);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_OrderLines_OrderId_Sales' AND object_id = OBJECT_ID('dbo.OrderLines'))
                CREATE INDEX IX_OrderLines_OrderId_Sales ON dbo.OrderLines (OrderId) INCLUDE (ProductId, Quantity, UnitPrice, TaxRate, PromoDiscount);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Inventory_BranchId_ProductId' AND object_id = OBJECT_ID('dbo.Inventory'))
                CREATE INDEX IX_Inventory_BranchId_ProductId ON dbo.Inventory (BranchId, ProductId) INCLUDE (Quantity);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Products_Name' AND object_id = OBJECT_ID('dbo.Products'))
                CREATE INDEX IX_Products_Name ON dbo.Products (Name);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Products_Category' AND object_id = OBJECT_ID('dbo.Products'))
                CREATE INDEX IX_Products_Category ON dbo.Products (Category);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditEvents_Action_CreatedAt' AND object_id = OBJECT_ID('dbo.AuditEvents'))
                CREATE INDEX IX_AuditEvents_Action_CreatedAt ON dbo.AuditEvents (Action, CreatedAt) INCLUDE (ActorAssociateId);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Customers_Name' AND object_id = OBJECT_ID('dbo.Customers'))
                CREATE INDEX IX_Customers_Name ON dbo.Customers (Name);
            """,
            ct);
    }

    /// <summary>
    /// The stock room: its switch, the order and line columns it needs, and the Stockman role. The role and the grants to the
    /// built-in roles are made once (a Counters row marks it done), so an admin who edits or deletes them is not overruled.
    /// </summary>
    public static async Task EnsureStockroomSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.BusinessSettings', 'StockroomEnabled') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD StockroomEnabled bit NOT NULL CONSTRAINT DF_BusinessSettings_StockroomEnabled DEFAULT 0;
            IF COL_LENGTH('dbo.Orders', 'ForPicking') IS NULL
                ALTER TABLE dbo.Orders ADD ForPicking bit NOT NULL CONSTRAINT DF_Orders_ForPicking DEFAULT 0;
            IF COL_LENGTH('dbo.OrderLines', 'PickedQty') IS NULL
                ALTER TABLE dbo.OrderLines ADD PickedQty int NOT NULL CONSTRAINT DF_OrderLines_PickedQty DEFAULT 0,
                    PickedAt datetime2 NULL, PickedById int NULL;

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'stockroom-role')
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE Name = N'Stockman')
                BEGIN
                    INSERT INTO dbo.Roles (Name, SystemKey, Sort) VALUES (N'Stockman', NULL, 6);
                    INSERT INTO dbo.RolePermissions (RoleId, Permission) SELECT Id, N'stock.pick' FROM dbo.Roles WHERE Name = N'Stockman';
                END;
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'stock.pick' FROM dbo.Roles r
                    WHERE r.SystemKey IN (N'Manager', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions p WHERE p.RoleId = r.Id AND p.Permission = N'stock.pick');
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'stockroom-role', 1);
            END;
            """,
            ct);
    }

    /// <summary>Advance orders: its switch, the backorder and deposit columns, and the back-office permission (granted once to Manager and SuperAdmin).</summary>
    public static async Task EnsureAdvanceOrdersSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.BusinessSettings', 'AdvanceOrdersEnabled') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD AdvanceOrdersEnabled bit NOT NULL CONSTRAINT DF_BusinessSettings_AdvanceOrdersEnabled DEFAULT 0;
            IF COL_LENGTH('dbo.Orders', 'Advance') IS NULL
                ALTER TABLE dbo.Orders ADD Advance bit NOT NULL CONSTRAINT DF_Orders_Advance DEFAULT 0;
            IF COL_LENGTH('dbo.OrderLines', 'BackorderQty') IS NULL
                ALTER TABLE dbo.OrderLines ADD BackorderQty int NOT NULL CONSTRAINT DF_OrderLines_BackorderQty DEFAULT 0;
            IF COL_LENGTH('dbo.Payments', 'DepositNo') IS NULL
                ALTER TABLE dbo.Payments ADD DepositNo int NULL;

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'advance-permission')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'advance.manage' FROM dbo.Roles r
                    WHERE r.SystemKey IN (N'Manager', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions p WHERE p.RoleId = r.Id AND p.Permission = N'advance.manage');
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'advance-permission', 1);
            END;
            """,
            ct);
    }

    /// <summary>Branch maintenance, per-branch prices and stock levels, customer codes, and the head-office permissions.</summary>
    public static async Task EnsureBranchAdminSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Branches', 'IsActive') IS NULL
                ALTER TABLE dbo.Branches ADD IsActive bit NOT NULL CONSTRAINT DF_Branches_IsActive DEFAULT 1;
            IF COL_LENGTH('dbo.Branches', 'FooterText') IS NULL
                ALTER TABLE dbo.Branches ADD FooterText nvarchar(300) NULL;
            IF COL_LENGTH('dbo.BusinessSettings', 'BranchPricing') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD BranchPricing bit NOT NULL CONSTRAINT DF_BusinessSettings_BranchPricing DEFAULT 0;
            IF COL_LENGTH('dbo.Customers', 'CustomerCode') IS NULL
                ALTER TABLE dbo.Customers ADD CustomerCode nvarchar(40) NULL;
            IF COL_LENGTH('dbo.Branches', 'BirBranchCode') IS NULL
                ALTER TABLE dbo.Branches ADD BirBranchCode nvarchar(5) NOT NULL CONSTRAINT DF_Branches_BirBranchCode DEFAULT N'00000';
            IF COL_LENGTH('dbo.BusinessSettings', 'VatRegistered') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD VatRegistered bit NOT NULL CONSTRAINT DF_BusinessSettings_VatRegistered DEFAULT 1;
            IF COL_LENGTH('dbo.BusinessSettings', 'BranchEditsCatalogue') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD BranchEditsCatalogue bit NOT NULL CONSTRAINT DF_BusinessSettings_BranchEditsCatalogue DEFAULT 0;
            """,
            ct);
        // A separate batch: the column must exist before the statements that read it are compiled.
        await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE dbo.Customers SET CustomerCode = N'OLD-' + RIGHT(N'000000' + CAST(Id AS nvarchar(12)), 6) WHERE CustomerCode IS NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Customers_CustomerCode')
                CREATE UNIQUE INDEX IX_Customers_CustomerCode ON dbo.Customers (CustomerCode) WHERE CustomerCode IS NOT NULL;

            IF OBJECT_ID('dbo.BranchPrices', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.BranchPrices (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_BranchPrices PRIMARY KEY,
                    BranchId int NOT NULL, ProductId int NOT NULL, Price decimal(18,2) NOT NULL, UpdatedAt datetime2 NOT NULL,
                    CONSTRAINT FK_BranchPrices_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id) ON DELETE CASCADE,
                    CONSTRAINT FK_BranchPrices_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products (Id) ON DELETE CASCADE);
                CREATE UNIQUE INDEX IX_BranchPrices_BranchId_ProductId ON dbo.BranchPrices (BranchId, ProductId);
                CREATE INDEX IX_BranchPrices_ProductId ON dbo.BranchPrices (ProductId);
            END;

            IF OBJECT_ID('dbo.BranchStockLevels', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.BranchStockLevels (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_BranchStockLevels PRIMARY KEY,
                    BranchId int NOT NULL, ProductId int NOT NULL, MinStock int NULL, MaxStock int NULL,
                    CONSTRAINT FK_BranchStockLevels_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id) ON DELETE CASCADE,
                    CONSTRAINT FK_BranchStockLevels_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products (Id) ON DELETE CASCADE);
                CREATE UNIQUE INDEX IX_BranchStockLevels_BranchId_ProductId ON dbo.BranchStockLevels (BranchId, ProductId);
                CREATE INDEX IX_BranchStockLevels_ProductId ON dbo.BranchStockLevels (ProductId);
            END;

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'branch-admin-permission')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, p.Permission FROM dbo.Roles r CROSS JOIN (VALUES
                        (N'admin.view'), (N'branches.manage'), (N'pricing.manage'), (N'stocklevels.manage'),
                        (N'promotions.manage.all'), (N'reports.allbranches'), (N'invoice.branch.manage')) p (Permission)
                    WHERE r.SystemKey IN (N'Admin', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.Permission = p.Permission);
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'pricing.manage.own' FROM dbo.Roles r
                    WHERE r.SystemKey = N'SuperAdmin'
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.Permission = N'pricing.manage.own');
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'branch-admin-permission', 1);
            END;
            """,
            ct);
    }

    /// <summary>The business registry (used only by the head-office database in multi mode) and its permission.</summary>
    public static Task EnsureLicensingSchemaAsync(AppDb db, CancellationToken ct = default) => db.Database.ExecuteSqlRawAsync("""
        IF OBJECT_ID('dbo.LicenseSettings', 'U') IS NULL
            CREATE TABLE dbo.LicenseSettings (
                Id int NOT NULL PRIMARY KEY, ClientId nvarchar(128) NOT NULL,
                Enforce bit NOT NULL, Version rowversion NOT NULL
            );
        IF OBJECT_ID('dbo.StaffLicenses', 'U') IS NULL
            CREATE TABLE dbo.StaffLicenses (
                AssociateId int NOT NULL PRIMARY KEY, SeatId nvarchar(128) NULL, SeatCode nvarchar(128) NULL,
                RoleId int NULL, Active bit NOT NULL, ExpiresAt datetimeoffset NULL, VerifiedAt datetimeoffset NULL,
                OperationId uniqueidentifier NULL, NextSeatId nvarchar(128) NULL, NextRoleId int NULL,
                ReleaseRequested bit NOT NULL, AssignmentRejected bit NOT NULL, Version rowversion NOT NULL,
                CONSTRAINT FK_StaffLicenses_Roles_NextRoleId FOREIGN KEY (NextRoleId) REFERENCES dbo.Roles(Id)
            );
        """, ct);

    public static async Task EnsureTenantSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID('dbo.Tenants', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.Tenants (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Tenants PRIMARY KEY,
                    Code nvarchar(32) NOT NULL, Name nvarchar(120) NOT NULL, Host nvarchar(200) NOT NULL,
                    ProtectedConnection nvarchar(2000) NOT NULL, IsActive bit NOT NULL, IsHq bit NOT NULL, CreatedAt datetime2 NOT NULL);
                CREATE UNIQUE INDEX IX_Tenants_Code ON dbo.Tenants (Code);
                CREATE UNIQUE INDEX IX_Tenants_Host ON dbo.Tenants (Host);
            END;

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'tenants-permission')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'tenants.manage' FROM dbo.Roles r
                    WHERE r.SystemKey IN (N'Admin', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.Permission = N'tenants.manage');
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'tenants-permission', 1);
            END;
            """,
            ct);
    }

    /// <summary>Who is signed in (sessions), the business's idle timeout, and the permission to see both.</summary>
    public static async Task EnsureSessionSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID(N'dbo.UserSessions') IS NULL
            BEGIN
                CREATE TABLE dbo.UserSessions (
                    Id uniqueidentifier NOT NULL CONSTRAINT PK_UserSessions PRIMARY KEY,
                    AssociateId int NOT NULL,
                    BranchId int NOT NULL,
                    Name nvarchar(120) NOT NULL,
                    DeviceId nvarchar(64) NOT NULL,
                    SignedInAt datetime2 NOT NULL,
                    LastSeenAt datetime2 NOT NULL,
                    SignedOutAt datetime2 NULL);
                CREATE INDEX IX_UserSessions_SignedOutAt_LastSeenAt ON dbo.UserSessions (SignedOutAt, LastSeenAt);
            END;
            IF COL_LENGTH('dbo.BusinessSettings', 'IdleTimeoutMinutes') IS NULL
                ALTER TABLE dbo.BusinessSettings ADD IdleTimeoutMinutes int NOT NULL CONSTRAINT DF_BusinessSettings_IdleTimeoutMinutes DEFAULT 5;

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'sessions-permission')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, p.Permission FROM dbo.Roles r
                    CROSS JOIN (VALUES (N'sessions.view'), (N'audit.view')) AS p(Permission)
                    WHERE r.SystemKey IN (N'Admin', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.Permission = p.Permission);
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'sessions-permission', 1);
            END;
            """,
            ct);
    }

    /// <summary>
    /// The sign-in geofence: each branch's circle (centre and radius) and whether it applies, plus the permission that exempts a role
    /// from it, given once to Admin and SuperAdmin (an admin who later removes it is not overruled).
    /// </summary>
    public static async Task EnsureGeofenceSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.Branches', 'GeoEnabled') IS NULL
                ALTER TABLE dbo.Branches ADD
                    GeoEnabled bit NOT NULL CONSTRAINT DF_Branches_GeoEnabled DEFAULT 0,
                    GeoLat float NULL, GeoLng float NULL,
                    GeoRadiusM int NOT NULL CONSTRAINT DF_Branches_GeoRadiusM DEFAULT 150;

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'login-anywhere-permission')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'login.anywhere' FROM dbo.Roles r
                    WHERE r.SystemKey IN (N'Admin', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.Permission = N'login.anywhere');
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'login-anywhere-permission', 1);
            END;
            """,
            ct);
    }

    /// <summary>Floor zones carry a kind and a height for the 3D view; the floor plan permission goes once to Manager, Admin and SuperAdmin.</summary>
    public static async Task EnsureFloorPlanSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID(N'dbo.FloorZones') IS NOT NULL AND COL_LENGTH('dbo.FloorZones', 'Kind') IS NULL
                ALTER TABLE dbo.FloorZones ADD
                    Kind nvarchar(16) NOT NULL CONSTRAINT DF_FloorZones_Kind DEFAULT N'area',
                    Rise int NOT NULL CONSTRAINT DF_FloorZones_Rise DEFAULT 0;

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'floorplan-permission')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, N'floorplan.manage' FROM dbo.Roles r
                    WHERE r.SystemKey IN (N'Manager', N'Admin', N'SuperAdmin')
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.Permission = N'floorplan.manage');
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'floorplan-permission', 1);
            END;
            """,
            ct);
    }

    /// <summary>Transfers between businesses: either branch may be elsewhere, so both branch ids and the creator may be null, and the other side is named in text.</summary>
    public static async Task EnsureCrossBusinessTransferSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID(N'dbo.StockTransfers') IS NOT NULL AND COL_LENGTH('dbo.StockTransfers', 'Counterparty') IS NULL
            BEGIN
                DROP INDEX IX_StockTransfers_FromBranchId_No ON dbo.StockTransfers;
                DROP INDEX IX_StockTransfers_ToBranchId_Status ON dbo.StockTransfers;
                ALTER TABLE dbo.StockTransfers ALTER COLUMN FromBranchId int NULL;
                ALTER TABLE dbo.StockTransfers ALTER COLUMN ToBranchId int NULL;
                ALTER TABLE dbo.StockTransfers ALTER COLUMN CreatedById int NULL;
                ALTER TABLE dbo.StockTransfers ADD
                    Counterparty nvarchar(40) NULL, CounterpartyName nvarchar(200) NULL, CounterpartyBranch nvarchar(120) NULL,
                    CounterpartyBranchId int NULL, RemoteId int NULL, CounterpartyUser nvarchar(120) NULL;
            END;
            """,
            ct);
        // A separate batch: the column must exist before the filtered index that reads it is compiled.
        await db.Database.ExecuteSqlRawAsync(
            """
            IF OBJECT_ID(N'dbo.StockTransfers') IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StockTransfers_FromBranchId_No' AND object_id = OBJECT_ID(N'dbo.StockTransfers'))
                    CREATE UNIQUE INDEX IX_StockTransfers_FromBranchId_No ON dbo.StockTransfers (FromBranchId, No) WHERE Counterparty IS NULL;
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StockTransfers_ToBranchId_Status' AND object_id = OBJECT_ID(N'dbo.StockTransfers'))
                    CREATE INDEX IX_StockTransfers_ToBranchId_Status ON dbo.StockTransfers (ToBranchId, Status);
            END;
            """,
            ct);
    }

    /// <summary>Station-wide fuel shifts, separate cashier sessions, traceable inventory, and PTS-2 evidence.</summary>
    public static async Task EnsureFuelOperationsSchemaAsync(AppDb db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH(N'dbo.Shifts', N'StationShiftId') IS NULL
                ALTER TABLE dbo.Shifts ADD StationShiftId int NULL;
            IF COL_LENGTH(N'dbo.Shifts', N'TillNumber') IS NULL
                ALTER TABLE dbo.Shifts ADD TillNumber int NULL;
            IF COL_LENGTH(N'dbo.Shifts', N'TillLabel') IS NULL
                ALTER TABLE dbo.Shifts ADD TillLabel nvarchar(60) NULL;
            IF COL_LENGTH(N'dbo.FuelDeliveries', N'StationShiftId') IS NULL
                ALTER TABLE dbo.FuelDeliveries ADD StationShiftId int NULL;
            IF COL_LENGTH(N'dbo.FuelDeliveries', N'Source') IS NULL
                ALTER TABLE dbo.FuelDeliveries ADD Source int NOT NULL CONSTRAINT DF_FuelDeliveries_Source DEFAULT 0;
            IF COL_LENGTH(N'dbo.FuelDeliveries', N'ControllerEventKey') IS NULL
                ALTER TABLE dbo.FuelDeliveries ADD ControllerEventKey nvarchar(120) NULL;
            IF COL_LENGTH(N'dbo.FuelDeliveries', N'RequiresReview') IS NULL
                ALTER TABLE dbo.FuelDeliveries ADD RequiresReview bit NOT NULL CONSTRAINT DF_FuelDeliveries_RequiresReview DEFAULT 0;
            IF COL_LENGTH(N'dbo.FuelDeliveries', N'AssociateId') IS NOT NULL
                AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.FuelDeliveries') AND name = N'AssociateId' AND is_nullable = 0)
                ALTER TABLE dbo.FuelDeliveries ALTER COLUMN AssociateId int NULL;
            IF COL_LENGTH(N'dbo.FuelDeliveries', N'ShiftId') IS NOT NULL
                AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.FuelDeliveries') AND name = N'ShiftId' AND is_nullable = 0)
                ALTER TABLE dbo.FuelDeliveries ALTER COLUMN ShiftId int NULL;
            IF COL_LENGTH(N'dbo.FuelPositions', N'TankId') IS NULL
                ALTER TABLE dbo.FuelPositions ADD TankId int NULL;

            IF OBJECT_ID(N'dbo.StationShifts', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.StationShifts (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_StationShifts PRIMARY KEY,
                    BranchId int NOT NULL,
                    OpenedById int NOT NULL,
                    ClosedById int NULL,
                    ApprovedById int NULL,
                    OpenedAt datetime2 NOT NULL,
                    ClosedAt datetime2 NULL,
                    Status int NOT NULL,
                    PreviousStationShiftId int NULL,
                    LegacyShiftId int NULL,
                    ClosingReason nvarchar(500) NULL,
                    OutstandingFuelJson nvarchar(max) NULL,
                    ClosingSnapshotJson nvarchar(max) NULL,
                    CONSTRAINT FK_StationShifts_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id),
                    CONSTRAINT FK_StationShifts_OpenedBy FOREIGN KEY (OpenedById) REFERENCES dbo.Associates(Id),
                    CONSTRAINT FK_StationShifts_ClosedBy FOREIGN KEY (ClosedById) REFERENCES dbo.Associates(Id),
                    CONSTRAINT FK_StationShifts_ApprovedBy FOREIGN KEY (ApprovedById) REFERENCES dbo.Associates(Id),
                    CONSTRAINT FK_StationShifts_Previous FOREIGN KEY (PreviousStationShiftId) REFERENCES dbo.StationShifts(Id)
                );
            END;

            IF OBJECT_ID(N'dbo.StationShiftNozzleMeters', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.StationShiftNozzleMeters (
                    StationShiftId int NOT NULL,
                    PositionId int NOT NULL,
                    PositionLabel nvarchar(60) NOT NULL,
                    Opening decimal(18,3) NOT NULL,
                    Closing decimal(18,3) NULL,
                    RecordedLiters decimal(18,3) NOT NULL CONSTRAINT DF_StationShiftNozzleMeters_Recorded DEFAULT 0,
                    VarianceLiters decimal(18,3) NOT NULL CONSTRAINT DF_StationShiftNozzleMeters_Variance DEFAULT 0,
                    ReadingResolution decimal(18,3) NOT NULL CONSTRAINT DF_StationShiftNozzleMeters_Resolution DEFAULT 0.001,
                    ControllerOpening decimal(18,3) NULL,
                    ControllerClosing decimal(18,3) NULL,
                    CONSTRAINT PK_StationShiftNozzleMeters PRIMARY KEY (StationShiftId, PositionId),
                    CONSTRAINT FK_StationShiftNozzleMeters_Shifts FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id),
                    CONSTRAINT FK_StationShiftNozzleMeters_Positions FOREIGN KEY (PositionId) REFERENCES dbo.FuelPositions(Id)
                );
            END;

            IF OBJECT_ID(N'dbo.FuelTanks', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelTanks (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelTanks PRIMARY KEY,
                    BranchId int NOT NULL,
                    GradeId int NOT NULL,
                    Name nvarchar(80) NOT NULL,
                    Code nvarchar(24) NOT NULL,
                    CapacityLiters decimal(18,3) NOT NULL,
                    VarianceToleranceLiters decimal(18,3) NOT NULL CONSTRAINT DF_FuelTanks_Tolerance DEFAULT 0,
                    Active bit NOT NULL CONSTRAINT DF_FuelTanks_Active DEFAULT 1,
                    CONSTRAINT FK_FuelTanks_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id),
                    CONSTRAINT FK_FuelTanks_Grades FOREIGN KEY (GradeId) REFERENCES dbo.FuelGrades(Id)
                );
                CREATE UNIQUE INDEX IX_FuelTanks_BranchId_Code ON dbo.FuelTanks(BranchId, Code);
            END;

            IF OBJECT_ID(N'dbo.FuelMovements', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelMovements (
                    Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelMovements PRIMARY KEY,
                    ClientRef uniqueidentifier NOT NULL,
                    BranchId int NOT NULL,
                    TankId int NOT NULL,
                    StationShiftId int NULL,
                    PositionId int NULL,
                    FuelDeliveryId int NULL,
                    RelatedMovementId bigint NULL,
                    ControllerEventId bigint NULL,
                    CreatedById int NULL,
                    ApprovedById int NULL,
                    Kind int NOT NULL,
                    QuantityLiters decimal(18,3) NOT NULL,
                    Reason nvarchar(500) NOT NULL,
                    SourceRef nvarchar(120) NOT NULL,
                    OccurredAt datetime2 NOT NULL,
                    CreatedAt datetime2 NOT NULL,
                    CONSTRAINT FK_FuelMovements_Tanks FOREIGN KEY (TankId) REFERENCES dbo.FuelTanks(Id),
                    CONSTRAINT FK_FuelMovements_StationShifts FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id),
                    CONSTRAINT FK_FuelMovements_Positions FOREIGN KEY (PositionId) REFERENCES dbo.FuelPositions(Id),
                    CONSTRAINT FK_FuelMovements_Deliveries FOREIGN KEY (FuelDeliveryId) REFERENCES dbo.FuelDeliveries(Id),
                    CONSTRAINT FK_FuelMovements_Related FOREIGN KEY (RelatedMovementId) REFERENCES dbo.FuelMovements(Id),
                    CONSTRAINT FK_FuelMovements_CreatedBy FOREIGN KEY (CreatedById) REFERENCES dbo.Associates(Id),
                    CONSTRAINT FK_FuelMovements_ApprovedBy FOREIGN KEY (ApprovedById) REFERENCES dbo.Associates(Id)
                );
                CREATE UNIQUE INDEX IX_FuelMovements_BranchId_ClientRef ON dbo.FuelMovements(BranchId, ClientRef);
                CREATE UNIQUE INDEX IX_FuelMovements_FuelDeliveryId ON dbo.FuelMovements(FuelDeliveryId) WHERE FuelDeliveryId IS NOT NULL;
                CREATE INDEX IX_FuelMovements_TankId_OccurredAt ON dbo.FuelMovements(TankId, OccurredAt);
            END;

            IF OBJECT_ID(N'dbo.FuelSuppliers', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelSuppliers (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelSuppliers PRIMARY KEY,
                    BranchId int NOT NULL,
                    Name nvarchar(160) NOT NULL,
                    Tin nvarchar(32) NULL,
                    Active bit NOT NULL CONSTRAINT DF_FuelSuppliers_Active DEFAULT 1,
                    CONSTRAINT FK_FuelSuppliers_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id)
                );
                CREATE UNIQUE INDEX IX_FuelSuppliers_BranchId_Name ON dbo.FuelSuppliers(BranchId, Name);
            END;

            IF OBJECT_ID(N'dbo.FuelReceipts', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelReceipts (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelReceipts PRIMARY KEY,
                    ClientRef uniqueidentifier NOT NULL,
                    BranchId int NOT NULL,
                    StationShiftId int NULL,
                    SupplierId int NOT NULL,
                    TankId int NOT NULL,
                    Reference nvarchar(80) NOT NULL,
                    InvoicedLiters decimal(18,3) NOT NULL,
                    VerifiedLiters decimal(18,3) NOT NULL,
                    DifferenceLiters decimal(18,3) NOT NULL,
                    Status int NOT NULL,
                    CreatedById int NOT NULL,
                    ApprovedById int NULL,
                    ReceivedAt datetime2 NOT NULL,
                    CreatedAt datetime2 NOT NULL,
                    ApprovedAt datetime2 NULL,
                    MovementId bigint NULL,
                    Notes nvarchar(500) NULL,
                    CONSTRAINT FK_FuelReceipts_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id),
                    CONSTRAINT FK_FuelReceipts_StationShifts FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id),
                    CONSTRAINT FK_FuelReceipts_Suppliers FOREIGN KEY (SupplierId) REFERENCES dbo.FuelSuppliers(Id),
                    CONSTRAINT FK_FuelReceipts_Tanks FOREIGN KEY (TankId) REFERENCES dbo.FuelTanks(Id),
                    CONSTRAINT FK_FuelReceipts_CreatedBy FOREIGN KEY (CreatedById) REFERENCES dbo.Associates(Id),
                    CONSTRAINT FK_FuelReceipts_ApprovedBy FOREIGN KEY (ApprovedById) REFERENCES dbo.Associates(Id)
                );
                CREATE UNIQUE INDEX IX_FuelReceipts_BranchId_ClientRef ON dbo.FuelReceipts(BranchId, ClientRef);
                CREATE UNIQUE INDEX IX_FuelReceipts_Branch_Supplier_Reference ON dbo.FuelReceipts(BranchId, SupplierId, Reference);
            END;

            IF OBJECT_ID(N'dbo.FuelTankMeasurements', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelTankMeasurements (
                    Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelTankMeasurements PRIMARY KEY,
                    ClientRef uniqueidentifier NOT NULL,
                    BranchId int NOT NULL,
                    TankId int NOT NULL,
                    StationShiftId int NULL,
                    Source int NOT NULL,
                    ObservedLiters decimal(18,3) NOT NULL,
                    RawLevel decimal(18,3) NULL,
                    RawUnit nvarchar(24) NULL,
                    ResolutionLiters decimal(18,3) NOT NULL,
                    MeasuredAt datetime2 NOT NULL,
                    ReceivedAt datetime2 NOT NULL,
                    RecordedById int NULL,
                    ControllerEventKey nvarchar(120) NULL,
                    Notes nvarchar(500) NULL,
                    CONSTRAINT FK_FuelTankMeasurements_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id),
                    CONSTRAINT FK_FuelTankMeasurements_Tanks FOREIGN KEY (TankId) REFERENCES dbo.FuelTanks(Id),
                    CONSTRAINT FK_FuelTankMeasurements_StationShifts FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id),
                    CONSTRAINT FK_FuelTankMeasurements_RecordedBy FOREIGN KEY (RecordedById) REFERENCES dbo.Associates(Id)
                );
                CREATE UNIQUE INDEX IX_FuelTankMeasurements_BranchId_ClientRef ON dbo.FuelTankMeasurements(BranchId, ClientRef);
                CREATE INDEX IX_FuelTankMeasurements_TankId_MeasuredAt ON dbo.FuelTankMeasurements(TankId, MeasuredAt);
            END;

            IF OBJECT_ID(N'dbo.FuelPriceHistories', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelPriceHistories (
                    Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelPriceHistories PRIMARY KEY,
                    BranchId int NOT NULL,
                    GradeId int NOT NULL,
                    PricePerLiter decimal(18,3) NOT NULL,
                    EffectiveAt datetime2 NOT NULL,
                    ChangedById int NULL,
                    Reason nvarchar(300) NULL,
                    CONSTRAINT FK_FuelPriceHistories_Grades FOREIGN KEY (GradeId) REFERENCES dbo.FuelGrades(Id),
                    CONSTRAINT FK_FuelPriceHistories_ChangedBy FOREIGN KEY (ChangedById) REFERENCES dbo.Associates(Id)
                );
                CREATE INDEX IX_FuelPriceHistories_Branch_Grade_EffectiveAt ON dbo.FuelPriceHistories(BranchId, GradeId, EffectiveAt);
            END;

            IF OBJECT_ID(N'dbo.FuelExceptions', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelExceptions (
                    Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelExceptions PRIMARY KEY,
                    ClientRef uniqueidentifier NOT NULL,
                    BranchId int NOT NULL,
                    StationShiftId int NULL,
                    PositionId int NULL,
                    TankId int NULL,
                    FuelDeliveryId int NULL,
                    RelatedMovementId bigint NULL,
                    Kind nvarchar(40) NOT NULL,
                    Description nvarchar(500) NOT NULL,
                    Reason nvarchar(500) NOT NULL,
                    Status int NOT NULL,
                    ReportedById int NULL,
                    ReviewedById int NULL,
                    CreatedAt datetime2 NOT NULL,
                    ReviewedAt datetime2 NULL,
                    CONSTRAINT FK_FuelExceptions_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id),
                    CONSTRAINT FK_FuelExceptions_StationShifts FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id),
                    CONSTRAINT FK_FuelExceptions_Positions FOREIGN KEY (PositionId) REFERENCES dbo.FuelPositions(Id),
                    CONSTRAINT FK_FuelExceptions_Tanks FOREIGN KEY (TankId) REFERENCES dbo.FuelTanks(Id),
                    CONSTRAINT FK_FuelExceptions_Deliveries FOREIGN KEY (FuelDeliveryId) REFERENCES dbo.FuelDeliveries(Id),
                    CONSTRAINT FK_FuelExceptions_Movements FOREIGN KEY (RelatedMovementId) REFERENCES dbo.FuelMovements(Id),
                    CONSTRAINT FK_FuelExceptions_ReportedBy FOREIGN KEY (ReportedById) REFERENCES dbo.Associates(Id),
                    CONSTRAINT FK_FuelExceptions_ReviewedBy FOREIGN KEY (ReviewedById) REFERENCES dbo.Associates(Id)
                );
                CREATE UNIQUE INDEX IX_FuelExceptions_BranchId_ClientRef ON dbo.FuelExceptions(BranchId, ClientRef);
                CREATE INDEX IX_FuelExceptions_Branch_Status_CreatedAt ON dbo.FuelExceptions(BranchId, Status, CreatedAt);
            END;

            IF OBJECT_ID(N'dbo.FuelControllers', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelControllers (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelControllers PRIMARY KEY,
                    BranchId int NOT NULL,
                    ControllerCode nvarchar(64) NOT NULL,
                    CredentialHash varbinary(32) NOT NULL,
                    AdapterVersion nvarchar(40) NOT NULL,
                    Active bit NOT NULL,
                    LastSeenAt datetime2 NULL,
                    CONSTRAINT FK_FuelControllers_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id)
                );
                CREATE UNIQUE INDEX IX_FuelControllers_Branch_ControllerCode ON dbo.FuelControllers(BranchId, ControllerCode);
            END;

            IF OBJECT_ID(N'dbo.FuelControllerEvents', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelControllerEvents (
                    Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelControllerEvents PRIMARY KEY,
                    BranchId int NOT NULL,
                    ControllerId int NOT NULL,
                    StationShiftId int NULL,
                    MatchedReceiptId int NULL,
                    PositionId int NULL,
                    TankId int NULL,
                    EventKey nvarchar(120) NOT NULL,
                    EventType nvarchar(40) NOT NULL,
                    EquipmentKey nvarchar(80) NULL,
                    DeviceAt datetime2 NOT NULL,
                    ReceivedAt datetime2 NOT NULL,
                    Liters decimal(18,3) NULL,
                    PricePerLiter decimal(18,3) NULL,
                    Amount decimal(18,2) NULL,
                    CumulativeLiters decimal(18,3) NULL,
                    EquipmentStatus nvarchar(40) NULL,
                    PayloadJson nvarchar(max) NOT NULL,
                    ProcessingStatus nvarchar(24) NOT NULL,
                    MovementId bigint NULL,
                    FuelDeliveryId int NULL,
                    CONSTRAINT FK_FuelControllerEvents_Controllers FOREIGN KEY (ControllerId) REFERENCES dbo.FuelControllers(Id),
                    CONSTRAINT FK_FuelControllerEvents_StationShifts FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id),
                    CONSTRAINT FK_FuelControllerEvents_Receipts FOREIGN KEY (MatchedReceiptId) REFERENCES dbo.FuelReceipts(Id),
                    CONSTRAINT FK_FuelControllerEvents_Positions FOREIGN KEY (PositionId) REFERENCES dbo.FuelPositions(Id),
                    CONSTRAINT FK_FuelControllerEvents_Tanks FOREIGN KEY (TankId) REFERENCES dbo.FuelTanks(Id),
                    CONSTRAINT FK_FuelControllerEvents_Movements FOREIGN KEY (MovementId) REFERENCES dbo.FuelMovements(Id),
                    CONSTRAINT FK_FuelControllerEvents_Deliveries FOREIGN KEY (FuelDeliveryId) REFERENCES dbo.FuelDeliveries(Id)
                );
                CREATE UNIQUE INDEX IX_FuelControllerEvents_Controller_EventKey ON dbo.FuelControllerEvents(ControllerId, EventKey);
                CREATE INDEX IX_FuelControllerEvents_Branch_Status_ReceivedAt ON dbo.FuelControllerEvents(BranchId, ProcessingStatus, ReceivedAt);
            END;

            IF OBJECT_ID(N'dbo.FuelControllerMappings', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelControllerMappings (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelControllerMappings PRIMARY KEY,
                    BranchId int NOT NULL,
                    ControllerId int NOT NULL,
                    EquipmentKey nvarchar(80) NOT NULL,
                    EquipmentType nvarchar(24) NOT NULL,
                    PositionId int NULL,
                    TankId int NULL,
                    Active bit NOT NULL CONSTRAINT DF_FuelControllerMappings_Active DEFAULT 1,
                    CONSTRAINT FK_FuelControllerMappings_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id),
                    CONSTRAINT FK_FuelControllerMappings_Controllers FOREIGN KEY (ControllerId) REFERENCES dbo.FuelControllers(Id),
                    CONSTRAINT FK_FuelControllerMappings_Positions FOREIGN KEY (PositionId) REFERENCES dbo.FuelPositions(Id),
                    CONSTRAINT FK_FuelControllerMappings_Tanks FOREIGN KEY (TankId) REFERENCES dbo.FuelTanks(Id)
                );
                CREATE UNIQUE INDEX IX_FuelControllerMappings_ControllerId_EquipmentKey ON dbo.FuelControllerMappings(ControllerId, EquipmentKey);
            END;

            IF OBJECT_ID(N'dbo.FuelManualFallbacks', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.FuelManualFallbacks (
                    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FuelManualFallbacks PRIMARY KEY,
                    BranchId int NOT NULL,
                    StationShiftId int NOT NULL,
                    PositionId int NOT NULL,
                    Reason nvarchar(500) NOT NULL,
                    EnabledById int NOT NULL,
                    EnabledAt datetime2 NOT NULL,
                    DisabledAt datetime2 NULL,
                    DisabledById int NULL,
                    CONSTRAINT FK_FuelManualFallbacks_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id),
                    CONSTRAINT FK_FuelManualFallbacks_Shifts FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id),
                    CONSTRAINT FK_FuelManualFallbacks_Positions FOREIGN KEY (PositionId) REFERENCES dbo.FuelPositions(Id),
                    CONSTRAINT FK_FuelManualFallbacks_EnabledBy FOREIGN KEY (EnabledById) REFERENCES dbo.Associates(Id),
                    CONSTRAINT FK_FuelManualFallbacks_DisabledBy FOREIGN KEY (DisabledById) REFERENCES dbo.Associates(Id)
                );
                CREATE UNIQUE INDEX IX_FuelManualFallbacks_OpenPosition ON dbo.FuelManualFallbacks(BranchId, StationShiftId, PositionId) WHERE DisabledAt IS NULL;
            END;

            """,
            ct);

        // Add columns before any FK, index, or backfill references them. SQL Server compiles a
        // batch before running its ALTER statements, so those references must be in the next batch.
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH(N'dbo.StationShiftNozzleMeters', N'ControllerOpening') IS NULL
                ALTER TABLE dbo.StationShiftNozzleMeters ADD ControllerOpening decimal(18,3) NULL;
            IF COL_LENGTH(N'dbo.StationShiftNozzleMeters', N'ControllerClosing') IS NULL
                ALTER TABLE dbo.StationShiftNozzleMeters ADD ControllerClosing decimal(18,3) NULL;
            IF COL_LENGTH(N'dbo.StationShifts', N'ClosingSnapshotJson') IS NULL
                ALTER TABLE dbo.StationShifts ADD ClosingSnapshotJson nvarchar(max) NULL;
            IF COL_LENGTH(N'dbo.FuelReceipts', N'StationShiftId') IS NULL
                ALTER TABLE dbo.FuelReceipts ADD StationShiftId int NULL;
            IF COL_LENGTH(N'dbo.FuelControllerEvents', N'PositionId') IS NULL
                ALTER TABLE dbo.FuelControllerEvents ADD PositionId int NULL;
            IF COL_LENGTH(N'dbo.FuelControllerEvents', N'TankId') IS NULL
                ALTER TABLE dbo.FuelControllerEvents ADD TankId int NULL;
            IF COL_LENGTH(N'dbo.FuelExceptions', N'ControllerEventId') IS NULL
                ALTER TABLE dbo.FuelExceptions ADD ControllerEventId bigint NULL;
            """,
            ct);

        await db.Database.ExecuteSqlRawAsync(
            """

            IF OBJECT_ID(N'dbo.FK_FuelReceipts_StationShifts', N'F') IS NULL
                ALTER TABLE dbo.FuelReceipts ADD CONSTRAINT FK_FuelReceipts_StationShifts FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id);
            IF OBJECT_ID(N'dbo.FK_FuelControllerEvents_Positions', N'F') IS NULL
                ALTER TABLE dbo.FuelControllerEvents ADD CONSTRAINT FK_FuelControllerEvents_Positions FOREIGN KEY (PositionId) REFERENCES dbo.FuelPositions(Id);
            IF OBJECT_ID(N'dbo.FK_FuelControllerEvents_Tanks', N'F') IS NULL
                ALTER TABLE dbo.FuelControllerEvents ADD CONSTRAINT FK_FuelControllerEvents_Tanks FOREIGN KEY (TankId) REFERENCES dbo.FuelTanks(Id);
            IF OBJECT_ID(N'dbo.FK_FuelExceptions_ControllerEvents', N'F') IS NULL
                ALTER TABLE dbo.FuelExceptions ADD CONSTRAINT FK_FuelExceptions_ControllerEvents FOREIGN KEY (ControllerEventId) REFERENCES dbo.FuelControllerEvents(Id);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FuelExceptions_ControllerEventId' AND object_id = OBJECT_ID(N'dbo.FuelExceptions'))
                CREATE INDEX IX_FuelExceptions_ControllerEventId ON dbo.FuelExceptions(ControllerEventId) WHERE ControllerEventId IS NOT NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FuelMovements_RelatedMovementId' AND object_id = OBJECT_ID(N'dbo.FuelMovements'))
                CREATE UNIQUE INDEX IX_FuelMovements_RelatedMovementId ON dbo.FuelMovements(RelatedMovementId) WHERE RelatedMovementId IS NOT NULL;

            IF OBJECT_ID(N'dbo.FK_FuelPositions_FuelTanks_TankId', N'F') IS NULL
                ALTER TABLE dbo.FuelPositions ADD CONSTRAINT FK_FuelPositions_FuelTanks_TankId FOREIGN KEY (TankId) REFERENCES dbo.FuelTanks(Id);
            IF OBJECT_ID(N'dbo.FK_Shifts_StationShifts_StationShiftId', N'F') IS NULL
                ALTER TABLE dbo.Shifts ADD CONSTRAINT FK_Shifts_StationShifts_StationShiftId FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id);
            IF OBJECT_ID(N'dbo.FK_FuelDeliveries_StationShifts_StationShiftId', N'F') IS NULL
                ALTER TABLE dbo.FuelDeliveries ADD CONSTRAINT FK_FuelDeliveries_StationShifts_StationShiftId FOREIGN KEY (StationShiftId) REFERENCES dbo.StationShifts(Id);
            IF OBJECT_ID(N'dbo.FK_FuelDeliveries_Orders_OrderId', N'F') IS NULL
                AND NOT EXISTS (SELECT 1 FROM dbo.FuelDeliveries d LEFT JOIN dbo.Orders o ON o.Id = d.OrderId WHERE d.OrderId IS NOT NULL AND o.Id IS NULL)
                ALTER TABLE dbo.FuelDeliveries ADD CONSTRAINT FK_FuelDeliveries_Orders_OrderId FOREIGN KEY (OrderId) REFERENCES dbo.Orders(Id);

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Shifts_BranchId_AssociateId' AND object_id = OBJECT_ID(N'dbo.Shifts'))
                CREATE UNIQUE INDEX IX_Shifts_BranchId_AssociateId ON dbo.Shifts(BranchId, AssociateId) WHERE Status = 0;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Shifts_BranchId_StationShiftId_TillNumber' AND object_id = OBJECT_ID(N'dbo.Shifts'))
                CREATE UNIQUE INDEX IX_Shifts_BranchId_StationShiftId_TillNumber ON dbo.Shifts(BranchId, StationShiftId, TillNumber) WHERE Status = 0 AND TillNumber IS NOT NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StationShifts_LegacyShiftId' AND object_id = OBJECT_ID(N'dbo.StationShifts'))
                CREATE UNIQUE INDEX IX_StationShifts_LegacyShiftId ON dbo.StationShifts(BranchId, LegacyShiftId) WHERE LegacyShiftId IS NOT NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StationShifts_BranchId_Open_New' AND object_id = OBJECT_ID(N'dbo.StationShifts'))
                CREATE UNIQUE INDEX IX_StationShifts_BranchId_Open_New ON dbo.StationShifts(BranchId) WHERE Status = 0 AND LegacyShiftId IS NULL;

            INSERT INTO dbo.StationShifts (BranchId, OpenedById, ClosedById, OpenedAt, ClosedAt, Status, LegacyShiftId, ClosingReason)
                SELECT s.BranchId, s.AssociateId, CASE WHEN s.Status = 1 THEN s.AssociateId ELSE NULL END, s.OpenedAt, s.ClosedAt, s.Status, s.Id, s.ClosingReason
                FROM dbo.Shifts s
                WHERE NOT EXISTS (SELECT 1 FROM dbo.StationShifts f WHERE f.BranchId = s.BranchId AND f.LegacyShiftId = s.Id);
            UPDATE s SET StationShiftId = f.Id, TillNumber = 1, TillLabel = COALESCE(s.TillLabel, N'Till 1')
                FROM dbo.Shifts s JOIN dbo.StationShifts f ON f.BranchId = s.BranchId AND f.LegacyShiftId = s.Id
                WHERE s.StationShiftId IS NULL OR s.TillNumber IS NULL;
            INSERT INTO dbo.StationShiftNozzleMeters (StationShiftId, PositionId, PositionLabel, Opening, Closing, RecordedLiters, VarianceLiters)
                SELECT f.Id, m.PositionId, m.PositionLabel, m.Opening, m.Closing,
                    COALESCE((SELECT SUM(d.Liters) FROM dbo.FuelDeliveries d WHERE d.ShiftId = m.ShiftId AND d.PositionId = m.PositionId), 0),
                    CASE WHEN m.Closing IS NULL THEN 0 ELSE m.Closing - m.Opening - COALESCE((SELECT SUM(d.Liters) FROM dbo.FuelDeliveries d WHERE d.ShiftId = m.ShiftId AND d.PositionId = m.PositionId), 0) END
                FROM dbo.FuelMeters m JOIN dbo.StationShifts f ON f.LegacyShiftId = m.ShiftId
                WHERE NOT EXISTS (SELECT 1 FROM dbo.StationShiftNozzleMeters n WHERE n.StationShiftId = f.Id AND n.PositionId = m.PositionId);
            UPDATE d SET StationShiftId = s.StationShiftId
                FROM dbo.FuelDeliveries d JOIN dbo.Shifts s ON s.Id = d.ShiftId
                WHERE d.StationShiftId IS NULL AND s.StationShiftId IS NOT NULL;

            UPDATE d SET OrderId = links.OrderId
                FROM dbo.FuelDeliveries d
                CROSS APPLY (SELECT MIN(ol.OrderId) AS OrderId, COUNT(DISTINCT ol.OrderId) AS OrderCount
                    FROM dbo.OrderLines ol WHERE ol.FuelDeliveryId = d.Id) links
                WHERE d.OrderId IS NULL AND links.OrderCount = 1
                  AND NOT EXISTS (SELECT 1 FROM dbo.Orders o WHERE o.Id = links.OrderId AND o.Status = 5
                      AND NOT EXISTS (SELECT 1 FROM dbo.Payments p WHERE p.OrderId = o.Id));

            INSERT INTO dbo.FuelExceptions (ClientRef, BranchId, StationShiftId, FuelDeliveryId, Kind, Description, Reason, Status, ReportedById, CreatedAt)
                SELECT NEWID(), d.BranchId, d.StationShiftId, d.Id, N'LegacyLinkConflict',
                    N'Historical fueling is linked to more than one order and needs review.',
                    N'Imported during fuel-operations schema upgrade; no link was selected automatically.', 0, NULL, SYSUTCDATETIME()
                FROM dbo.FuelDeliveries d
                WHERE (SELECT COUNT(DISTINCT ol.OrderId) FROM dbo.OrderLines ol WHERE ol.FuelDeliveryId = d.Id) > 1
                  AND NOT EXISTS (SELECT 1 FROM dbo.FuelExceptions x WHERE x.FuelDeliveryId = d.Id AND x.Kind = N'LegacyLinkConflict');

            IF NOT EXISTS (SELECT 1 FROM dbo.Counters WHERE [Key] = N'fuel-operations-permissions')
            BEGIN
                INSERT INTO dbo.RolePermissions (RoleId, Permission)
                    SELECT r.Id, p.Permission
                    FROM dbo.Roles r
                    CROSS JOIN (VALUES
                        (N'Manager', N'fuel.inventory.manage'), (N'Manager', N'fuel.reconciliation.approve'),
                        (N'Admin', N'fuel.inventory.manage'), (N'Admin', N'fuel.reconciliation.approve'), (N'Admin', N'fuel.controller.manage'),
                        (N'SuperAdmin', N'fuel.inventory.manage'), (N'SuperAdmin', N'fuel.reconciliation.approve'), (N'SuperAdmin', N'fuel.controller.manage')
                    ) p(SystemKey, Permission)
                    WHERE r.SystemKey = p.SystemKey
                      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.Permission = p.Permission);
                INSERT INTO dbo.Counters ([Key], [Value]) VALUES (N'fuel-operations-permissions', 1);
            END;
            """,
            ct);
    }
}

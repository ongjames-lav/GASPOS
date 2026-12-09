using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace IlawAtbp.Api.Data;

/// <summary>
/// Backing context for the showroom POS. Schema is created with
/// <see cref="Microsoft.EntityFrameworkCore.DatabaseFacade.EnsureCreated"/> rather than
/// migrations: the installed dotnet-ef tool is v10 and cannot drive a net9.0 project, and
/// EnsureCreated avoids emitting T-SQL that SQL Server 2014 cannot parse.
/// </summary>
public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Associate> Associates => Set<Associate>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Inventory> Inventory => Set<Inventory>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ReturnRequest> ReturnRequests => Set<ReturnRequest>();
    public DbSet<ReturnLine> ReturnLines => Set<ReturnLine>();
    public DbSet<Counter> Counters => Set<Counter>();
    public DbSet<FloorZone> FloorZones => Set<FloorZone>();
    public DbSet<Wishlist> Wishlists => Set<Wishlist>();
    public DbSet<WishlistLine> WishlistLines => Set<WishlistLine>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<BusinessSettings> Settings => Set<BusinessSettings>();
    public DbSet<BusinessLogo> Logos => Set<BusinessLogo>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<PriceRule> PriceRules => Set<PriceRule>();
    public DbSet<PointsEntry> PointsEntries => Set<PointsEntry>();
    public DbSet<TenderSetup> TenderSetups => Set<TenderSetup>();
    public DbSet<OtherTender> OtherTenders => Set<OtherTender>();
    public DbSet<DeliveryReceipt> DeliveryReceipts => Set<DeliveryReceipt>();
    public DbSet<TenantRecord> Tenants => Set<TenantRecord>();
    public DbSet<LicenseSettings> LicenseSettings => Set<LicenseSettings>();
    public DbSet<StaffLicense> StaffLicenses => Set<StaffLicense>();
    public DbSet<BranchPrice> BranchPrices => Set<BranchPrice>();
    public DbSet<BranchStockLevel> BranchStockLevels => Set<BranchStockLevel>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();
    public DbSet<DeliveryReceiptItem> DeliveryReceiptItems => Set<DeliveryReceiptItem>();
    public DbSet<RoleDef> Roles => Set<RoleDef>();
    public DbSet<ProductCategory> Categories => Set<ProductCategory>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<TaxClass> TaxClasses => Set<TaxClass>();
    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();
    public DbSet<FuelGrade> FuelGrades => Set<FuelGrade>();
    public DbSet<FuelPosition> FuelPositions => Set<FuelPosition>();
    public DbSet<FuelDelivery> FuelDeliveries => Set<FuelDelivery>();
    public DbSet<FuelMeter> FuelMeters => Set<FuelMeter>();
    public DbSet<StationShift> StationShifts => Set<StationShift>();
    public DbSet<StationShiftNozzleMeter> StationShiftNozzleMeters => Set<StationShiftNozzleMeter>();
    public DbSet<FuelTank> FuelTanks => Set<FuelTank>();
    public DbSet<FuelMovement> FuelMovements => Set<FuelMovement>();
    public DbSet<FuelSupplier> FuelSuppliers => Set<FuelSupplier>();
    public DbSet<FuelReceipt> FuelReceipts => Set<FuelReceipt>();
    public DbSet<FuelTankMeasurement> FuelTankMeasurements => Set<FuelTankMeasurement>();
    public DbSet<FuelPriceHistory> FuelPriceHistories => Set<FuelPriceHistory>();
    public DbSet<FuelException> FuelExceptions => Set<FuelException>();
    public DbSet<FuelController> FuelControllers => Set<FuelController>();
    public DbSet<FuelControllerEvent> FuelControllerEvents => Set<FuelControllerEvent>();
    public DbSet<FuelControllerMapping> FuelControllerMappings => Set<FuelControllerMapping>();
    public DbSet<FuelManualFallback> FuelManualFallbacks => Set<FuelManualFallback>();
    public DbSet<CustomerGroup> CustomerGroups => Set<CustomerGroup>();
    public DbSet<ProductAttribute> ProductAttributes => Set<ProductAttribute>();
    public DbSet<ProductOption> ProductOptions => Set<ProductOption>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<PromotionItem> PromotionItems => Set<PromotionItem>();
    public DbSet<OrderPromotion> OrderPromotions => Set<OrderPromotion>();
    public DbSet<SpecialDiscount> SpecialDiscounts => Set<SpecialDiscount>();
    public DbSet<InvoiceTemplate> InvoiceTemplates => Set<InvoiceTemplate>();
    public DbSet<ZReading> ZReadings => Set<ZReading>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        FuelModel.Configure(b);
        b.Entity<LicenseSettings>().Property(x => x.Id).ValueGeneratedNever();
        b.Entity<StaffLicense>().Property(x => x.AssociateId).ValueGeneratedNever();
        b.Entity<StaffLicense>().HasOne<RoleDef>().WithMany().HasForeignKey(x => x.NextRoleId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Branch>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.FooterText).HasMaxLength(300);
            e.Property(x => x.BirBranchCode).HasMaxLength(5);
            e.Property(x => x.City).HasMaxLength(60);
            e.Property(x => x.TerminalCode).HasMaxLength(32);
            e.Property(x => x.Address).HasMaxLength(250);
            e.Property(x => x.PtuNumber).HasMaxLength(60);
            e.Property(x => x.MachineId).HasMaxLength(60);
            e.Property(x => x.SerialNumber).HasMaxLength(60);
        });

        b.Entity<InvoiceTemplate>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever(); // the single row, Id 1
            e.Property(x => x.Title).HasMaxLength(60);
            e.Property(x => x.OperatedBy).HasMaxLength(160);
            e.Property(x => x.FooterText).HasMaxLength(250);
        });

        b.Entity<FloorZone>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.Name }).IsUnique();
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Kind).HasMaxLength(16);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Wishlist>(e =>
        {
            e.HasIndex(x => x.ClientRef).IsUnique();
            e.Property(x => x.Mobile).HasMaxLength(40);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ClaimedByCustomer).WithMany().HasForeignKey(x => x.ClaimedByCustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ClaimedBy).WithMany().HasForeignKey(x => x.ClaimedById)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<WishlistLine>(e =>
        {
            e.Property(x => x.Finish).HasMaxLength(120);
            e.Property(x => x.ColorTemp).HasMaxLength(60);
            e.Property(x => x.Size).HasMaxLength(60);
            e.HasOne(x => x.Wishlist).WithMany(w => w.Lines).HasForeignKey(x => x.WishlistId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Associate>(e =>
        {
            e.HasIndex(x => x.EmployeeCode).IsUnique();
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Username).HasMaxLength(50);
            e.HasOne(x => x.RoleDef).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.EmployeeCode).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(120);
            // Restrict: retiring a branch must never delete its staff.
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Product>(e =>
        {
            e.HasIndex(x => x.Sku).IsUnique();
            e.Property(x => x.Sku).HasMaxLength(48);
            e.Property(x => x.Name).HasMaxLength(160);
            e.Property(x => x.Category).HasMaxLength(60);
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.Property(x => x.Cost).HasPrecision(18, 2);
            e.Property(x => x.ImageUrl).HasMaxLength(2048);
            e.Property(x => x.Finishes).HasMaxLength(500);
            e.Property(x => x.ColorTemps).HasMaxLength(200);
            e.Property(x => x.Sizes).HasMaxLength(200);
            e.Property(x => x.Rooms).HasMaxLength(200);
        });

        b.Entity<Inventory>(e =>
        {
            // One stock row per product, branch and variant ("" = the product as a whole).
            e.HasIndex(x => new { x.ProductId, x.BranchId, x.Variant }).IsUnique();
            e.Property(x => x.Variant).HasMaxLength(400);
            e.Property(x => x.Aisle).HasMaxLength(40);
            e.HasOne(x => x.Zone).WithMany().HasForeignKey(x => x.ZoneId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany(p => p.Inventory).HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<TenantRecord>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Host).HasMaxLength(200);
            e.Property(x => x.ProtectedConnection).HasMaxLength(2000);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.Host).IsUnique();
        });
        b.Entity<BranchPrice>(e =>
        {
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.HasIndex(x => new { x.BranchId, x.ProductId }).IsUnique();
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<BranchStockLevel>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.ProductId }).IsUnique();
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany(p => p.BranchLevels).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Customer>(e =>
        {
            e.Property(x => x.CustomerCode).HasMaxLength(40);
            e.HasIndex(x => x.CustomerCode).IsUnique();
            e.Property(x => x.Name).HasMaxLength(160);
            e.Property(x => x.Company).HasMaxLength(160);
            e.Property(x => x.Mobile).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(160);
            e.Property(x => x.Address).HasMaxLength(400);
            e.Property(x => x.Tin).HasMaxLength(32);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.CardUid).HasMaxLength(64);
            // EF filters a unique index on a nullable column to non-null rows: many customers have no card.
            e.HasIndex(x => x.CardUid).IsUnique();
            e.Property(x => x.TradeDiscountPercent).HasPrecision(5, 2);
        });

        b.Entity<Order>(e =>
        {
            e.HasIndex(x => x.Number).IsUnique();
            // The offline outbox replays sends keyed on this, so duplicates must be impossible.
            e.HasIndex(x => x.ClientRef).IsUnique();
            e.HasIndex(x => x.Status);
            e.Property(x => x.Number).HasMaxLength(24);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.Discount).HasPrecision(18, 2);
            e.Property(x => x.Total).HasPrecision(18, 2);
            e.Property(x => x.Tax).HasColumnName("VatIncluded").HasPrecision(18, 2);
            e.Property(x => x.TradeDiscountPercent).HasPrecision(5, 2);
            e.Property(x => x.ReceiptNumber).HasMaxLength(32);
            // One invoice number per branch: the running number is the BIR's sequence and must never repeat.
            e.HasIndex(x => new { x.BranchId, x.InvoiceNo }).IsUnique().HasFilter("[InvoiceNo] IS NOT NULL");

            // Every header relationship is Restrict. Besides matching the domain (a settled
            // order is a financial record), this is what keeps SQL Server from rejecting the
            // schema for multiple cascade paths: Branch -> Associate -> Order and
            // Branch -> Order would otherwise be two delete routes to the same row.
            e.HasOne(x => x.Associate).WithMany().HasForeignKey(x => x.AssociateId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany(c => c.Orders).HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OrderLine>(e =>
        {
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.Finish).HasMaxLength(120);
            e.Property(x => x.ColorTemp).HasMaxLength(60);
            e.Property(x => x.Size).HasMaxLength(60);
            e.HasOne(x => x.Order).WithMany(o => o.Lines).HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Payment>(e =>
        {
            // A retried tender must not take money twice; the client reference is the guard.
            e.HasIndex(x => x.ClientRef).IsUnique();
            e.HasIndex(x => x.OrderId);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Tendered).HasPrecision(18, 2);
            e.Property(x => x.ChangeGiven).HasPrecision(18, 2);
            e.Property(x => x.Reference).HasMaxLength(60);
            e.Property(x => x.MethodName).HasMaxLength(40);
            e.Property(x => x.Bank).HasMaxLength(60);
            e.HasOne(x => x.Order).WithMany(o => o.Payments).HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ReceivedBy).WithMany().HasForeignKey(x => x.ReceivedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ReturnRequest>(e =>
        {
            e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.Number).HasMaxLength(24);
            e.Property(x => x.InspectionNotes).HasMaxLength(4000);
            e.Property(x => x.GrossValue).HasPrecision(18, 2);
            e.Property(x => x.TradeReversal).HasPrecision(18, 2);
            e.Property(x => x.RefundTotal).HasPrecision(18, 2);
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Associate).WithMany().HasForeignKey(x => x.AssociateId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ReturnLine>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(200);
            e.Property(x => x.LineRefund).HasPrecision(18, 2);
            e.HasOne(x => x.ReturnRequest).WithMany(r => r.Lines).HasForeignKey(x => x.ReturnRequestId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OrderLine).WithMany().HasForeignKey(x => x.OrderLineId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Counter>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(32);
        });

        b.Entity<Shift>(e =>
        {
            e.Property(x => x.OpeningCash).HasPrecision(18, 2);
            e.Property(x => x.ExpectedCash).HasPrecision(18, 2);
            e.Property(x => x.ActualCash).HasPrecision(18, 2);
            e.Property(x => x.Variance).HasPrecision(18, 2);
            e.Property(x => x.ClosingReason).HasMaxLength(500);
            e.Property(x => x.TillLabel).HasMaxLength(60);
            e.HasIndex(x => new { x.BranchId, x.AssociateId }).IsUnique().HasFilter("[Status] = 0");
            e.HasIndex(x => new { x.BranchId, x.StationShiftId, x.TillNumber }).IsUnique().HasFilter("[Status] = 0 AND [TillNumber] IS NOT NULL");
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Associate).WithMany().HasForeignKey(x => x.AssociateId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StationShift>().WithMany().HasForeignKey(x => x.StationShiftId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CashMovement>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Reason).HasMaxLength(500);
            // Restrict on both: Shift -> Associate and CashMovement -> Associate would
            // otherwise be two cascade paths to the same row, same reason Order's FKs are.
            e.HasOne(x => x.Shift).WithMany().HasForeignKey(x => x.ShiftId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Associate).WithMany().HasForeignKey(x => x.AssociateId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<TaxClass>(e => e.Property(x => x.Rate).HasPrecision(9, 4));

        b.Entity<CustomerGroup>(e => e.Property(x => x.DefaultDiscountPercent).HasPrecision(5, 2));
        b.Entity<ProductCategory>(e =>
        {
            e.ToTable("Categories");
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(60);
        });
        b.Entity<RoleDef>(e =>
        {
            e.ToTable("Roles");
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.SystemKey).HasMaxLength(20);
            e.HasMany(x => x.Permissions).WithOne().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<RolePermission>(e =>
        {
            e.ToTable("RolePermissions");
            e.HasKey(x => new { x.RoleId, x.Permission });
            e.Property(x => x.Permission).HasMaxLength(64);
        });
        b.Entity<BusinessLogo>(e =>
        {
            e.ToTable("BusinessLogos");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.ContentType).HasMaxLength(40);
        });
        b.Entity<TenderSetup>(e =>
        {
            e.ToTable("TenderSetups");
            e.HasKey(x => x.Method);
            e.Property(x => x.Method).ValueGeneratedNever();
        });
        b.Entity<OtherTender>(e =>
        {
            e.ToTable("OtherTenders");
            e.Property(x => x.Name).HasMaxLength(40);
            e.HasIndex(x => x.Name).IsUnique();
        });
        b.Entity<DeliveryReceipt>(e =>
        {
            e.ToTable("DeliveryReceipts");
            e.Property(x => x.Prefix).HasMaxLength(10);
            e.Property(x => x.Reference).HasMaxLength(60);
            e.Property(x => x.Notes).HasMaxLength(300);
            e.Property(x => x.CancelReason).HasMaxLength(200);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.Discount).HasPrecision(18, 2);
            e.Property(x => x.Total).HasPrecision(18, 2);
            e.Ignore(x => x.Number);
            e.HasIndex(x => new { x.BranchId, x.No }).IsUnique();
            e.HasIndex(x => x.OrderId).IsUnique();
            e.HasIndex(x => new { x.BranchId, x.Status });
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.IssuedBy).WithMany().HasForeignKey(x => x.IssuedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CancelledBy).WithMany().HasForeignKey(x => x.CancelledById).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Items).WithOne(i => i.Receipt).HasForeignKey(i => i.ReceiptId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<DeliveryReceiptItem>(e =>
        {
            e.ToTable("DeliveryReceiptItems");
            e.Property(x => x.Name).HasMaxLength(160);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.LineTotal).HasPrecision(18, 2);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<StockTransfer>(e =>
        {
            e.ToTable("StockTransfers");
            e.Property(x => x.Number).HasMaxLength(30);
            e.Property(x => x.Reference).HasMaxLength(60);
            e.Property(x => x.Notes).HasMaxLength(300);
            e.Property(x => x.CancelReason).HasMaxLength(200);
            e.Property(x => x.Counterparty).HasMaxLength(40);
            e.Property(x => x.CounterpartyName).HasMaxLength(200);
            e.Property(x => x.CounterpartyBranch).HasMaxLength(120);
            e.Property(x => x.CounterpartyUser).HasMaxLength(120);
            e.HasIndex(x => x.Number).IsUnique();
            // Numbers between businesses come from their own counter, so only same-business transfers are unique per branch.
            e.HasIndex(x => new { x.FromBranchId, x.No }).IsUnique().HasFilter("[Counterparty] IS NULL");
            e.HasIndex(x => new { x.ToBranchId, x.Status });
            e.HasOne(x => x.From).WithMany().HasForeignKey(x => x.FromBranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.To).WithMany().HasForeignKey(x => x.ToBranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.SentBy).WithMany().HasForeignKey(x => x.SentById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DispatchedBy).WithMany().HasForeignKey(x => x.DispatchedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ReceivedBy).WithMany().HasForeignKey(x => x.ReceivedById).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines).WithOne(l => l.Transfer).HasForeignKey(l => l.TransferId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<StockTransferLine>(e =>
        {
            e.ToTable("StockTransferLines");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Reason).HasMaxLength(200);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<PointsEntry>(e =>
        {
            e.ToTable("PointsEntries");
            e.Property(x => x.Note).HasMaxLength(200);
            e.HasIndex(x => x.CustomerId);
            e.HasIndex(x => x.ClientRef).IsUnique();
        });
        b.Entity<PriceRule>(e =>
        {
            e.ToTable("PriceRules");
            e.Property(x => x.Value).HasPrecision(18, 2);
            // One rule per who and what; SQL Server treats NULLs as equal here, which is what makes this work.
            e.HasIndex(x => new { x.CustomerGroupId, x.CustomerId, x.ProductId, x.CategoryId }).IsUnique().HasFilter(null);
        });
        b.Entity<ProductImage>(e =>
        {
            e.ToTable("ProductImages");
            e.HasKey(x => x.ProductId);
            e.Property(x => x.ProductId).ValueGeneratedNever();
            e.Property(x => x.ContentType).HasMaxLength(40);
        });

        b.Entity<Product>(e =>
        {
            e.HasMany(x => x.Attributes).WithOne().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Options).WithOne().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Barcode).HasMaxLength(64);
            e.Property(x => x.Unit).HasMaxLength(16);
            e.HasIndex(x => x.Barcode);
        });
        b.Entity<Customer>(e =>
        {
            e.HasOne(x => x.Group).WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Restrict);
            // Every screen that shows a customer shows its group; load it wherever a customer loads.
            e.Navigation(x => x.Group).AutoInclude();
        });
        b.Entity<OrderLine>().Property(x => x.TaxRate).HasPrecision(9, 4);
        b.Entity<OrderLine>().Property(x => x.PromoDiscount).HasPrecision(18, 2);
        b.Entity<Order>(e =>
        {
            e.Property(x => x.PromoDiscount).HasPrecision(18, 2);
            e.Property(x => x.CouponCode).HasMaxLength(40);
            e.Property(x => x.SpecialCode).HasMaxLength(10);
            e.Property(x => x.SpecialName).HasMaxLength(60);
            e.Property(x => x.SpecialPercent).HasPrecision(5, 2);
            e.Property(x => x.HolderName).HasMaxLength(120);
            e.Property(x => x.HolderIdNumber).HasMaxLength(60);
            e.Property(x => x.HolderTin).HasMaxLength(30);
            e.Property(x => x.SpecialDiscount).HasPrecision(18, 2);
            e.Property(x => x.VatAdjustment).HasPrecision(18, 2);
            e.HasMany(x => x.Promotions).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            // Pricing replaces them and every receipt prints them, so they load with the order.
            e.Navigation(x => x.Promotions).AutoInclude();
        });
        b.Entity<SpecialDiscount>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(10);
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Percent).HasPrecision(5, 2);
        });
        b.Entity<Promotion>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Code).HasMaxLength(40);
            e.HasIndex(x => x.Code);
            e.Property(x => x.Percent).HasPrecision(5, 2);
            e.Property(x => x.BundlePrice).HasPrecision(18, 2);
            e.Property(x => x.MinimumSpend).HasPrecision(18, 2);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.PromotionId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<PromotionItem>(e =>
        {
            e.Property(x => x.Category).HasMaxLength(60);
            e.Property(x => x.Price).HasPrecision(18, 2);
        });
        b.Entity<OrderPromotion>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Saving).HasPrecision(18, 2);
            e.HasIndex(x => x.PromotionId);
        });

        b.Entity<BusinessSettings>(e =>
        {
            e.ToTable("BusinessSettings");
            e.Property(x => x.Id).ValueGeneratedNever();
            // Defaults in the database too: the settings row is seeded by raw SQL that names only the older columns.
            e.Property(x => x.PointsEnabled).HasDefaultValueSql("0");
            e.Property(x => x.StockroomEnabled).HasDefaultValueSql("0");
            e.Property(x => x.AdvanceOrdersEnabled).HasDefaultValueSql("0");
            e.Property(x => x.DrEnabled).HasDefaultValueSql("0");
            e.Property(x => x.BranchPricing).HasDefaultValueSql("0");
            e.Property(x => x.VatRegistered).HasDefaultValueSql("1");
            e.Property(x => x.BranchEditsCatalogue).HasDefaultValueSql("0");
            e.Property(x => x.IdleTimeoutMinutes).HasDefaultValueSql("5");
            e.Property(x => x.HeadingFont).HasMaxLength(24).HasDefaultValue("playfair");
            e.Property(x => x.InterfaceFont).HasMaxLength(24).HasDefaultValue("inter");
            e.Property(x => x.DrPrefix).HasMaxLength(10).HasDefaultValueSql("'DR'");
            e.Property(x => x.DrFooter).HasDefaultValueSql("''");
            e.Property(x => x.SpendPerPoint).HasPrecision(18, 2).HasDefaultValueSql("100");
            e.Property(x => x.PointValue).HasPrecision(18, 2).HasDefaultValueSql("1");
        });

        b.Entity<UserSession>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.DeviceId).HasMaxLength(64);
            e.HasIndex(x => new { x.SignedOutAt, x.LastSeenAt });
        });

        b.Entity<AuditEvent>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(100);
            e.Property(x => x.EntityType).HasMaxLength(100);
            e.Property(x => x.EntityId).HasMaxLength(100);
            e.Property(x => x.Reason).HasMaxLength(500);
        });

        b.Entity<Order>().Property(x => x.DrNumber).HasMaxLength(24);
        b.Entity<Order>().Property(x => x.CardLast4).HasMaxLength(4);
        b.Entity<Payment>().HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Entity<ReturnRequest>().HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Entity<FuelReceipt>(e =>
        {
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Tank).WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Reference).HasMaxLength(80);
            e.Property(x => x.InvoicedLiters).HasPrecision(18, 3);
            e.Property(x => x.VerifiedLiters).HasPrecision(18, 3);
            e.Property(x => x.DifferenceLiters).HasPrecision(18, 3);
            e.HasIndex(x => new { x.BranchId, x.ClientRef }).IsUnique();
            e.HasIndex(x => new { x.BranchId, x.SupplierId, x.Reference }).IsUnique();
        });

        // BIR: void / cancel numbers per branch, the end-of-day Z-reading, zero-rated lines, the supplier's accreditation.
        b.Entity<Order>().HasIndex(x => new { x.BranchId, x.VoidNo }).IsUnique().HasFilter("[VoidNo] IS NOT NULL");
        b.Entity<Order>().HasIndex(x => new { x.BranchId, x.CancelNo }).IsUnique().HasFilter("[CancelNo] IS NOT NULL");
        b.Entity<Branch>().Property(x => x.GeoEnabled).HasDefaultValueSql("0");
        b.Entity<Branch>().Property(x => x.GeoRadiusM).HasDefaultValueSql("150");
        b.Entity<Order>().Property(x => x.VoidReason).HasMaxLength(250);
        b.Entity<Order>().Property(x => x.VoidApprovedBy).HasMaxLength(120);
        b.Entity<TaxClass>().Property(x => x.ZeroRated).HasDefaultValueSql("0");
        b.Entity<OrderLine>().Property(x => x.ZeroRated).HasDefaultValueSql("0");
        b.Entity<InvoiceTemplate>(e =>
        {
            e.Property(x => x.ShowSupplier).HasDefaultValueSql("1");
            e.Property(x => x.BusinessStyle).HasMaxLength(160).HasDefaultValueSql("''");
            e.Property(x => x.SupplierName).HasMaxLength(160).HasDefaultValueSql("''");
            e.Property(x => x.SupplierAddress).HasMaxLength(250).HasDefaultValueSql("''");
            e.Property(x => x.SupplierTin).HasMaxLength(30).HasDefaultValueSql("''");
            e.Property(x => x.AccreditationNo).HasMaxLength(60).HasDefaultValueSql("''");
        });
        b.Entity<ZReading>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.ZCounter }).IsUnique();
            // One Z-reading per terminal per business date: after it, nothing more is recorded for that date.
            e.HasIndex(x => new { x.BranchId, x.BusinessDate }).IsUnique();
            e.Property(x => x.PrevAccum).HasPrecision(18, 2);
            e.Property(x => x.PresAccum).HasPrecision(18, 2);
            e.Property(x => x.ManualInvoiceFrom).HasMaxLength(30);
            e.Property(x => x.ManualInvoiceTo).HasMaxLength(30);
            e.Property(x => x.Remarks).HasMaxLength(250);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ClosedBy).WithMany().HasForeignKey(x => x.ClosedById).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Shift>().HasOne<ZReading>().WithMany().HasForeignKey(x => x.ZReadingId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>
    /// Atomically takes the next value for a named counter.
    ///
    /// A single UPDATE ... OUTPUT statement is used rather than an UPDATE followed by a
    /// SELECT: the OUTPUT form returns the post-increment value while still holding the
    /// row's update lock, so two tablets racing here cannot be handed the same number.
    /// </summary>
    public async Task<int> NextValueAsync(string key, CancellationToken ct = default)
    {
        var conn = Database.GetDbConnection();
        var openedHere = conn.State != ConnectionState.Open;
        if (openedHere)
            await Database.OpenConnectionAsync(ct);

        try
        {
            await using var cmd = conn.CreateCommand();
            if (Database.CurrentTransaction is not null)
                cmd.Transaction = Database.CurrentTransaction.GetDbTransaction();

            cmd.CommandText = "UPDATE Counters SET [Value] = [Value] + 1 OUTPUT inserted.[Value] WHERE [Key] = @key";
            var param = cmd.CreateParameter();
            param.ParameterName = "@key";
            param.Value = key;
            cmd.Parameters.Add(param);

            var taken = await cmd.ExecuteScalarAsync(ct);
            if (taken is not null)
                return Convert.ToInt32(taken);
        }
        finally
        {
            if (openedHere)
                await Database.CloseConnectionAsync();
        }

        // Counter row missing (fresh or manually pruned database): seed it and take 1.
        Counters.Add(new Counter { Key = key, Value = 1 });
        await SaveChangesAsync(ct);
        return 1;
    }
}

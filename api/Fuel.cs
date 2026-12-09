using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

public sealed class UnitOfMeasure
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public sealed class FuelGrade
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int BranchId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal PricePerLiter { get; set; }
    public bool Active { get; set; }
}

public sealed class FuelPosition
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public string Label { get; set; } = "";
    public int GradeId { get; set; }
    public FuelGrade Grade { get; set; } = null!;
    public int? TankId { get; set; }
    public bool Active { get; set; }
}

public sealed class FuelDelivery
{
    public int Id { get; set; }
    public Guid ClientRef { get; set; }
    public int BranchId { get; set; }
    public int? ShiftId { get; set; }
    public int? StationShiftId { get; set; }
    public int PositionId { get; set; }
    public int ProductId { get; set; }
    public int? AssociateId { get; set; }
    public int? OrderId { get; set; }
    public Order? Order { get; set; }
    public string GradeName { get; set; } = "";
    public string PositionLabel { get; set; } = "";
    public decimal Liters { get; set; }
    public decimal PricePerLiter { get; set; }
    public decimal Total { get; set; }
    public decimal TaxRate { get; set; }
    public bool ZeroRated { get; set; }
    public DateTime DispensedAt { get; set; }
    public FuelEntrySource Source { get; set; } = FuelEntrySource.Manual;
    public string? ControllerEventKey { get; set; }
    public bool RequiresReview { get; set; }
}

public sealed class FuelMeter
{
    public int ShiftId { get; set; }
    public int PositionId { get; set; }
    public string PositionLabel { get; set; } = "";
    public decimal Opening { get; set; }
    public decimal? Closing { get; set; }
    public int? UnpaidAtClose { get; set; }
}

public static class FuelModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<UnitOfMeasure>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(12);
            e.Property(x => x.Name).HasMaxLength(80);
            e.HasIndex(x => x.Code).IsUnique();
        });
        model.Entity<FuelGrade>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(24);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.PricePerLiter).HasPrecision(18, 3);
            e.HasIndex(x => new { x.BranchId, x.Code }).IsUnique();
            e.HasOne(x => x.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelPosition>(e =>
        {
            e.Property(x => x.Label).HasMaxLength(60);
            e.HasIndex(x => new { x.BranchId, x.Label }).IsUnique();
            e.HasOne(x => x.Grade).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelTank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.TankId);
        });
        model.Entity<FuelDelivery>(e =>
        {
            e.Property(x => x.GradeName).HasMaxLength(100);
            e.Property(x => x.PositionLabel).HasMaxLength(60);
            e.Property(x => x.Liters).HasPrecision(18, 3);
            e.Property(x => x.PricePerLiter).HasPrecision(18, 3);
            e.Property(x => x.Total).HasPrecision(18, 2);
            e.Property(x => x.TaxRate).HasPrecision(9, 4);
            e.Property(x => x.OrderId).IsConcurrencyToken();
            e.HasIndex(x => new { x.BranchId, x.ClientRef }).IsUnique();
            e.HasIndex(x => new { x.BranchId, x.ShiftId, x.PositionId });
            e.HasIndex(x => new { x.BranchId, x.StationShiftId, x.PositionId });
            e.Property(x => x.Source).HasConversion<int>();
            e.Property(x => x.ControllerEventKey).HasMaxLength(120);
            e.Property(x => x.RequiresReview).HasDefaultValue(false);
            e.HasOne<StationShift>().WithMany().HasForeignKey(x => x.StationShiftId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelMeter>(e =>
        {
            e.HasKey(x => new { x.ShiftId, x.PositionId });
            e.Property(x => x.PositionLabel).HasMaxLength(60);
            e.Property(x => x.Opening).HasPrecision(18, 3);
            e.Property(x => x.Closing).HasPrecision(18, 3);
            e.Property(x => x.Closing).IsConcurrencyToken();
        });
        model.Entity<Product>().Property(x => x.FuelOnly).HasDefaultValue(false);
        model.Entity<OrderLine>(e =>
        {
            e.Property(x => x.UnitCode).HasMaxLength(12).HasDefaultValue("PC");
            e.Property(x => x.FuelName).HasMaxLength(100);
            e.Property(x => x.FuelPositionLabel).HasMaxLength(60);
            e.Property(x => x.FuelLiters).HasPrecision(18, 3);
            e.Property(x => x.FuelPricePerLiter).HasPrecision(18, 3);
        });
        FuelOperationsModel.Configure(model);
    }
}

public enum FuelEntrySource { Manual = 0, Pts2 = 1 }

public sealed class StationShift
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public int OpenedById { get; set; }
    public int? ClosedById { get; set; }
    public int? ApprovedById { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public ShiftStatus Status { get; set; }
    public int? PreviousStationShiftId { get; set; }
    public int? LegacyShiftId { get; set; }
    public string? ClosingReason { get; set; }
    public string? OutstandingFuelJson { get; set; }
    public string? ClosingSnapshotJson { get; set; }
}

public sealed class StationShiftNozzleMeter
{
    public int StationShiftId { get; set; }
    public int PositionId { get; set; }
    public string PositionLabel { get; set; } = "";
    public decimal Opening { get; set; }
    public decimal? Closing { get; set; }
    public decimal RecordedLiters { get; set; }
    public decimal VarianceLiters { get; set; }
    public decimal ReadingResolution { get; set; } = 0.001m;
    public decimal? ControllerOpening { get; set; }
    public decimal? ControllerClosing { get; set; }
}

public sealed class FuelTank
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public int GradeId { get; set; }
    public FuelGrade Grade { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public decimal CapacityLiters { get; set; }
    public decimal VarianceToleranceLiters { get; set; }
    public bool Active { get; set; } = true;
}

public enum FuelMovementKind { OpeningBalance = 0, SupplierReceipt = 1, Dispensing = 2, TestDraw = 3, ReturnToTank = 4, Adjustment = 5, Reversal = 6 }

public sealed class FuelMovement
{
    public long Id { get; set; }
    public Guid ClientRef { get; set; }
    public int BranchId { get; set; }
    public int TankId { get; set; }
    public int? StationShiftId { get; set; }
    public int? PositionId { get; set; }
    public int? FuelDeliveryId { get; set; }
    public long? RelatedMovementId { get; set; }
    public int? CreatedById { get; set; }
    public int? ApprovedById { get; set; }
    public FuelMovementKind Kind { get; set; }
    /// <summary>Positive liters enter the tank; negative liters leave it.</summary>
    public decimal QuantityLiters { get; set; }
    public string Reason { get; set; } = "";
    public string SourceRef { get; set; } = "";
    public DateTime OccurredAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public enum FuelReceiptStatus { Draft = 0, Approved = 1, Cancelled = 2 }

public sealed class FuelSupplier
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public string Name { get; set; } = "";
    public string? Tin { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class FuelReceipt
{
    public int Id { get; set; }
    public Guid ClientRef { get; set; }
    public int BranchId { get; set; }
    public int? StationShiftId { get; set; }
    public int SupplierId { get; set; }
    public FuelSupplier Supplier { get; set; } = null!;
    public int TankId { get; set; }
    public FuelTank Tank { get; set; } = null!;
    public string Reference { get; set; } = "";
    public decimal InvoicedLiters { get; set; }
    public decimal VerifiedLiters { get; set; }
    public decimal DifferenceLiters { get; set; }
    public FuelReceiptStatus Status { get; set; }
    public int CreatedById { get; set; }
    public int? ApprovedById { get; set; }
    public DateTime ReceivedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public long? MovementId { get; set; }
    public string? Notes { get; set; }
}

public enum FuelMeasurementSource { ManualDip = 0, Pts2Gauge = 1 }

public sealed class FuelTankMeasurement
{
    public long Id { get; set; }
    public Guid ClientRef { get; set; }
    public int BranchId { get; set; }
    public int TankId { get; set; }
    public int? StationShiftId { get; set; }
    public FuelMeasurementSource Source { get; set; }
    public decimal ObservedLiters { get; set; }
    public decimal? RawLevel { get; set; }
    public string? RawUnit { get; set; }
    public decimal ResolutionLiters { get; set; }
    public DateTime MeasuredAt { get; set; }
    public DateTime ReceivedAt { get; set; }
    public int? RecordedById { get; set; }
    public string? ControllerEventKey { get; set; }
    public string? Notes { get; set; }
}

public sealed class FuelPriceHistory
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int GradeId { get; set; }
    public decimal PricePerLiter { get; set; }
    public DateTime EffectiveAt { get; set; }
    public int? ChangedById { get; set; }
    public string? Reason { get; set; }
}

public enum FuelExceptionStatus { Open = 0, Approved = 1, Rejected = 2, Resolved = 3 }

public sealed class FuelException
{
    public long Id { get; set; }
    public Guid ClientRef { get; set; }
    public int BranchId { get; set; }
    public int? StationShiftId { get; set; }
    public int? PositionId { get; set; }
    public int? TankId { get; set; }
    public int? FuelDeliveryId { get; set; }
    public long? RelatedMovementId { get; set; }
    public long? ControllerEventId { get; set; }
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    public string Reason { get; set; } = "";
    public FuelExceptionStatus Status { get; set; }
    public int? ReportedById { get; set; }
    public int? ReviewedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public sealed class FuelController
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public string ControllerCode { get; set; } = "";
    public byte[] CredentialHash { get; set; } = [];
    public string AdapterVersion { get; set; } = "pts2.normalized.v1";
    public bool Active { get; set; } = true;
    public DateTime? LastSeenAt { get; set; }
}

public sealed class FuelControllerEvent
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int ControllerId { get; set; }
    public int? StationShiftId { get; set; }
    public int? MatchedReceiptId { get; set; }
    public int? PositionId { get; set; }
    public int? TankId { get; set; }
    public string EventKey { get; set; } = "";
    public string EventType { get; set; } = "";
    public string? EquipmentKey { get; set; }
    public DateTime DeviceAt { get; set; }
    public DateTime ReceivedAt { get; set; }
    public decimal? Liters { get; set; }
    public decimal? PricePerLiter { get; set; }
    public decimal? Amount { get; set; }
    public decimal? CumulativeLiters { get; set; }
    public string? EquipmentStatus { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string ProcessingStatus { get; set; } = "Received";
    public long? MovementId { get; set; }
    public int? FuelDeliveryId { get; set; }
}

public sealed class FuelControllerMapping
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public int ControllerId { get; set; }
    public string EquipmentKey { get; set; } = "";
    public string EquipmentType { get; set; } = "Nozzle";
    public int? PositionId { get; set; }
    public int? TankId { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class FuelManualFallback
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public int StationShiftId { get; set; }
    public int PositionId { get; set; }
    public string Reason { get; set; } = "";
    public int EnabledById { get; set; }
    public DateTime EnabledAt { get; set; }
    public DateTime? DisabledAt { get; set; }
    public int? DisabledById { get; set; }
}

public static class FuelOperationsModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<StationShift>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.LegacyShiftId }).IsUnique().HasFilter("[LegacyShiftId] IS NOT NULL");
            e.HasIndex(x => new { x.BranchId, x.Status, x.OpenedAt });
            e.HasIndex(x => x.BranchId).IsUnique().HasFilter("[Status] = 0 AND [LegacyShiftId] IS NULL");
            e.Property(x => x.ClosingReason).HasMaxLength(500);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Associate>().WithMany().HasForeignKey(x => x.OpenedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Associate>().WithMany().HasForeignKey(x => x.ClosedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Associate>().WithMany().HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<StationShiftNozzleMeter>(e =>
        {
            e.HasKey(x => new { x.StationShiftId, x.PositionId });
            e.Property(x => x.PositionLabel).HasMaxLength(60);
            e.Property(x => x.Opening).HasPrecision(18, 3);
            e.Property(x => x.Closing).HasPrecision(18, 3);
            e.Property(x => x.RecordedLiters).HasPrecision(18, 3);
            e.Property(x => x.VarianceLiters).HasPrecision(18, 3);
            e.Property(x => x.ReadingResolution).HasPrecision(18, 3);
            e.Property(x => x.ControllerOpening).HasPrecision(18, 3);
            e.Property(x => x.ControllerClosing).HasPrecision(18, 3);
            e.HasOne<StationShift>().WithMany().HasForeignKey(x => x.StationShiftId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelPosition>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelTank>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.Code }).IsUnique();
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Code).HasMaxLength(24);
            e.Property(x => x.CapacityLiters).HasPrecision(18, 3);
            e.Property(x => x.VarianceToleranceLiters).HasPrecision(18, 3);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Grade).WithMany().HasForeignKey(x => x.GradeId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelMovement>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.ClientRef }).IsUnique();
            e.HasIndex(x => new { x.TankId, x.OccurredAt });
            e.HasIndex(x => x.FuelDeliveryId).IsUnique().HasFilter("[FuelDeliveryId] IS NOT NULL");
            e.HasIndex(x => x.RelatedMovementId).IsUnique().HasFilter("[RelatedMovementId] IS NOT NULL");
            e.Property(x => x.QuantityLiters).HasPrecision(18, 3);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.SourceRef).HasMaxLength(120);
            e.HasOne<FuelTank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StationShift>().WithMany().HasForeignKey(x => x.StationShiftId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelPosition>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelDelivery>().WithMany().HasForeignKey(x => x.FuelDeliveryId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelSupplier>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.Name }).IsUnique();
            e.Property(x => x.Name).HasMaxLength(160);
            e.Property(x => x.Tin).HasMaxLength(32);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelReceipt>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.ClientRef }).IsUnique();
            e.HasIndex(x => new { x.BranchId, x.SupplierId, x.Reference }).IsUnique();
            e.Property(x => x.Reference).HasMaxLength(80);
            e.Property(x => x.InvoicedLiters).HasPrecision(18, 3);
            e.Property(x => x.VerifiedLiters).HasPrecision(18, 3);
            e.Property(x => x.DifferenceLiters).HasPrecision(18, 3);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StationShift>().WithMany().HasForeignKey(x => x.StationShiftId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelSupplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelTank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelTankMeasurement>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.ClientRef }).IsUnique();
            e.HasIndex(x => new { x.TankId, x.MeasuredAt });
            e.Property(x => x.ObservedLiters).HasPrecision(18, 3);
            e.Property(x => x.RawLevel).HasPrecision(18, 3);
            e.Property(x => x.RawUnit).HasMaxLength(24);
            e.Property(x => x.ResolutionLiters).HasPrecision(18, 3);
            e.Property(x => x.ControllerEventKey).HasMaxLength(120);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelTank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StationShift>().WithMany().HasForeignKey(x => x.StationShiftId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelPriceHistory>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.GradeId, x.EffectiveAt });
            e.Property(x => x.PricePerLiter).HasPrecision(18, 3);
            e.Property(x => x.Reason).HasMaxLength(300);
            e.HasOne<FuelGrade>().WithMany().HasForeignKey(x => x.GradeId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelException>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.Status, x.CreatedAt });
            e.HasIndex(x => new { x.BranchId, x.ClientRef }).IsUnique();
            e.Property(x => x.Kind).HasMaxLength(40);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StationShift>().WithMany().HasForeignKey(x => x.StationShiftId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelPosition>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelTank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelDelivery>().WithMany().HasForeignKey(x => x.FuelDeliveryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelControllerEvent>().WithMany().HasForeignKey(x => x.ControllerEventId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelController>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.ControllerCode }).IsUnique();
            e.Property(x => x.ControllerCode).HasMaxLength(64);
            e.Property(x => x.CredentialHash).HasMaxLength(32);
            e.Property(x => x.AdapterVersion).HasMaxLength(40);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelControllerEvent>(e =>
        {
            e.HasIndex(x => new { x.ControllerId, x.EventKey }).IsUnique();
            e.HasIndex(x => new { x.BranchId, x.ProcessingStatus, x.ReceivedAt });
            e.Property(x => x.EventKey).HasMaxLength(120);
            e.Property(x => x.EventType).HasMaxLength(40);
            e.Property(x => x.EquipmentKey).HasMaxLength(80);
            e.Property(x => x.PayloadJson).HasColumnType("nvarchar(max)");
            e.Property(x => x.ProcessingStatus).HasMaxLength(24);
            e.Property(x => x.Liters).HasPrecision(18, 3);
            e.Property(x => x.PricePerLiter).HasPrecision(18, 3);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.CumulativeLiters).HasPrecision(18, 3);
            e.Property(x => x.EquipmentStatus).HasMaxLength(40);
            e.HasOne<FuelController>().WithMany().HasForeignKey(x => x.ControllerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StationShift>().WithMany().HasForeignKey(x => x.StationShiftId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelPosition>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelTank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelReceipt>().WithMany().HasForeignKey(x => x.MatchedReceiptId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelControllerMapping>(e =>
        {
            e.HasIndex(x => new { x.ControllerId, x.EquipmentKey }).IsUnique();
            e.Property(x => x.EquipmentKey).HasMaxLength(80);
            e.Property(x => x.EquipmentType).HasMaxLength(24);
            e.HasOne<FuelController>().WithMany().HasForeignKey(x => x.ControllerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelPosition>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelTank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FuelManualFallback>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.StationShiftId, x.PositionId }).IsUnique().HasFilter("[DisabledAt] IS NULL");
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StationShift>().WithMany().HasForeignKey(x => x.StationShiftId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FuelPosition>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

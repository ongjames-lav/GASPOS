using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class FuelOperationsEndpoints
{
    public sealed record TankInput(int? Id, string? Code, string? Name, int GradeId, decimal CapacityLiters,
        decimal VarianceToleranceLiters, bool Active);
    public sealed record SupplierInput(int? Id, string? Name, string? Tin, bool Active);
    public sealed record OpeningBalanceInput(Guid ClientRef, decimal MeasuredLiters, decimal? RawLevel,
        string? RawUnit, decimal ResolutionLiters, DateTime? MeasuredAt, string? Reason);
    public sealed record MeasurementInput(Guid ClientRef, decimal ObservedLiters, decimal? RawLevel,
        string? RawUnit, decimal ResolutionLiters, DateTime? MeasuredAt, string? Notes);
    public sealed record ReceiptInput(Guid ClientRef, int SupplierId, int TankId, string? Reference,
        decimal InvoicedLiters, decimal VerifiedLiters, DateTime? ReceivedAt, string? Notes);
    public sealed record ReceiptApproval(string? Reason);
    public sealed record MovementInput(Guid ClientRef, FuelMovementKind Kind, decimal Liters,
        string? Reason, int? PositionId, long? RelatedMovementId);
    public sealed record ExceptionInput(Guid ClientRef, int? StationShiftId, int? PositionId, int? TankId,
        int? FuelDeliveryId, string? Kind, string? Description, string? Reason);
    public sealed record ExceptionReview(bool Approve, string? Reason);
    public sealed record ControllerInput(string? ControllerCode);
    public sealed record ControllerMappingInput(int? Id, string? EquipmentKey, string? EquipmentType,
        int? PositionId, int? TankId, bool Active);
    public sealed record FallbackInput(string? Reason);
    public sealed record ControllerEventReview(string? Decision, int? FuelDeliveryId, int? ReceiptId,
        int? StationShiftId, string? Reason);
    public sealed record Pts2NormalizedEvent(string? EventKey, string? EventType, string? EquipmentKey,
        DateTime DeviceAt, decimal? Liters, decimal? PricePerLiter, decimal? Amount, decimal? CumulativeLiters,
        string? Status, JsonElement Data);

    public static void MapFuelOperationsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/fuel");

        group.MapGet("/operations", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.AuditView, Perm.FuelInventoryManage,
                    Perm.FuelControllerManage, Perm.FuelReconciliationApprove) is { } denied) return denied;
            var branch = FuelEndpoints.Branch(user);
            var tanks = await db.FuelTanks.AsNoTracking().Where(x => x.BranchId == branch).OrderBy(x => x.Code)
                .Select(x => new
                {
                    x.Id, x.Code, x.Name, x.GradeId, Grade = x.Grade.Name, x.CapacityLiters, x.VarianceToleranceLiters, x.Active,
                    BookLiters = db.FuelMovements.Where(m => m.TankId == x.Id).Sum(m => (decimal?)m.QuantityLiters) ?? 0m,
                    HasOpeningBalance = db.FuelMovements.Any(m => m.TankId == x.Id && m.Kind == FuelMovementKind.OpeningBalance),
                    LastMeasurement = db.FuelTankMeasurements.Where(m => m.TankId == x.Id).OrderByDescending(m => m.MeasuredAt)
                        .Select(m => (decimal?)m.ObservedLiters).FirstOrDefault(),
                }).ToListAsync(ct);
            var suppliers = await db.FuelSuppliers.AsNoTracking().Where(x => x.BranchId == branch).OrderBy(x => x.Name).ToListAsync(ct);
            var receipts = await db.FuelReceipts.AsNoTracking().Where(x => x.BranchId == branch).OrderByDescending(x => x.CreatedAt).Take(100)
                .Select(x => new { x.Id, x.Reference, x.SupplierId, Supplier = x.Supplier.Name, x.TankId, Tank = x.Tank.Name,
                    x.InvoicedLiters, x.VerifiedLiters, x.DifferenceLiters, x.Status, x.ReceivedAt, x.ApprovedAt, x.Notes }).ToListAsync(ct);
            var measurements = await db.FuelTankMeasurements.AsNoTracking().Where(x => x.BranchId == branch)
                .OrderByDescending(x => x.MeasuredAt).Take(100).ToListAsync(ct);
            var exceptions = await db.FuelExceptions.AsNoTracking().Where(x => x.BranchId == branch && x.Status == FuelExceptionStatus.Open)
                .OrderBy(x => x.CreatedAt).Take(200).ToListAsync(ct);
            var prices = await db.FuelPriceHistories.AsNoTracking().Where(x => x.BranchId == branch)
                .OrderByDescending(x => x.EffectiveAt).Take(100).ToListAsync(ct);
            var movements = await db.FuelMovements.AsNoTracking().Where(x => x.BranchId == branch)
                .OrderByDescending(x => x.OccurredAt).Take(200).Select(x => new { x.Id, x.TankId,
                    Tank = db.FuelTanks.Where(t => t.Id == x.TankId).Select(t => t.Name).FirstOrDefault() ?? "Unknown tank",
                    x.StationShiftId, x.PositionId, x.FuelDeliveryId, x.RelatedMovementId, x.Kind, x.QuantityLiters,
                    x.Reason, x.SourceRef, x.OccurredAt, x.ApprovedById }).ToListAsync(ct);
            return Results.Ok(new { tanks, suppliers, receipts, measurements, exceptions, prices, movements });
        });

        group.MapPut("/tanks", async (TankInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.FuelInventoryManage) is { } denied) return denied;
            var branch = FuelEndpoints.Branch(user);
            var code = req.Code?.Trim().ToUpperInvariant() ?? "";
            var name = req.Name?.Trim() ?? "";
            if (branch == 0 || !FuelEndpoints.IsValidCode(code, 24) || name.Length is < 1 or > 80
                || req.CapacityLiters is <= 0 or > 10_000_000 || decimal.Round(req.CapacityLiters, 3) != req.CapacityLiters
                || req.VarianceToleranceLiters is < 0 or > 1000 || decimal.Round(req.VarianceToleranceLiters, 3) != req.VarianceToleranceLiters)
                return Bad("Enter a tank code, name, capacity, and a non-negative three-decimal tolerance.");
            if (!await db.FuelGrades.AnyAsync(x => x.Id == req.GradeId && x.BranchId == branch, ct)) return Bad("Choose a fuel grade at this station.");
            if (await db.StationShifts.AnyAsync(x => x.BranchId == branch && x.Status == ShiftStatus.Open, ct))
                return Conflict("Close the station fuel shift before changing tank setup.");
            if (await db.FuelTanks.AnyAsync(x => x.BranchId == branch && x.Code == code && x.Id != req.Id, ct))
                return Conflict("That tank code is already in use at this station.");
            var tank = req.Id is { } id
                ? await db.FuelTanks.SingleOrDefaultAsync(x => x.Id == id && x.BranchId == branch, ct)
                : new FuelTank { BranchId = branch };
            if (tank is null) return Results.NotFound();
            var activeNozzles = await db.FuelPositions.AsNoTracking().Where(x => x.BranchId == branch && x.Active && x.TankId == tank.Id)
                .Select(x => new { x.Id, x.GradeId }).ToListAsync(ct);
            if (activeNozzles.Count > 0 && !req.Active)
                return Conflict("Move the active nozzles to another tank before deactivating this tank.");
            if (activeNozzles.Any(x => x.GradeId != req.GradeId))
                return Conflict("This tank's fuel grade cannot change while active nozzles are assigned to it.");
            (tank.Code, tank.Name, tank.GradeId, tank.CapacityLiters, tank.VarianceToleranceLiters, tank.Active)
                = (code, name, req.GradeId, req.CapacityLiters, req.VarianceToleranceLiters, req.Active);
            if (tank.Id == 0) db.FuelTanks.Add(tank);
            AuditLog.Add(db, user, "FuelTankSaved", "FuelTank", code, null,
                new { code, name, req.GradeId, req.CapacityLiters, req.VarianceToleranceLiters, req.Active });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { tank.Id });
        });

        group.MapPut("/suppliers", async (SupplierInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.FuelInventoryManage) is { } denied) return denied;
            var branch = FuelEndpoints.Branch(user);
            var name = req.Name?.Trim() ?? "";
            var tin = string.IsNullOrWhiteSpace(req.Tin) ? null : req.Tin.Trim();
            if (name.Length is < 1 or > 160 || (tin?.Length ?? 0) > 32) return Bad("Enter a supplier name and a TIN up to 32 characters.");
            if (await db.FuelSuppliers.AnyAsync(x => x.BranchId == branch && x.Name == name && x.Id != req.Id, ct))
                return Conflict("That supplier is already listed.");
            var supplier = req.Id is { } id
                ? await db.FuelSuppliers.SingleOrDefaultAsync(x => x.Id == id && x.BranchId == branch, ct)
                : new FuelSupplier { BranchId = branch };
            if (supplier is null) return Results.NotFound();
            (supplier.Name, supplier.Tin, supplier.Active) = (name, tin, req.Active);
            if (supplier.Id == 0) db.FuelSuppliers.Add(supplier);
            AuditLog.Add(db, user, "FuelSupplierSaved", "FuelSupplier", name, null, new { name, tin, req.Active });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { supplier.Id });
        });

        group.MapPost("/tanks/{tankId:int}/opening-balance", async (
            int tankId, OpeningBalanceInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelInventoryManage, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var branch = me!.BranchId;
            if (req.ClientRef == Guid.Empty || req.MeasuredLiters < 0 || decimal.Round(req.MeasuredLiters, 3) != req.MeasuredLiters
                || req.ResolutionLiters <= 0 || decimal.Round(req.ResolutionLiters, 3) != req.ResolutionLiters
                || string.IsNullOrWhiteSpace(req.Reason)) return Bad("Enter the measured opening liters, measurement resolution, and approval reason.");
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var tank = await db.FuelTanks.FromSqlInterpolated($"""
                    SELECT * FROM dbo.FuelTanks WITH (UPDLOCK, HOLDLOCK) WHERE Id = {tankId} AND BranchId = {branch}
                    """).SingleOrDefaultAsync(ct);
                if (tank is null) return Results.NotFound();
                if (req.MeasuredLiters > tank.CapacityLiters) return Bad("Measured liters cannot exceed the tank capacity.");
                var existing = await db.FuelMovements.SingleOrDefaultAsync(x => x.BranchId == branch && x.ClientRef == req.ClientRef, ct);
                if (existing is not null) return existing.TankId == tankId && existing.Kind == FuelMovementKind.OpeningBalance
                    ? Results.Ok(new { movementId = existing.Id, duplicate = true }) : Conflict("This reference is already in use.");
                if (await db.FuelMovements.AnyAsync(x => x.TankId == tankId, ct)) return Conflict("This tank already has a posted stock movement.");
                var now = DateTime.UtcNow;
                var measuredAt = req.MeasuredAt ?? now;
                var measurement = new FuelTankMeasurement
                {
                    ClientRef = req.ClientRef, BranchId = branch, TankId = tankId,
                    StationShiftId = await OpenStationShiftId(db, branch, ct), Source = FuelMeasurementSource.ManualDip,
                    ObservedLiters = req.MeasuredLiters, RawLevel = req.RawLevel, RawUnit = Clean(req.RawUnit, 24),
                    ResolutionLiters = req.ResolutionLiters, MeasuredAt = measuredAt, ReceivedAt = now,
                    RecordedById = me.Id, Notes = req.Reason.Trim(),
                };
                var movement = new FuelMovement
                {
                    ClientRef = req.ClientRef, BranchId = branch, TankId = tankId, StationShiftId = measurement.StationShiftId,
                    Kind = FuelMovementKind.OpeningBalance, QuantityLiters = req.MeasuredLiters, Reason = req.Reason.Trim(),
                    SourceRef = $"Opening:{req.ClientRef:N}", OccurredAt = measuredAt, CreatedAt = now, CreatedById = me.Id, ApprovedById = me.Id,
                };
                db.FuelTankMeasurements.Add(measurement);
                db.FuelMovements.Add(movement);
                AuditLog.Add(db, user, "FuelOpeningBalancePosted", "FuelTank", tank.Code, null,
                    new { tankId, req.MeasuredLiters, req.RawLevel, req.RawUnit, req.ResolutionLiters }, req.Reason);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Created($"/api/fuel/tanks/{tankId}/movements/{movement.Id}", new { movementId = movement.Id, measurementId = measurement.Id });
            });
        });

        group.MapPost("/tanks/{tankId:int}/measurements", async (
            int tankId, MeasurementInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelInventoryManage);
            if (error is not null) return error;
            var branch = me!.BranchId;
            if (req.ClientRef == Guid.Empty || req.ObservedLiters < 0 || decimal.Round(req.ObservedLiters, 3) != req.ObservedLiters
                || req.ResolutionLiters <= 0 || decimal.Round(req.ResolutionLiters, 3) != req.ResolutionLiters)
                return Bad("Enter the measured volume and its three-decimal resolution.");
            var tank = await db.FuelTanks.SingleOrDefaultAsync(x => x.Id == tankId && x.BranchId == branch && x.Active, ct);
            if (tank is null) return Results.NotFound();
            if (req.ObservedLiters > tank.CapacityLiters) return Bad("Measured liters cannot exceed the tank capacity.");
            var prior = await db.FuelTankMeasurements.SingleOrDefaultAsync(x => x.BranchId == branch && x.ClientRef == req.ClientRef, ct);
            if (prior is not null) return prior.TankId == tankId && prior.ObservedLiters == req.ObservedLiters
                ? Results.Ok(new { prior.Id, duplicate = true }) : Conflict("This measurement reference belongs to another reading.");
            var now = DateTime.UtcNow;
            var row = new FuelTankMeasurement
            {
                ClientRef = req.ClientRef, BranchId = branch, TankId = tankId,
                StationShiftId = await OpenStationShiftId(db, branch, ct), Source = FuelMeasurementSource.ManualDip,
                ObservedLiters = req.ObservedLiters, RawLevel = req.RawLevel, RawUnit = Clean(req.RawUnit, 24),
                ResolutionLiters = req.ResolutionLiters, MeasuredAt = req.MeasuredAt ?? now, ReceivedAt = now,
                RecordedById = me.Id, Notes = Clean(req.Notes, 500),
            };
            db.FuelTankMeasurements.Add(row);
            AuditLog.Add(db, user, "FuelTankMeasured", "FuelTank", tank.Code, null,
                new { tankId, req.ObservedLiters, req.RawLevel, req.RawUnit, req.ResolutionLiters, row.StationShiftId });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/fuel/tanks/{tankId}/measurements/{row.Id}", new { row.Id });
        });

        group.MapPost("/receipts", async (ReceiptInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelInventoryManage);
            if (error is not null) return error;
            var branch = me!.BranchId;
            var reference = req.Reference?.Trim() ?? "";
            if (req.ClientRef == Guid.Empty || reference.Length is < 1 or > 80 || req.InvoicedLiters <= 0 || req.VerifiedLiters <= 0
                || decimal.Round(req.InvoicedLiters, 3) != req.InvoicedLiters || decimal.Round(req.VerifiedLiters, 3) != req.VerifiedLiters)
                return Bad("Enter a unique delivery reference, invoiced liters, and verified received liters.");
            var replay = await db.FuelReceipts.SingleOrDefaultAsync(x => x.BranchId == branch && x.ClientRef == req.ClientRef, ct);
            if (replay is not null) return Results.Ok(new { replay.Id, duplicate = true });
            if (await db.FuelReceipts.AnyAsync(x => x.BranchId == branch && x.SupplierId == req.SupplierId && x.Reference == reference, ct))
                return Conflict("This supplier delivery reference has already been recorded.");
            var supplier = await db.FuelSuppliers.SingleOrDefaultAsync(x => x.Id == req.SupplierId && x.BranchId == branch && x.Active, ct);
            var tank = await db.FuelTanks.SingleOrDefaultAsync(x => x.Id == req.TankId && x.BranchId == branch && x.Active, ct);
            if (supplier is null || tank is null) return Bad("Choose an active supplier and tank at this station.");
            var now = DateTime.UtcNow;
            var receipt = new FuelReceipt
            {
                ClientRef = req.ClientRef, BranchId = branch, SupplierId = supplier.Id, TankId = tank.Id,
                StationShiftId = await OpenStationShiftId(db, branch, ct),
                Reference = reference, InvoicedLiters = req.InvoicedLiters, VerifiedLiters = req.VerifiedLiters,
                DifferenceLiters = decimal.Round(req.VerifiedLiters - req.InvoicedLiters, 3), Status = FuelReceiptStatus.Draft,
                CreatedById = me.Id, ReceivedAt = req.ReceivedAt ?? now, CreatedAt = now, Notes = Clean(req.Notes, 500),
            };
            db.FuelReceipts.Add(receipt);
            AuditLog.Add(db, user, "FuelReceiptDrafted", "FuelReceipt", reference, null,
                new { receipt.SupplierId, receipt.TankId, receipt.InvoicedLiters, receipt.VerifiedLiters, receipt.DifferenceLiters });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/fuel/receipts/{receipt.Id}", new { receipt.Id, receipt.Status, receipt.DifferenceLiters });
        });

        group.MapPost("/receipts/{id:int}/approve", async (int id, ReceiptApproval req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var branch = me!.BranchId;
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var receipt = await db.FuelReceipts.FromSqlInterpolated($"""
                    SELECT * FROM dbo.FuelReceipts WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id} AND BranchId = {branch}
                    """).SingleOrDefaultAsync(ct);
                if (receipt is null) return Results.NotFound();
                if (receipt.Status != FuelReceiptStatus.Draft) return Conflict("Only a draft receipt can be approved.");
                if (receipt.DifferenceLiters != 0 && string.IsNullOrWhiteSpace(req.Reason))
                    return Bad("A reason is required to approve an invoiced-versus-received difference.");
                var now = DateTime.UtcNow;
                var movement = new FuelMovement
                {
                    ClientRef = receipt.ClientRef, BranchId = branch, TankId = receipt.TankId, StationShiftId = receipt.StationShiftId,
                    Kind = FuelMovementKind.SupplierReceipt, QuantityLiters = receipt.VerifiedLiters,
                    SourceRef = $"FuelReceipt:{receipt.Id}:{receipt.Reference}",
                    Reason = string.IsNullOrWhiteSpace(req.Reason) ? "Supervisor approved verified supplier liters." : req.Reason.Trim(),
                    OccurredAt = receipt.ReceivedAt, CreatedAt = now, CreatedById = receipt.CreatedById, ApprovedById = me.Id,
                };
                db.FuelMovements.Add(movement);
                receipt.Status = FuelReceiptStatus.Approved;
                receipt.ApprovedById = me.Id;
                receipt.ApprovedAt = now;
                receipt.MovementId = movement.Id;
                AuditLog.Add(db, user, "FuelReceiptApproved", "FuelReceipt", receipt.Reference, null,
                    new { receipt.TankId, receipt.InvoicedLiters, receipt.VerifiedLiters, receipt.DifferenceLiters, req.Reason }, req.Reason);
                await db.SaveChangesAsync(ct);
                receipt.MovementId = movement.Id;
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(new { receipt.Id, receipt.Status, movementId = movement.Id });
            });
        });

        group.MapPost("/tanks/{tankId:int}/movements", async (
            int tankId, MovementInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var branch = me!.BranchId;
            if (req.ClientRef == Guid.Empty || string.IsNullOrWhiteSpace(req.Reason) || req.Liters == 0
                || decimal.Round(req.Liters, 3) != req.Liters)
                return Bad("Enter a movement reference, three-decimal liters, and a reason.");
            if (req.Kind is not (FuelMovementKind.TestDraw or FuelMovementKind.ReturnToTank or FuelMovementKind.Adjustment or FuelMovementKind.Reversal))
                return Bad("Choose TestDraw, ReturnToTank, Adjustment, or Reversal.");
            var tank = await db.FuelTanks.SingleOrDefaultAsync(x => x.Id == tankId && x.BranchId == branch && x.Active, ct);
            if (tank is null) return Results.NotFound();
            var duplicate = await db.FuelMovements.SingleOrDefaultAsync(x => x.BranchId == branch && x.ClientRef == req.ClientRef, ct);
            if (duplicate is not null) return duplicate.TankId == tankId ? Results.Ok(new { duplicate.Id, duplicate.QuantityLiters, duplicate = true }) : Conflict("This movement reference is already in use.");
            var quantity = req.Kind switch
            {
                FuelMovementKind.TestDraw => -Math.Abs(req.Liters),
                FuelMovementKind.ReturnToTank => Math.Abs(req.Liters),
                FuelMovementKind.Adjustment => req.Liters,
                FuelMovementKind.Reversal => await ReversalQuantityAsync(db, branch, tankId, req.RelatedMovementId, ct),
                _ => 0m,
            };
            if (req.Kind == FuelMovementKind.Reversal && (req.RelatedMovementId is null || quantity == 0
                || await db.FuelMovements.AnyAsync(x => x.RelatedMovementId == req.RelatedMovementId, ct)))
                return Conflict("The selected movement cannot be reversed again.");
            if (req.Kind == FuelMovementKind.TestDraw && (req.PositionId is null
                || !await db.FuelPositions.AnyAsync(x => x.Id == req.PositionId && x.BranchId == branch && x.TankId == tankId && x.Active, ct)))
                return Bad("Select an active nozzle connected to this tank for a test draw.");
            var now = DateTime.UtcNow;
            var row = new FuelMovement
            {
                ClientRef = req.ClientRef, BranchId = branch, TankId = tankId, StationShiftId = await OpenStationShiftId(db, branch, ct),
                PositionId = req.PositionId, RelatedMovementId = req.RelatedMovementId, CreatedById = me.Id, ApprovedById = me.Id,
                Kind = req.Kind, QuantityLiters = quantity, Reason = req.Reason.Trim(), SourceRef = req.RelatedMovementId is { } rel ? $"Movement:{rel}" : "SupervisorEntry",
                OccurredAt = now, CreatedAt = now,
            };
            db.FuelMovements.Add(row);
            AuditLog.Add(db, user, "FuelMovementPosted", "FuelTank", tank.Code, null,
                new { row.Kind, row.QuantityLiters, row.PositionId, row.RelatedMovementId }, row.Reason);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/fuel/tanks/{tankId}/movements/{row.Id}", new { row.Id, row.QuantityLiters });
        });

        group.MapPost("/exceptions", async (ExceptionInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var kind = req.Kind?.Trim();
            var allowedKinds = new[] { "MistakenEntry", "DriveOff", "Spill", "NozzleDiscrepancy", "FinancialReversal", "Other" };
            if (req.ClientRef == Guid.Empty || kind is null || !allowedKinds.Contains(kind, StringComparer.Ordinal)
                || string.IsNullOrWhiteSpace(req.Description) || string.IsNullOrWhiteSpace(req.Reason))
                return Bad("Choose an incident type and enter its description and reason.");
            var branch = me!.BranchId;
            var description = Clean(req.Description, 500)!;
            var reason = Clean(req.Reason, 500)!;
            var replay = await db.FuelExceptions.SingleOrDefaultAsync(x => x.BranchId == branch && x.ClientRef == req.ClientRef, ct);
            if (replay is not null)
                return replay.Kind == kind && replay.Description == description
                    ? Results.Ok(new { replay.Id, replay.Status, duplicate = true }) : Conflict("This exception reference already belongs to another report.");
            if (req.StationShiftId is { } shiftId && !await db.StationShifts.AnyAsync(x => x.Id == shiftId && x.BranchId == branch, ct))
                return Bad("Choose a station shift belonging to this station.");
            var position = req.PositionId is { } positionId
                ? await db.FuelPositions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == positionId && x.BranchId == branch, ct) : null;
            if (req.PositionId is not null && position is null) return Bad("Choose a nozzle belonging to this station.");
            if (req.TankId is { } tankId && !await db.FuelTanks.AnyAsync(x => x.Id == tankId && x.BranchId == branch, ct))
                return Bad("Choose a tank belonging to this station.");
            var delivery = req.FuelDeliveryId is { } deliveryId
                ? await db.FuelDeliveries.SingleOrDefaultAsync(x => x.Id == deliveryId && x.BranchId == branch, ct) : null;
            if (req.FuelDeliveryId is not null && delivery is null) return Bad("Choose a fueling record belonging to this station.");
            if (delivery is not null && (req.PositionId is not null && req.PositionId != delivery.PositionId
                || req.StationShiftId is not null && req.StationShiftId != delivery.StationShiftId))
                return Bad("The linked fueling record does not match the selected nozzle and station shift.");
            var linkedPositionId = req.PositionId ?? delivery?.PositionId;
            var linkedPosition = position ?? (linkedPositionId is { } linkedId
                ? await db.FuelPositions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == linkedId && x.BranchId == branch, ct) : null);
            var now = DateTime.UtcNow;
            var row = new FuelException
            {
                ClientRef = req.ClientRef, BranchId = branch, StationShiftId = req.StationShiftId ?? delivery?.StationShiftId
                    ?? await OpenStationShiftId(db, branch, ct),
                PositionId = linkedPositionId, TankId = req.TankId ?? linkedPosition?.TankId, FuelDeliveryId = delivery?.Id,
                Kind = kind, Description = description, Reason = reason,
                Status = FuelExceptionStatus.Open, ReportedById = me.Id, CreatedAt = now,
            };
            if (delivery is not null && kind is ("DriveOff" or "MistakenEntry")) delivery.RequiresReview = true;
            db.FuelExceptions.Add(row);
            AuditLog.Add(db, user, "FuelExceptionReported", "FuelException", req.ClientRef.ToString(), null, new { row.Kind, row.Description }, row.Reason);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/fuel/exceptions/{row.Id}", new { row.Id, row.Status });
        });

        group.MapPost("/exceptions/{id:long}/review", async (long id, ExceptionReview req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            if (string.IsNullOrWhiteSpace(req.Reason)) return Bad("A supervisor reason is required.");
            var row = await db.FuelExceptions.SingleOrDefaultAsync(x => x.Id == id && x.BranchId == me!.BranchId, ct);
            if (row is null) return Results.NotFound();
            if (row.Status != FuelExceptionStatus.Open) return Conflict("This exception has already been reviewed.");
            row.Status = req.Approve ? FuelExceptionStatus.Approved : FuelExceptionStatus.Rejected;
            row.ReviewedById = me.Id;
            row.ReviewedAt = DateTime.UtcNow;
            row.Reason = $"{row.Reason} | Review: {req.Reason.Trim()}";
            if (row.FuelDeliveryId is { } deliveryId)
            {
                var delivery = await db.FuelDeliveries.SingleOrDefaultAsync(x => x.Id == deliveryId && x.BranchId == me!.BranchId, ct);
                if (delivery is not null && req.Approve && row.Kind == "ManualAmountMismatch")
                {
                    var anotherOpen = await db.FuelExceptions.AnyAsync(x => x.Id != row.Id && x.BranchId == me.BranchId
                        && x.FuelDeliveryId == deliveryId && x.Status == FuelExceptionStatus.Open, ct);
                    if (!anotherOpen) delivery.RequiresReview = false;
                }
                var controllerEvent = await db.FuelControllerEvents.SingleOrDefaultAsync(x => x.BranchId == me.BranchId && x.FuelDeliveryId == deliveryId, ct);
                if (controllerEvent is not null) controllerEvent.ProcessingStatus = req.Approve ? "SupervisorApproved" : "SupervisorRejected";
            }
            if (row.ControllerEventId is { } eventId && req.Approve)
            {
                var controllerEvent = await db.FuelControllerEvents.SingleOrDefaultAsync(x => x.Id == eventId && x.BranchId == me!.BranchId, ct);
                if (controllerEvent is not null && controllerEvent.FuelDeliveryId is null)
                    controllerEvent.ProcessingStatus = "SupervisorAcknowledged";
            }
            AuditLog.Add(db, user, req.Approve ? "FuelExceptionApproved" : "FuelExceptionRejected", "FuelException", id.ToString(), null,
                new { row.Status, row.ReviewedById }, req.Reason);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { row.Id, row.Status, row.ReviewedAt });
        });

        MapFallback(group);
        MapControllerManagement(group);
        MapControllerIngestion(app);
    }

    static async Task<int?> OpenStationShiftId(AppDb db, int branch, CancellationToken ct) =>
        await db.StationShifts.Where(x => x.BranchId == branch && x.Status == ShiftStatus.Open)
            .OrderByDescending(x => x.OpenedAt).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);

    static async Task<decimal> ReversalQuantityAsync(AppDb db, int branch, int tankId, long? relatedId, CancellationToken ct)
    {
        if (relatedId is null) return 0m;
        var original = await db.FuelMovements.AsNoTracking().SingleOrDefaultAsync(x => x.Id == relatedId && x.BranchId == branch && x.TankId == tankId, ct);
        return original is null ? 0m : -original.QuantityLiters;
    }

    static void MapFallback(RouteGroupBuilder group)
    {
        group.MapGet("/manual-fallbacks", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var branch = me!.BranchId;
            var shiftId = await OpenStationShiftId(db, branch, ct);
            var mappings = await db.FuelControllerMappings.AsNoTracking().Where(x => x.BranchId == branch && x.Active && x.PositionId != null)
                .Select(x => x.PositionId!.Value).Distinct().ToListAsync(ct);
            var positions = await db.FuelPositions.AsNoTracking().Where(x => x.BranchId == branch && mappings.Contains(x.Id))
                .OrderBy(x => x.Label).Select(x => new
                {
                    PositionId = x.Id, x.Label, GradeName = x.Grade.Name,
                    Enabled = shiftId != null && db.FuelManualFallbacks.Any(f => f.BranchId == branch && f.StationShiftId == shiftId
                        && f.PositionId == x.Id && f.DisabledAt == null),
                    Reason = shiftId == null ? null : db.FuelManualFallbacks.Where(f => f.BranchId == branch && f.StationShiftId == shiftId
                        && f.PositionId == x.Id && f.DisabledAt == null).Select(f => f.Reason).FirstOrDefault(),
                }).ToListAsync(ct);
            return Results.Ok(new { stationShiftId = shiftId, positions });
        });

        group.MapPost("/positions/{positionId:int}/manual-fallback", async (
            int positionId, FallbackInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            if (string.IsNullOrWhiteSpace(req.Reason)) return Bad("A reason is required to enable manual entry for a monitored nozzle.");
            var branch = me!.BranchId;
            var shiftId = await OpenStationShiftId(db, branch, ct);
            if (shiftId is null) return Conflict("Open a station fuel shift before enabling manual fallback.");
            if (!await db.FuelControllerMappings.AnyAsync(x => x.BranchId == branch && x.PositionId == positionId && x.Active, ct))
                return Bad("Manual fallback is only used for a nozzle assigned to a controller.");
            var existing = await db.FuelManualFallbacks.SingleOrDefaultAsync(x => x.BranchId == branch && x.StationShiftId == shiftId
                && x.PositionId == positionId && x.DisabledAt == null, ct);
            if (existing is not null) return Results.Ok(new { existing.Id, duplicate = true });
            var row = new FuelManualFallback
            {
                BranchId = branch, StationShiftId = shiftId.Value, PositionId = positionId, Reason = req.Reason.Trim(),
                EnabledById = me.Id, EnabledAt = DateTime.UtcNow,
            };
            db.FuelManualFallbacks.Add(row);
            AuditLog.Add(db, user, "FuelManualFallbackEnabled", "FuelPosition", positionId.ToString(), null, new { row.StationShiftId }, row.Reason);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/fuel/positions/{positionId}/manual-fallback", new { row.Id, row.EnabledAt });
        });

        group.MapPost("/positions/{positionId:int}/manual-fallback/disable", async (
            int positionId, FallbackInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            if (string.IsNullOrWhiteSpace(req.Reason)) return Bad("A supervisor reason is required to disable manual fallback.");
            var row = await db.FuelManualFallbacks.SingleOrDefaultAsync(x => x.BranchId == me!.BranchId
                && x.PositionId == positionId && x.DisabledAt == null, ct);
            if (row is null) return Results.NotFound();
            row.DisabledAt = DateTime.UtcNow;
            row.DisabledById = me.Id;
            AuditLog.Add(db, user, "FuelManualFallbackDisabled", "FuelPosition", positionId.ToString(), null,
                new { row.StationShiftId, row.DisabledAt }, req.Reason);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { row.Id, row.DisabledAt });
        });
    }

    static void MapControllerManagement(RouteGroupBuilder group)
    {
        group.MapGet("/controllers", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelControllerManage, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var controllers = await db.FuelControllers.AsNoTracking().Where(x => x.BranchId == me!.BranchId)
                .OrderBy(x => x.ControllerCode).Select(x => new
                {
                    x.Id, x.ControllerCode, x.AdapterVersion, x.Active, x.LastSeenAt,
                    Mappings = db.FuelControllerMappings.Where(m => m.ControllerId == x.Id).OrderBy(m => m.EquipmentKey)
                        .Select(m => new { m.Id, m.EquipmentKey, m.EquipmentType, m.PositionId, m.TankId, m.Active }).ToList(),
                }).ToListAsync(ct);
            var events = await db.FuelControllerEvents.AsNoTracking().Where(x => x.BranchId == me.BranchId)
                .OrderByDescending(x => x.ReceivedAt).Take(100)
                .Select(x => new { x.Id, x.ControllerId, x.EventKey, x.EventType, x.EquipmentKey, x.DeviceAt, x.ReceivedAt,
                    x.Liters, x.PricePerLiter, x.Amount, x.CumulativeLiters, x.EquipmentStatus, x.PositionId, x.TankId,
                    x.ProcessingStatus, x.FuelDeliveryId, x.MatchedReceiptId })
                .ToListAsync(ct);
            return Results.Ok(new { controllers, events });
        });

        group.MapPost("/controllers", async (ControllerInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelControllerManage);
            if (error is not null) return error;
            var code = req.ControllerCode?.Trim().ToUpperInvariant() ?? "";
            if (!FuelEndpoints.IsValidCode(code, 64)) return Bad("Enter a controller code using letters, numbers, dash, or underscore.");
            if (await db.FuelControllers.AnyAsync(x => x.BranchId == me!.BranchId && x.ControllerCode == code, ct))
                return Conflict("That controller code already exists at this station.");
            var tokenBytes = RandomNumberGenerator.GetBytes(32);
            var token = Base64Url(tokenBytes);
            var row = new FuelController
            {
                BranchId = me!.BranchId, ControllerCode = code, CredentialHash = SHA256.HashData(Encoding.UTF8.GetBytes(token)),
                AdapterVersion = "pts2.normalized.v1", Active = true,
            };
            db.FuelControllers.Add(row);
            AuditLog.Add(db, user, "FuelControllerCreated", "FuelController", code, null, new { row.AdapterVersion, row.Active });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/fuel/controllers/{row.Id}", new { row.Id, row.ControllerCode, row.AdapterVersion, Secret = token });
        });

        group.MapPost("/controllers/{controllerId:int}/mappings", async (
            int controllerId, ControllerMappingInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelControllerManage);
            if (error is not null) return error;
            var branch = me!.BranchId;
            var key = req.EquipmentKey?.Trim() ?? "";
            var kind = req.EquipmentType?.Trim() ?? "";
            if (key.Length is < 1 or > 80 || kind is not ("Nozzle" or "Tank" or "Pump" or "Equipment"))
                return Bad("Enter the controller's equipment key and choose its equipment type.");
            var controller = await db.FuelControllers.SingleOrDefaultAsync(x => x.Id == controllerId && x.BranchId == branch && x.Active, ct);
            if (controller is null) return Results.NotFound();
            if (await db.StationShifts.AnyAsync(x => x.BranchId == branch && x.Status == ShiftStatus.Open, ct))
                return Conflict("Close the station fuel shift before changing controller mappings.");
            if (kind == "Nozzle" && (req.PositionId is null || !await db.FuelPositions.AnyAsync(x => x.Id == req.PositionId && x.BranchId == branch, ct)))
                return Bad("Select a nozzle at this station.");
            if (kind == "Tank" && (req.TankId is null || !await db.FuelTanks.AnyAsync(x => x.Id == req.TankId && x.BranchId == branch, ct)))
                return Bad("Select a tank at this station.");
            var row = req.Id is { } id
                ? await db.FuelControllerMappings.SingleOrDefaultAsync(x => x.Id == id && x.ControllerId == controllerId && x.BranchId == branch, ct)
                : new FuelControllerMapping { BranchId = branch, ControllerId = controllerId };
            if (row is null) return Results.NotFound();
            if (await db.FuelControllerMappings.AnyAsync(x => x.ControllerId == controllerId && x.EquipmentKey == key && x.Id != req.Id, ct))
                return Conflict("That equipment key is already mapped for this controller.");
            (row.EquipmentKey, row.EquipmentType, row.PositionId, row.TankId, row.Active)
                = (key, kind, kind == "Nozzle" ? req.PositionId : null, kind == "Tank" ? req.TankId : null, req.Active);
            if (row.Id == 0) db.FuelControllerMappings.Add(row);
            AuditLog.Add(db, user, "FuelControllerMappingSaved", "FuelController", controller.ControllerCode, null,
                new { key, kind, row.PositionId, row.TankId, req.Active });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { row.Id });
        });

        group.MapPost("/controller-events/{id:long}/review", async (
            long id, ControllerEventReview req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            if (string.IsNullOrWhiteSpace(req.Decision) || string.IsNullOrWhiteSpace(req.Reason))
                return Bad("Choose a review action and record the supervisor's reason.");
            var branch = me!.BranchId;
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var row = await db.FuelControllerEvents.FromSqlInterpolated($"""
                    SELECT * FROM dbo.FuelControllerEvents WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id} AND BranchId = {branch}
                    """).SingleOrDefaultAsync(ct);
                if (row is null) return Results.NotFound();
                if (row.ProcessingStatus is "SupervisorApproved" or "SupervisorRejected" or "ManualMatchConfirmed" or "ReceiptMatched")
                    return Conflict("This controller event has already been resolved.");
                var action = req.Decision.Trim();
                var now = DateTime.UtcNow;
                if (action == "Approve")
                {
                    if (row.EventType == "fuel.completed" && row.FuelDeliveryId is null)
                        return Conflict("This fueling has no recorded delivery to approve. Match a manual entry or reprocess the event first.");
                    if (row.FuelDeliveryId is { } deliveryId)
                    {
                        var delivery = await db.FuelDeliveries.SingleOrDefaultAsync(x => x.Id == deliveryId && x.BranchId == branch, ct);
                        if (delivery is null) return Conflict("The linked fueling record no longer exists.");
                        delivery.RequiresReview = false;
                    }
                    row.ProcessingStatus = "SupervisorApproved";
                    ResolveControllerExceptions(db, row.Id, me.Id, now, req.Reason, FuelExceptionStatus.Approved);
                }
                else if (action == "Reject")
                {
                    row.ProcessingStatus = "SupervisorRejected";
                    ResolveControllerExceptions(db, row.Id, me.Id, now, req.Reason, FuelExceptionStatus.Rejected);
                }
                else if (action == "MatchManual")
                {
                    if (row.EventType != "fuel.completed" || req.FuelDeliveryId is not { } manualId)
                        return Bad("Select the manual fueling entry to match.");
                    var manual = await db.FuelDeliveries.SingleOrDefaultAsync(x => x.Id == manualId && x.BranchId == branch
                        && x.Source == FuelEntrySource.Manual && !x.RequiresReview, ct);
                    if (manual is null || manual.PositionId != row.PositionId || manual.StationShiftId != row.StationShiftId
                        || Math.Abs(manual.Liters - (row.Liters ?? 0m)) > .001m
                        || Math.Abs((manual.DispensedAt - row.DeviceAt).TotalMinutes) > 2)
                        return Conflict("That manual entry does not match this controller event's station shift, nozzle, liters, and time.");
                    row.FuelDeliveryId = manual.Id;
                    row.ProcessingStatus = "ManualMatchConfirmed";
                    ResolveControllerExceptions(db, row.Id, me.Id, now, req.Reason, FuelExceptionStatus.Resolved);
                }
                else if (action == "MatchReceipt")
                {
                    if (row.EventType != "tank.delivery.observation" || req.ReceiptId is not { } receiptId)
                        return Bad("Select the supplier receipt to match to this tank-delivery observation.");
                    var receipt = await db.FuelReceipts.SingleOrDefaultAsync(x => x.Id == receiptId && x.BranchId == branch, ct);
                    if (receipt is null || receipt.TankId != row.TankId || receipt.Status == FuelReceiptStatus.Cancelled
                        || await db.FuelControllerEvents.AnyAsync(x => x.Id != row.Id && x.MatchedReceiptId == receiptId, ct))
                        return Conflict("Choose an unmatched receipt for the same tank.");
                    row.MatchedReceiptId = receipt.Id;
                    row.ProcessingStatus = "ReceiptMatched";
                    ResolveControllerExceptions(db, row.Id, me.Id, now, req.Reason, FuelExceptionStatus.Resolved);
                }
                else if (action == "Reprocess")
                {
                    if (row.FuelDeliveryId is not null || row.MovementId is not null || row.EventType == "fuel.completed" && row.FuelDeliveryId is not null)
                        return Conflict("This event already has a physical fueling record and cannot be reprocessed.");
                    var mapping = await db.FuelControllerMappings.SingleOrDefaultAsync(x => x.ControllerId == row.ControllerId
                        && x.BranchId == branch && x.EquipmentKey == row.EquipmentKey && x.Active, ct);
                    if (mapping is null) return Conflict("Map this controller equipment before reprocessing the event.");
                    if (req.StationShiftId is { } chosenShift)
                    {
                        if (!await db.StationShifts.AnyAsync(x => x.Id == chosenShift && x.BranchId == branch, ct))
                            return Bad("Choose a station shift belonging to this station.");
                        row.StationShiftId = chosenShift;
                    }
                    if ((row.EventType is "fuel.completed" or "tank.measurement") && row.StationShiftId is null)
                        return Conflict("Choose the station shift that owns this controller event.");
                    var input = JsonSerializer.Deserialize<Pts2NormalizedEvent>(row.PayloadJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                    if (input is null) return Conflict("The original controller payload could not be read.");
                    ResolveControllerExceptions(db, row.Id, me.Id, now, req.Reason, FuelExceptionStatus.Resolved);
                    row.ProcessingStatus = "Received";
                    row.PositionId = mapping.PositionId;
                    row.TankId = mapping.TankId;
                    await ProcessControllerEventAsync(db, await db.FuelControllers.SingleAsync(x => x.Id == row.ControllerId && x.BranchId == branch, ct),
                        row, mapping, input, me.Id, ct);
                }
                else return Bad("Review action must be Approve, Reject, MatchManual, MatchReceipt, or Reprocess.");

                AuditLog.Add(db, user, "FuelControllerEventReviewed", "FuelControllerEvent", id.ToString(), null,
                    new { row.ProcessingStatus, row.FuelDeliveryId, row.MatchedReceiptId, row.StationShiftId }, req.Reason);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(new { row.Id, row.ProcessingStatus, row.FuelDeliveryId, row.MatchedReceiptId, row.MovementId });
            });
        });
    }

    static void MapControllerIngestion(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/fuel/connector/v1/events", async (HttpRequest request, AppDb db, CancellationToken ct) =>
        {
            var bytes = await ReadBodyLimitedAsync(request.Body, 64 * 1024, ct);
            if (bytes is null) return Results.Problem("Controller payload exceeds the 64 KB event limit.", statusCode: 413);
            Pts2NormalizedEvent? input;
            try { input = JsonSerializer.Deserialize<Pts2NormalizedEvent>(bytes, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
            catch (JsonException) { return Bad("Controller payload is not valid normalized PTS-2 JSON."); }
            if (input is null || string.IsNullOrWhiteSpace(input.EventKey) || input.EventKey.Length > 120
                || string.IsNullOrWhiteSpace(input.EventType) || input.EventType.Length > 40
                || string.IsNullOrWhiteSpace(input.EquipmentKey) || input.EquipmentKey.Length > 80)
                return Bad("Event key, event type, and equipment key are required.");
            var code = request.Headers["X-Controller-Code"].ToString().Trim().ToUpperInvariant();
            var credential = request.Headers["X-Station-Key"].ToString();
            if (code.Length == 0 || credential.Length < 32) return Results.Unauthorized();
            var candidates = await db.FuelControllers.Where(x => x.ControllerCode == code && x.Active).ToListAsync(ct);
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(credential));
            var controller = candidates.FirstOrDefault(x => CryptographicOperations.FixedTimeEquals(x.CredentialHash, hash));
            if (controller is null) return Results.Unauthorized();
            if (controller.AdapterVersion != "pts2.normalized.v1") return Conflict("This controller uses an unsupported adapter contract.");
            var allowedType = input.EventType is "fuel.completed" or "nozzle.total" or "pump.status" or "tank.measurement" or "tank.delivery.observation" or "equipment.alert";
            if (!allowedType) return Bad("Unsupported PTS-2 normalized event type.");
            var now = DateTime.UtcNow;
            if (input.DeviceAt > now.AddMinutes(5)) return Bad("Controller event time cannot be more than five minutes in the future.");
            var prior = await db.FuelControllerEvents.SingleOrDefaultAsync(x => x.ControllerId == controller.Id && x.EventKey == input.EventKey, ct);
            if (prior is not null) return Results.Ok(new { accepted = true, duplicate = true, eventId = prior.Id, status = prior.ProcessingStatus });

            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var replay = await db.FuelControllerEvents.FromSqlInterpolated($"""
                    SELECT * FROM dbo.FuelControllerEvents WITH (UPDLOCK, HOLDLOCK)
                    WHERE ControllerId = {controller.Id} AND EventKey = {input.EventKey}
                    """).SingleOrDefaultAsync(ct);
                if (replay is not null)
                {
                    await tx.CommitAsync(ct);
                    return Results.Ok(new { accepted = true, duplicate = true, eventId = replay.Id, status = replay.ProcessingStatus });
                }
                var stationShift = await db.StationShifts.AsNoTracking().Where(x => x.BranchId == controller.BranchId
                    && x.OpenedAt <= input.DeviceAt && (x.ClosedAt == null || x.ClosedAt >= input.DeviceAt))
                    .OrderByDescending(x => x.OpenedAt).FirstOrDefaultAsync(ct);
                var mapping = await db.FuelControllerMappings.SingleOrDefaultAsync(x => x.ControllerId == controller.Id
                    && x.EquipmentKey == input.EquipmentKey && x.Active, ct);
                var row = new FuelControllerEvent
                {
                    BranchId = controller.BranchId, ControllerId = controller.Id, StationShiftId = stationShift?.Id,
                    EventKey = input.EventKey, EventType = input.EventType, EquipmentKey = input.EquipmentKey,
                    DeviceAt = input.DeviceAt, ReceivedAt = now, Liters = input.Liters, PricePerLiter = input.PricePerLiter,
                    Amount = input.Amount, CumulativeLiters = input.CumulativeLiters, EquipmentStatus = Clean(input.Status, 40),
                    PayloadJson = Encoding.UTF8.GetString(bytes), ProcessingStatus = "Received",
                };
                db.FuelControllerEvents.Add(row);
                controller.LastSeenAt = now;
                await db.SaveChangesAsync(ct);
                var status = await ProcessControllerEventAsync(db, controller, row, mapping, input, userId: null, ct);
                db.AuditEvents.Add(new AuditEvent
                {
                    CreatedAt = now, Action = "FuelControllerEventReceived", EntityType = "FuelControllerEvent", EntityId = row.Id.ToString(),
                    NewValuesJson = JsonSerializer.Serialize(new { row.EventType, row.EventKey, row.EquipmentKey, row.DeviceAt, row.ProcessingStatus }),
                });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(new { accepted = true, eventId = row.Id, status });
            });
        }).AllowAnonymous();
    }

    static Task<string> ProcessControllerEventAsync(AppDb db, FuelController controller, FuelControllerEvent row,
        FuelControllerMapping? mapping, Pts2NormalizedEvent input, int? userId, CancellationToken ct) =>
        ProcessEventCoreAsync(db, controller, row, mapping, input, userId, ct);

    static async Task<string> ProcessEventCoreAsync(AppDb db, FuelController controller, FuelControllerEvent row,
        FuelControllerMapping? mapping, Pts2NormalizedEvent input, int? userId, CancellationToken ct)
    {
        if (row.EventType == "equipment.alert")
        {
            AddControllerException(db, row, "EquipmentAlert", input.Status ?? "Controller alert", "Controller reported an equipment alert.");
            return row.ProcessingStatus = "NeedsReview";
        }
        if (mapping is null)
        {
            AddControllerException(db, row, "UnmappedControllerEvent", "Controller event has no equipment mapping.", "Map this equipment key, then review the event.");
            return row.ProcessingStatus = "NeedsMapping";
        }
        row.PositionId = mapping.PositionId;
        row.TankId = mapping.TankId;
        if (row.EventType == "nozzle.total")
        {
            if (mapping.PositionId is not { } totalPositionId || input.CumulativeLiters is not { } total
                || total < 0 || decimal.Round(total, 3) != total)
            {
                AddControllerException(db, row, "InvalidNozzleTotal", "Nozzle total does not include valid cumulative liters or a nozzle mapping.",
                    "Review the controller key and cumulative total.", mapping.PositionId);
                return row.ProcessingStatus = "NeedsReview";
            }
            if (row.StationShiftId is { } totalShiftId)
            {
                var stationShift = await db.StationShifts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == totalShiftId
                    && x.BranchId == row.BranchId, ct);
                if (stationShift is null)
                {
                    AddControllerException(db, row, "NozzleTotalWithoutStationShift", "The cumulative nozzle reading is not attached to a station shift.",
                        "Select the correct station shift and review this reading.", totalPositionId);
                    return row.ProcessingStatus = "NeedsReview";
                }
                if (stationShift.Status == ShiftStatus.Closed)
                {
                    AddControllerException(db, row, "LateControllerMeterReading", "A controller meter reading arrived after the station shift was closed.",
                        "Keep the original closing snapshot and review this late reading as a follow-up event.", totalPositionId);
                    return row.ProcessingStatus = "NeedsReview";
                }
                var meter = await db.StationShiftNozzleMeters.SingleOrDefaultAsync(x => x.StationShiftId == totalShiftId
                    && x.PositionId == totalPositionId, ct);
                var latestPriorAt = await db.FuelControllerEvents.AsNoTracking()
                    .Where(x => x.Id != row.Id && x.ControllerId == row.ControllerId && x.EquipmentKey == row.EquipmentKey
                        && x.EventType == "nozzle.total")
                    .MaxAsync(x => (DateTime?)x.DeviceAt, ct);
                if (meter is null)
                {
                    AddControllerException(db, row, "NozzleTotalWithoutMeter", "No station-shift nozzle meter exists for this mapped controller reading.",
                        "Check nozzle setup and review the cumulative reading.", totalPositionId);
                    return row.ProcessingStatus = "NeedsReview";
                }
                if (latestPriorAt is not null && row.DeviceAt < latestPriorAt)
                {
                    AddControllerException(db, row, "OutOfOrderNozzleTotal", "An older cumulative nozzle reading arrived after a newer device reading.",
                        "Review this out-of-order meter event without replacing the latest reading.", totalPositionId);
                    return row.ProcessingStatus = "NeedsReview";
                }
                if (meter.ControllerOpening is null)
                {
                    meter.ControllerClosing = total;
                    AddControllerException(db, row, "MissingControllerOpeningBaseline", "No cumulative nozzle total was available when this station shift opened.",
                        "Use the manual meter reconciliation and establish a controller baseline at the next shift opening.", totalPositionId);
                    return row.ProcessingStatus = "NeedsReview";
                }
                if (meter.ControllerClosing is { } latest && total < latest)
                {
                    AddControllerException(db, row, "ControllerMeterReset", $"Cumulative nozzle total fell from {latest:0.000} L to {total:0.000} L.",
                        "Approve a meter replacement or reset with a documented opening baseline before using the new reading.", totalPositionId);
                    return row.ProcessingStatus = "NeedsReview";
                }
                meter.ControllerClosing = total;
            }
            else
            {
                AddControllerException(db, row, "NoStationShiftForNozzleTotal", "A cumulative nozzle reading arrived without an open station shift.",
                    "Keep this reading as evidence and review it against the next measured station opening.", totalPositionId);
                return row.ProcessingStatus = "NeedsReview";
            }
            return row.ProcessingStatus = "EvidenceOnly";
        }
        if (row.EventType == "pump.status") return row.ProcessingStatus = "EvidenceOnly";
        if (row.EventType == "tank.delivery.observation")
        {
            AddControllerException(db, row, "DeliveryObservation", "Controller observed a possible tank delivery.", "Match it to the supplier receipt. This event does not add stock.", tankId: mapping.TankId);
            return row.ProcessingStatus = "NeedsReceiptMatch";
        }
        if (row.EventType == "tank.measurement")
        {
            if (mapping.TankId is not { } tankId || input.Liters is not { } liters
                || liters < 0 || decimal.Round(liters, 3) != liters)
            {
                AddControllerException(db, row, "InvalidTankMeasurement", "Controller tank measurement is missing a mapped tank or valid liters.", "Review the controller mapping and event.", tankId: mapping.TankId);
                return row.ProcessingStatus = "NeedsReview";
            }
            var tank = await db.FuelTanks.AsNoTracking().SingleOrDefaultAsync(x => x.Id == tankId && x.BranchId == controller.BranchId, ct);
            if (tank is null || liters > tank.CapacityLiters)
            {
                AddControllerException(db, row, "TankMeasurementOutOfRange", "Controller tank liters exceed the configured tank capacity.", "Review the measurement and tank mapping.", tankId: tankId);
                return row.ProcessingStatus = "NeedsReview";
            }
            var measurement = new FuelTankMeasurement
            {
                ClientRef = EventGuid(controller.Id, row.EventKey), BranchId = controller.BranchId, TankId = tankId,
                StationShiftId = row.StationShiftId, Source = FuelMeasurementSource.Pts2Gauge, ObservedLiters = liters,
                ResolutionLiters = 0.001m, MeasuredAt = row.DeviceAt, ReceivedAt = row.ReceivedAt,
                ControllerEventKey = row.EventKey, Notes = "Received through the PTS-2 normalized monitoring adapter.",
            };
            db.FuelTankMeasurements.Add(measurement);
            return row.ProcessingStatus = "MeasurementRecorded";
        }
        if (row.EventType != "fuel.completed") return row.ProcessingStatus = "EvidenceOnly";
        if (mapping.PositionId is not { } positionId || input.Liters is not { } volume || input.PricePerLiter is not { } price
            || input.Amount is not { } amount || volume <= 0 || price <= 0 || amount <= 0
            || decimal.Round(volume, 3) != volume || decimal.Round(price, 3) != price || decimal.Round(amount, 2) != amount)
        {
            AddControllerException(db, row, "InvalidFuelEvent", "Completed fueling event is missing valid liters, price, amount, or nozzle mapping.", "Review controller source data and equipment mapping.");
            return row.ProcessingStatus = "NeedsReview";
        }
        if (row.StationShiftId is null)
        {
            AddControllerException(db, row, "NoStationShift", "Completed fueling arrived outside a known station shift.", "Supervisor must resolve the event against the correct station shift.", positionId: positionId);
            return row.ProcessingStatus = "NeedsStationShift";
        }
        var position = await db.FuelPositions.Include(x => x.Grade).ThenInclude(x => x.Product)
            .SingleOrDefaultAsync(x => x.Id == positionId && x.BranchId == controller.BranchId && x.Active, ct);
        if (position is null || !position.Grade.Active)
        {
            AddControllerException(db, row, "InactiveNozzle", "Controller event maps to an inactive nozzle.", "Review the equipment mapping.", positionId: positionId);
            return row.ProcessingStatus = "NeedsReview";
        }
        var expectedPrice = await db.FuelPriceHistories.AsNoTracking().Where(x => x.BranchId == controller.BranchId
            && x.GradeId == position.GradeId && x.EffectiveAt <= row.DeviceAt).OrderByDescending(x => x.EffectiveAt)
            .Select(x => (decimal?)x.PricePerLiter).FirstOrDefaultAsync(ct) ?? position.Grade.PricePerLiter;
        var amountCheck = decimal.Round(volume * price, 2, MidpointRounding.AwayFromZero);
        var priceMismatch = Math.Abs(price - expectedPrice) > .001m || Math.Abs(amount - amountCheck) > .01m;
        if (priceMismatch)
            AddControllerException(db, row, "ControllerPriceMismatch", $"Controller reported {price:0.000}/L and {amount:0.00}; station price at event time was {expectedPrice:0.000}/L.",
                "Supervisor review is required before this fueling can be sold.", positionId: positionId);
        var settings = await BusinessSettings.Load(db, ct);
        var taxId = position.Grade.Product.TaxClassId ?? settings.DefaultTaxClassId;
        var tax = settings.VatRegistered && taxId is not null ? await db.TaxClasses.FindAsync([taxId.Value], ct) : null;
        if ((tax?.Rate ?? 0) > 0 && !settings.PricesIncludeTax)
        {
            AddControllerException(db, row, "TaxConfiguration", "Fuel has VAT but the register is not set to tax-inclusive pricing.", "Fix tax setup before releasing this fueling to checkout.", positionId: positionId);
        }
        var candidates = await db.FuelDeliveries.AsNoTracking().Where(x => x.BranchId == controller.BranchId
            && x.StationShiftId == row.StationShiftId && x.PositionId == positionId && x.Source == FuelEntrySource.Manual
            && x.DispensedAt >= row.DeviceAt.AddMinutes(-2) && x.DispensedAt <= row.DeviceAt.AddMinutes(2))
            .ToListAsync(ct);
        var match = candidates.Where(x => Math.Abs(x.Liters - volume) <= .001m).ToList();
        if (match.Count > 0)
        {
            row.FuelDeliveryId = match.Count == 1 ? match[0].Id : null;
            AddControllerException(db, row, "ControllerManualMatch", match.Count == 1
                    ? "A manual fallback entry may be the same fueling received from the controller."
                    : "Several manual fallback entries may match this controller event.",
                "Review the candidate before recording any second physical movement.", positionId: positionId, deliveryId: row.FuelDeliveryId);
            return row.ProcessingStatus = "NeedsManualMatchReview";
        }
        var delivery = new FuelDelivery
        {
            ClientRef = EventGuid(controller.Id, row.EventKey), BranchId = controller.BranchId, StationShiftId = row.StationShiftId,
            PositionId = positionId, ProductId = position.Grade.ProductId, GradeName = position.Grade.Name, PositionLabel = position.Label,
            Liters = volume, PricePerLiter = price, Total = amount, TaxRate = tax?.Rate ?? 0m, ZeroRated = tax?.ZeroRated ?? false,
            DispensedAt = row.DeviceAt, Source = FuelEntrySource.Pts2, ControllerEventKey = row.EventKey,
            RequiresReview = priceMismatch || (tax?.Rate ?? 0m) > 0 && !settings.PricesIncludeTax
                || (position.TankId is not null && !await db.FuelMovements.AnyAsync(x => x.TankId == position.TankId && x.Kind == FuelMovementKind.OpeningBalance, ct))
                || await db.StationShifts.AnyAsync(x => x.Id == row.StationShiftId && x.Status == ShiftStatus.Closed, ct),
        };
        if (delivery.RequiresReview && await db.StationShifts.AnyAsync(x => x.Id == row.StationShiftId && x.Status == ShiftStatus.Closed, ct))
            AddControllerException(db, row, "LateControllerEvent", "Controller fueling arrived after its station shift was closed.",
                "Review the preserved device timestamp and include the late event in the next handover.", positionId, position.TankId);
        db.FuelDeliveries.Add(delivery);
        await db.SaveChangesAsync(ct);
        row.FuelDeliveryId = delivery.Id;
        if (position.TankId is { } positionTankId)
        {
            var hasOpening = await db.FuelMovements.AnyAsync(x => x.TankId == positionTankId && x.Kind == FuelMovementKind.OpeningBalance, ct);
            if (!hasOpening)
                AddControllerException(db, row, "UninitializedTankInventory", "The nozzle's tank has no approved opening balance.", "Set the measured tank opening balance before posting this stock movement.", positionId, positionTankId, delivery.Id);
            var movement = new FuelMovement
            {
                ClientRef = delivery.ClientRef, BranchId = controller.BranchId, TankId = positionTankId, StationShiftId = row.StationShiftId,
                PositionId = positionId, FuelDeliveryId = delivery.Id, Kind = FuelMovementKind.Dispensing,
                QuantityLiters = -volume, Reason = "Completed PTS-2 fueling event.", SourceRef = $"PTS-2:{controller.ControllerCode}:{row.EventKey}",
                OccurredAt = row.DeviceAt, CreatedAt = row.ReceivedAt,
            };
            db.FuelMovements.Add(movement);
            await db.SaveChangesAsync(ct);
            row.MovementId = movement.Id;
        }
        if (delivery.RequiresReview)
            return row.ProcessingStatus = priceMismatch ? "PriceMismatch" : "NeedsReview";
        return row.ProcessingStatus = "FuelRecorded";
    }

    static void AddControllerException(AppDb db, FuelControllerEvent row, string kind, string description,
        string reason, int? positionId = null, int? tankId = null, int? deliveryId = null)
    {
        var reference = EventGuid(row.ControllerId, $"exception:{row.EventKey}:{kind}");
        var existing = db.FuelExceptions.Local.SingleOrDefault(x => x.BranchId == row.BranchId && x.ClientRef == reference);
        if (existing is null) existing = db.FuelExceptions.SingleOrDefault(x => x.BranchId == row.BranchId && x.ClientRef == reference);
        if (existing is null)
        {
            existing = new FuelException { ClientRef = reference, BranchId = row.BranchId, CreatedAt = row.ReceivedAt };
            db.FuelExceptions.Add(existing);
        }
        existing.ControllerEventId = row.Id;
        existing.StationShiftId = row.StationShiftId;
        existing.PositionId = positionId;
        existing.TankId = tankId;
        existing.FuelDeliveryId = deliveryId;
        existing.Kind = kind;
        existing.Description = description;
        existing.Reason = reason;
        existing.Status = FuelExceptionStatus.Open;
    }

    static void ResolveControllerExceptions(AppDb db, long eventId, int reviewerId, DateTime reviewedAt,
        string reason, FuelExceptionStatus status)
    {
        foreach (var exception in db.FuelExceptions.Where(x => x.ControllerEventId == eventId && x.Status == FuelExceptionStatus.Open))
        {
            exception.Status = status;
            exception.ReviewedById = reviewerId;
            exception.ReviewedAt = reviewedAt;
            exception.Reason = $"{exception.Reason} | Review: {reason.Trim()}";
        }
    }

    static Guid EventGuid(int controllerId, string key)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"pts2:{controllerId}:{key}"));
        return new Guid(bytes.AsSpan(0, 16));
    }

    static async Task<byte[]?> ReadBodyLimitedAsync(Stream body, int limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var read = await body.ReadAsync(chunk, ct);
            if (read == 0) break;
            if (buffer.Length + read > limit) return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    static string? Clean(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(max, value.Trim().Length)];
    static IResult Bad(string message) => Results.Problem(message, statusCode: StatusCodes.Status400BadRequest);
    static IResult Conflict(string message) => Results.Problem(message, statusCode: StatusCodes.Status409Conflict);
}

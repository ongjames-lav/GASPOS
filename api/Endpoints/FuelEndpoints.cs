using System.Data;
using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class FuelEndpoints
{
    public record UnitInput(string? Code, string? Name);
    public record GradeInput(int? Id, string? Code, string? Name, decimal PricePerLiter, int? TaxClassId, bool Active);
    public record PositionInput(int? Id, string? Label, int GradeId, bool Active, int? TankId = null);
    public record DeliveryInput(Guid ClientRef, int PositionId, int? ShiftId, decimal Liters, decimal? Amount = null, int? StationShiftId = null);
    public record MeterInput(int PositionId, decimal Reading);

    public static void MapFuelEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/fuel");

        group.MapGet("/setup", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage, Perm.FuelInventoryManage, Perm.FuelControllerManage,
                    Perm.FuelReconciliationApprove) is { } denied) return denied;
            var branch = Branch(user);
            var now = DateTime.UtcNow;
            var grades = await db.FuelGrades.Where(x => x.BranchId == branch).OrderBy(x => x.Code)
                .Select(x => new { x.Id, x.Code, x.Name, x.PricePerLiter, x.Active, x.Product.TaxClassId }).ToListAsync(ct);
            var positions = await Positions(db, branch, now).ToListAsync(ct);
            var tanks = await db.FuelTanks.AsNoTracking().Where(x => x.BranchId == branch).OrderBy(x => x.Code)
                .Select(x => new { x.Id, x.Code, x.Name, x.GradeId, x.CapacityLiters, x.Active }).ToListAsync(ct);
            return Results.Ok(new { grades, positions, tanks });
        });

        group.MapGet("/units", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } denied) return denied;
            return Results.Ok(await db.UnitsOfMeasure.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct));
        });

        group.MapPut("/units", async (UnitInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } denied) return denied;
            var code = req.Code?.Trim().ToUpperInvariant() ?? "";
            var name = req.Name?.Trim() ?? "";
            if (!CodeValid(code, 12) || name.Length is < 1 or > 80) return Bad("Enter a unit code and name.");
            if (code == "L" && name != "Liter") return Bad("The Liter unit is reserved for measured fuel.");
            var unit = await db.UnitsOfMeasure.SingleOrDefaultAsync(x => x.Code == code, ct);
            if (unit is null) db.UnitsOfMeasure.Add(unit = new UnitOfMeasure { Code = code });
            unit.Name = name;
            AuditLog.Add(db, user, "UnitSaved", "UnitOfMeasure", code, null, new { code, name });
            await db.SaveChangesAsync(ct);
            return Results.Ok(unit);
        });

        group.MapPut("/grades", async (GradeInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } denied) return denied;
            var branch = Branch(user);
            var code = req.Code?.Trim().ToUpperInvariant() ?? "";
            var name = req.Name?.Trim() ?? "";
            if (branch == 0 || !CodeValid(code, 24) || name.Length is < 1 or > 100
                || req.PricePerLiter is <= 0 or > 10000 || decimal.Round(req.PricePerLiter, 3) != req.PricePerLiter)
                return Bad("Enter a grade code, name and positive price per liter with up to three decimals.");
            if (req.TaxClassId is { } tax && !await db.TaxClasses.AnyAsync(x => x.Id == tax, ct))
                return Bad("Select a valid tax class.");
            if (await db.FuelGrades.AnyAsync(x => x.BranchId == branch && x.Code == code && x.Id != req.Id, ct))
                return Conflict("This fuel grade code is already in use.");
            var grade = req.Id is { } id
                ? await db.FuelGrades.Include(x => x.Product).SingleOrDefaultAsync(x => x.Id == id && x.BranchId == branch, ct)
                : new FuelGrade
                {
                    BranchId = branch,
                    Product = new Product { FuelOnly = true, IsActive = false, Unit = "L", Category = "Fuel", Sku = $"GAS-{Guid.NewGuid():N}" },
                };
            if (grade is null) return Results.NotFound();
            var before = grade.Id == 0 ? null : new { grade.Code, grade.Name, grade.PricePerLiter, grade.Active };
            var priceChanged = grade.Id == 0 || grade.PricePerLiter != req.PricePerLiter;
            (grade.Code, grade.Name, grade.PricePerLiter, grade.Active) = (code, name, req.PricePerLiter, req.Active);
            grade.Product.Name = name;
            grade.Product.TaxClassId = req.TaxClassId;
            if (grade.Id == 0) db.FuelGrades.Add(grade);
            AuditLog.Add(db, user, "FuelGradeSaved", "FuelGrade", code, before, new { code, name, req.PricePerLiter, req.Active, req.TaxClassId });
            await db.SaveChangesAsync(ct);
            if (priceChanged)
            {
                db.FuelPriceHistories.Add(new FuelPriceHistory
                {
                    BranchId = branch, GradeId = grade.Id, PricePerLiter = grade.PricePerLiter, EffectiveAt = DateTime.UtcNow,
                    ChangedById = user.AssociateId(), Reason = "Fuel grade price updated in Maintenance.",
                });
                await db.SaveChangesAsync(ct);
            }
            return Results.Ok(new { grade.Id });
        });

        group.MapPut("/positions", async (PositionInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage, Perm.FuelInventoryManage) is { } denied) return denied;
            var branch = Branch(user);
            var label = req.Label?.Trim() ?? "";
            if (branch == 0 || label.Length is < 1 or > 60
                || !await db.FuelGrades.AnyAsync(x => x.BranchId == branch && x.Id == req.GradeId, ct))
                return Bad("Enter a pump/nozzle label and select a fuel grade.");
            if (await db.StationShifts.AnyAsync(x => x.BranchId == branch && x.Status == ShiftStatus.Open, ct))
                return Conflict("Close the station fuel shift before changing its nozzle setup.");
            if (req.TankId is { } tankId && !await db.FuelTanks.AnyAsync(x => x.Id == tankId && x.BranchId == branch && x.GradeId == req.GradeId && x.Active, ct))
                return Bad("Choose an active tank assigned to the selected fuel grade.");
            if (req.Active && await db.FuelPositions.CountAsync(x => x.BranchId == branch && x.Active && x.Id != req.Id, ct) >= 20)
                return Conflict("A station can have at most 20 active nozzles.");
            if (await db.FuelPositions.AnyAsync(x => x.BranchId == branch && x.Label == label && x.Id != req.Id, ct))
                return Conflict("This pump/nozzle label is already in use.");
            var position = req.Id is { } id
                ? await db.FuelPositions.SingleOrDefaultAsync(x => x.Id == id && x.BranchId == branch, ct)
                : new FuelPosition { BranchId = branch };
            if (position is null) return Results.NotFound();
            (position.Label, position.GradeId, position.Active, position.TankId) = (label, req.GradeId, req.Active, req.TankId);
            if (position.Id == 0) db.FuelPositions.Add(position);
            AuditLog.Add(db, user, "FuelPositionSaved", "FuelPosition", label, null, new { label, req.GradeId, req.Active });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { position.Id });
        });

        group.MapGet("/register", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.RegisterUse, Perm.CounterUse, Perm.TillManage) is { } denied) return denied;
            var branch = Branch(user);
            var stationShiftId = await db.StationShifts.Where(x => x.BranchId == branch && x.Status == ShiftStatus.Open)
                .OrderByDescending(x => x.OpenedAt).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
            var now = DateTime.UtcNow;
            var positions = await Positions(db, branch, now, activeOnly: true).ToListAsync(ct);
            var associateId = user.AssociateId();
            var tillOpen = associateId is { } cashierId && await db.Shifts.AnyAsync(x => x.BranchId == branch
                && x.AssociateId == cashierId && x.Status == ShiftStatus.Open, ct);
            var pending = await db.FuelDeliveries.AsNoTracking().Where(x => x.BranchId == branch && x.OrderId == null && !x.RequiresReview)
                .OrderBy(x => x.Id).Select(x => new
                {
                    x.Id, x.GradeName, x.PositionLabel, x.Liters, x.PricePerLiter, x.Total, x.ProductId, x.DispensedAt, x.Source,
                }).ToListAsync(ct);
            var assigned = await db.FuelDeliveries.AsNoTracking().Where(x => x.BranchId == branch && x.OrderId != null
                    && x.Order!.Status != OrderStatus.Completed && x.Order.Status != OrderStatus.Cancelled)
                .OrderBy(x => x.DispensedAt).Select(x => new
                {
                    x.Id, x.OrderId, x.RequiresReview, x.GradeName, x.PositionLabel, x.Liters, x.Total, x.DispensedAt, x.Source,
                    OrderNumber = x.Order!.Number, OrderStatus = x.Order.Status,
                    Balance = x.Order.Total - x.Order.Payments.Sum(p => p.Amount),
                }).ToListAsync(ct);
            var tanks = await db.FuelTanks.AsNoTracking().Where(t => t.BranchId == branch && t.Active).OrderBy(t => t.Code)
                .Select(t => new
                {
                    t.Id, t.Code, t.Name, Grade = t.Grade.Name, t.CapacityLiters,
                    BookLiters = db.FuelMovements.Where(m => m.TankId == t.Id).Sum(m => (decimal?)m.QuantityLiters) ?? 0m,
                }).ToListAsync(ct);
            return Results.Ok(new { stationShiftId, shiftId = stationShiftId, tillOpen, positions, pending, assigned, tanks });
        });

        group.MapPost("/deliveries", async (DeliveryInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.RegisterUse, Perm.CounterUse) is { } denied) return denied;
            var branch = Branch(user);
            if (req.ClientRef == Guid.Empty || branch == 0 || req.Liters is <= 0 or > 1000
                || decimal.Round(req.Liters, 3) != req.Liters
                || (req.Amount is { } suppliedAmount && (suppliedAmount <= 0 || decimal.Round(suppliedAmount, 2) != suppliedAmount)))
                return Bad("Enter a delivery reference and liters to three decimal places.");
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var stationShiftId = req.StationShiftId;
                if (stationShiftId is null && req.ShiftId is { } legacyTillId)
                    stationShiftId = await db.Shifts.Where(x => x.Id == legacyTillId && x.BranchId == branch)
                        .Select(x => x.StationShiftId).SingleOrDefaultAsync(ct);
                var prior = await db.FuelDeliveries.SingleOrDefaultAsync(x => x.BranchId == branch && x.ClientRef == req.ClientRef, ct);
                if (prior is not null)
                    return prior.PositionId == req.PositionId && prior.StationShiftId == stationShiftId && prior.Liters == req.Liters
                        ? Results.Ok(new { prior.Id }) : Conflict("The reference belongs to a different delivery.");
                if (stationShiftId is null || !await db.StationShifts.AnyAsync(x => x.Id == stationShiftId && x.BranchId == branch && x.Status == ShiftStatus.Open, ct))
                    return Conflict("Open the station fuel shift before recording a completed fueling.");
                var position = await db.FuelPositions.Include(x => x.Grade).ThenInclude(x => x.Product)
                    .SingleOrDefaultAsync(x => x.BranchId == branch && x.Id == req.PositionId && x.Active && x.Grade.Active, ct);
                if (position is null || !await db.StationShiftNozzleMeters.AnyAsync(x => x.StationShiftId == stationShiftId && x.PositionId == position.Id, ct))
                    return Bad("Select a nozzle with an opening meter reading for this station shift.");
                var monitored = await db.FuelControllerMappings.AnyAsync(x => x.BranchId == branch && x.PositionId == position.Id && x.Active, ct);
                var fallback = await db.FuelManualFallbacks.AnyAsync(x => x.BranchId == branch && x.StationShiftId == stationShiftId
                    && x.PositionId == position.Id && x.DisabledAt == null, ct);
                if (monitored && !fallback)
                    return Conflict("This nozzle is monitored. A supervisor must enable manual fallback before recording a manual entry.");
                if (position.TankId is { } mappedTank && !await db.FuelMovements.AnyAsync(x => x.TankId == mappedTank && x.Kind == FuelMovementKind.OpeningBalance, ct))
                    return Conflict("Record a measured opening balance for the nozzle's tank before inventory tracking begins.");
                var grade = position.Grade;
                var dispensedAt = DateTime.UtcNow;
                var price = await db.FuelPriceHistories.AsNoTracking().Where(x => x.BranchId == branch
                        && x.GradeId == grade.Id && x.EffectiveAt <= dispensedAt)
                    .OrderByDescending(x => x.EffectiveAt).Select(x => (decimal?)x.PricePerLiter).FirstOrDefaultAsync(ct)
                    ?? grade.PricePerLiter;
                var calculated = decimal.Round(req.Liters * price, 2, MidpointRounding.AwayFromZero);
                var settings = await BusinessSettings.Load(db, ct);
                var taxId = grade.Product.TaxClassId ?? settings.DefaultTaxClassId;
                var tax = settings.VatRegistered && taxId is not null ? await db.TaxClasses.FindAsync([taxId.Value], ct) : null;
                var actorId = user.AssociateId();
                if (actorId is null) return Results.Unauthorized();
                var tillShiftId = await db.Shifts.Where(x => x.BranchId == branch
                    && x.AssociateId == actorId && x.Status == ShiftStatus.Open).Select(x => (int?)x.Id).SingleOrDefaultAsync(ct);
                if (tillShiftId is null) return Conflict("Open your cashier till session before recording fuel.");
                var delivery = new FuelDelivery
                {
                    ClientRef = req.ClientRef, BranchId = branch, ShiftId = tillShiftId, StationShiftId = stationShiftId, PositionId = position.Id,
                    ProductId = grade.ProductId, AssociateId = actorId, Source = FuelEntrySource.Manual,
                    GradeName = grade.Name, PositionLabel = position.Label, Liters = req.Liters,
                    PricePerLiter = price, Total = calculated, DispensedAt = dispensedAt,
                    TaxRate = tax?.Rate ?? 0, ZeroRated = tax?.ZeroRated ?? false,
                };
                if (delivery.TaxRate > 0 && !settings.PricesIncludeTax)
                    return Bad("Set fuel checkout to tax-inclusive pricing before recording metered fuel.");
                db.FuelDeliveries.Add(delivery);
                AuditLog.Add(db, user, "FuelRecorded", "FuelDelivery", req.ClientRef.ToString(), null,
                    new { position.Label, grade.Name, req.Liters, price, calculated, stationShiftId, tillShiftId, source = FuelEntrySource.Manual });
                await db.SaveChangesAsync(ct);
                if (req.Amount is { } displayed && Math.Abs(displayed - calculated) > .01m)
                {
                    delivery.RequiresReview = true;
                    db.FuelExceptions.Add(new FuelException
                    {
                        ClientRef = Guid.NewGuid(), BranchId = branch, StationShiftId = stationShiftId, PositionId = position.Id,
                        FuelDeliveryId = delivery.Id, Kind = "ManualAmountMismatch",
                        Description = $"Displayed amount {displayed:0.00} differs from the station calculation {calculated:0.00}.",
                        Reason = "The system recorded liters at the effective station price; supervisor review is required.",
                        Status = FuelExceptionStatus.Open, ReportedById = actorId, CreatedAt = dispensedAt,
                    });
                }
                if (position.TankId is { } tankId)
                {
                    db.FuelMovements.Add(new FuelMovement
                    {
                        ClientRef = delivery.ClientRef, BranchId = branch, TankId = tankId, StationShiftId = stationShiftId,
                        PositionId = position.Id, FuelDeliveryId = delivery.Id, Kind = FuelMovementKind.Dispensing,
                        QuantityLiters = -delivery.Liters, Reason = "Completed fueling recorded at the register.",
                        SourceRef = $"FuelDelivery:{delivery.Id}", OccurredAt = delivery.DispensedAt, CreatedAt = DateTime.UtcNow,
                        CreatedById = actorId,
                    });
                    await db.SaveChangesAsync(ct);
                }
                await tx.CommitAsync(ct);
                return Results.Ok(new { delivery.Id });
            });
        });

        group.MapGet("/reconciliation", async (int? shiftId, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.AuditView, Perm.TillManage, Perm.FuelReconciliationApprove) is { } denied) return denied;
            var branch = Branch(user);
            var recent = await db.StationShifts.AsNoTracking().Where(x => x.BranchId == branch).OrderByDescending(x => x.OpenedAt)
                .Select(x => new { x.Id, x.OpenedAt, x.ClosedAt, x.Status, x.ClosingReason, x.ClosingSnapshotJson }).Take(60).ToListAsync(ct);
            var shift = shiftId is { } id ? recent.FirstOrDefault(x => x.Id == id) : recent.FirstOrDefault();
            if (shiftId is not null && shift is null) return Results.NotFound();
            var rows = shift is null ? [] : await db.StationShiftNozzleMeters.AsNoTracking().Where(x => x.StationShiftId == shift.Id)
                .OrderBy(x => x.PositionLabel).Select(x => new
                {
                    x.PositionId, x.PositionLabel, x.Opening, x.Closing, x.ControllerOpening, x.ControllerClosing,
                    Recorded = x.Closing != null ? x.RecordedLiters
                        : db.FuelDeliveries.Where(d => d.StationShiftId == x.StationShiftId && d.PositionId == x.PositionId).Sum(d => d.Liters)
                            - (db.FuelMovements.Where(m => m.StationShiftId == x.StationShiftId && m.PositionId == x.PositionId && m.Kind == FuelMovementKind.TestDraw)
                                .Sum(m => (decimal?)m.QuantityLiters) ?? 0m),
                    Unpaid = db.FuelDeliveries.Where(d => d.StationShiftId == x.StationShiftId && d.PositionId == x.PositionId && d.OrderId == null)
                        .Sum(d => (decimal?)d.Total) ?? 0m,
                    Variance = x.Closing == null ? (decimal?)null : x.Closing - x.Opening - x.RecordedLiters,
                    ControllerVariance = x.ControllerClosing == null || x.ControllerOpening == null ? (decimal?)null
                        : x.ControllerClosing - x.ControllerOpening - x.RecordedLiters,
                }).ToListAsync(ct);
            var tanks = shift is null ? [] : await StationShiftEndpoints.BuildTankChecksAsync(db, branch, shift.Id, ct);
            var tillSessions = shift is null ? [] : await db.Shifts.AsNoTracking().Where(x => x.StationShiftId == shift.Id)
                .OrderBy(x => x.TillNumber).Select(x => new
                {
                    x.Id, x.TillNumber, x.TillLabel, x.AssociateId, Cashier = x.Associate!.Name, x.Status, x.OpenedAt, x.ClosedAt,
                    x.ExpectedCash, x.ActualCash, x.Variance, x.ClosingReason,
                    CashPayments = db.Payments.Where(p => p.ShiftId == x.Id && p.Method == TenderMethod.Cash && p.Order!.Status != OrderStatus.Cancelled)
                        .Sum(p => (decimal?)p.Amount) ?? 0m,
                    NonCashPayments = db.Payments.Where(p => p.ShiftId == x.Id && p.Method != TenderMethod.Cash && p.Order!.Status != OrderStatus.Cancelled)
                        .Sum(p => (decimal?)p.Amount) ?? 0m,
                }).ToListAsync(ct);
            var outstandingFuel = shift is null ? [] : await StationShiftEndpoints.OutstandingAsync(db, branch, ct, shift.Id);
            var exceptions = shift is null ? [] : await db.FuelExceptions.AsNoTracking().Where(x => x.BranchId == branch && x.StationShiftId == shift.Id)
                .OrderBy(x => x.CreatedAt).ToListAsync(ct);
            var controllerEvents = shift is null ? [] : await db.FuelControllerEvents.AsNoTracking().Where(x => x.BranchId == branch && x.StationShiftId == shift.Id)
                .OrderBy(x => x.ReceivedAt).Select(x => new { x.Id, x.EventKey, x.EventType, x.EquipmentKey, x.DeviceAt, x.ReceivedAt,
                    x.ProcessingStatus, x.Liters, x.PricePerLiter, x.Amount, x.PositionId, x.TankId, x.FuelDeliveryId, x.MatchedReceiptId }).ToListAsync(ct);
            return Results.Ok(new { recent, shift, rows, tanks, tillSessions, outstandingFuel, exceptions, controllerEvents });
        });
    }

    internal sealed record PositionView(int Id, string Label, int GradeId, string GradeName, decimal PricePerLiter, bool Active, int? TankId);

    static IQueryable<PositionView> Positions(AppDb db, int branch, DateTime now, bool activeOnly = false) =>
        db.FuelPositions.AsNoTracking().Where(x => x.BranchId == branch && (!activeOnly || (x.Active && x.Grade.Active)))
        .OrderBy(x => x.Label).Select(x => new PositionView(x.Id, x.Label, x.GradeId, x.Grade.Name,
            db.FuelPriceHistories.Where(h => h.BranchId == branch && h.GradeId == x.GradeId && h.EffectiveAt <= now)
                .OrderByDescending(h => h.EffectiveAt).Select(h => (decimal?)h.PricePerLiter).FirstOrDefault() ?? x.Grade.PricePerLiter,
            x.Active, x.TankId));

    internal static bool ValidMeters(IReadOnlyList<MeterInput>? input, IEnumerable<int> expected)
    {
        var meters = input ?? [];
        return meters.Select(x => x.PositionId).Order().SequenceEqual(expected.Order())
            && meters.All(x => x.Reading is >= 0 and < 1_000_000_000 && decimal.Round(x.Reading, 3) == x.Reading);
    }

    internal static int Branch(ClaimsPrincipal user) => int.TryParse(user.FindFirstValue("branchId"), out var id) ? id : 0;
    static bool CodeValid(string code, int max) => code.Length > 0 && code.Length <= max
        && code.All(x => char.IsAsciiLetterOrDigit(x) || x is '-' or '_');
    internal static bool IsValidCode(string code, int max) => CodeValid(code, max);
    static IResult Bad(string message) => Results.Problem(message, statusCode: 400);
    static IResult Conflict(string message) => Results.Problem(message, statusCode: 409);

    internal static async Task SeedUnitsAsync(AppDb db)
    {
        if (!await db.UnitsOfMeasure.AnyAsync())
        {
            db.UnitsOfMeasure.AddRange(
                new UnitOfMeasure { Code = "L", Name = "Liter" },
                new UnitOfMeasure { Code = "PC", Name = "Piece" },
                new UnitOfMeasure { Code = "BOX", Name = "Box" });
            await db.SaveChangesAsync();
        }
    }
}

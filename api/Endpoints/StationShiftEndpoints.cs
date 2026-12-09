using System.Data;
using System.Security.Claims;
using System.Text.Json;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class StationShiftEndpoints
{
    internal sealed record TankCheck(int Id, string Code, string Name, decimal CapacityLiters,
        decimal BookLiters, decimal? ObservedLiters, decimal? VarianceLiters, decimal ToleranceLiters,
        bool HasVariance, bool RequiresReview);
    private sealed record NozzleDifference(int PositionId, string PositionLabel, decimal Opening, decimal Closing,
        decimal RecordedLiters, decimal VarianceLiters, decimal? ControllerOpening,
        decimal? ControllerClosing, decimal? ControllerVarianceLiters);

    public sealed record OpenStationShiftRequest(IReadOnlyList<FuelEndpoints.MeterInput>? Meters = null,
        IReadOnlyDictionary<int, string>? MeterResetReasons = null);
    public sealed record CloseStationShiftRequest(IReadOnlyList<FuelEndpoints.MeterInput>? Meters,
        string? Reason, bool TransferOutstanding);

    public static void MapStationShiftEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/till/station-shift");

        group.MapGet("/current", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TillManage, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var shift = await db.StationShifts.AsNoTracking()
                .Where(x => x.BranchId == me!.BranchId && x.Status == ShiftStatus.Open)
                .OrderByDescending(x => x.OpenedAt).FirstOrDefaultAsync(ct);
            if (shift is null) return Results.NoContent();

            var meters = await db.StationShiftNozzleMeters.AsNoTracking().Where(x => x.StationShiftId == shift.Id)
                .OrderBy(x => x.PositionLabel).ToListAsync(ct);
            var activeTills = await db.Shifts.AsNoTracking().Where(x => x.StationShiftId == shift.Id && x.Status == ShiftStatus.Open)
                .OrderBy(x => x.TillNumber).Select(x => new { x.Id, x.TillNumber, x.TillLabel, x.AssociateId, Cashier = x.Associate!.Name, x.OpenedAt })
                .ToListAsync(ct);
            var outstanding = await OutstandingAsync(db, me.BranchId, ct);
            var previous = await db.StationShifts.AsNoTracking().Where(x => x.BranchId == me.BranchId && x.Status == ShiftStatus.Closed)
                .OrderByDescending(x => x.ClosedAt).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
            return Results.Ok(new { shift, meters, activeTills, outstandingFuel = outstanding, previousStationShiftId = previous });
        });

        group.MapGet("/recent", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.TillManage, Perm.AuditView, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var rows = await db.StationShifts.AsNoTracking().Where(x => x.BranchId == me!.BranchId)
                .OrderByDescending(x => x.OpenedAt).Take(60)
                .Select(x => new { x.Id, x.OpenedAt, x.ClosedAt, x.Status, x.ClosingReason, x.PreviousStationShiftId })
                .ToListAsync(ct);
            var ids = rows.Select(x => x.Id).ToArray();
            var meters = await db.StationShiftNozzleMeters.AsNoTracking().Where(x => ids.Contains(x.StationShiftId))
                .OrderBy(x => x.PositionLabel).ToListAsync(ct);
            return Results.Ok(rows.Select(x => new { x.Id, x.OpenedAt, x.ClosedAt, x.Status, x.ClosingReason,
                x.PreviousStationShiftId, Meters = meters.Where(m => m.StationShiftId == x.Id) }));
        });

        group.MapPost("/open", async (OpenStationShiftRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var branch = me!.BranchId;
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<IResult>(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var existing = await db.StationShifts.FromSqlInterpolated($"""
                    SELECT * FROM dbo.StationShifts WITH (UPDLOCK, HOLDLOCK)
                    WHERE BranchId = {branch} AND Status = 0
                    """).FirstOrDefaultAsync(ct);
                if (existing is not null)
                    return Conflict("A station fuel shift is already open.");

                var positions = await db.FuelPositions.AsNoTracking()
                    .Where(x => x.BranchId == branch && x.Active && x.Grade.Active)
                    .OrderBy(x => x.Label).ToListAsync(ct);
                if (positions.Count is < 1 or > 20)
                    return Bad("Set up between one and 20 active nozzles before opening a station shift.");
                var unmapped = positions.Where(x => x.TankId is null).Select(x => x.Label).ToList();
                if (unmapped.Count > 0)
                    return Bad($"Assign every active nozzle to a fuel tank before opening a station shift: {string.Join(", ", unmapped)}.");
                var tankIds = positions.Select(x => x.TankId!.Value).Distinct().ToArray();
                var assignedTanks = await db.FuelTanks.AsNoTracking().Where(x => x.BranchId == branch && x.Active && tankIds.Contains(x.Id))
                    .Select(x => new { x.Id, x.GradeId }).ToDictionaryAsync(x => x.Id, ct);
                if (positions.Any(x => !assignedTanks.TryGetValue(x.TankId!.Value, out var tank) || tank.GradeId != x.GradeId))
                    return Bad("Each active nozzle must map to an active tank for the same fuel grade.");
                var tanksWithoutOpening = await db.FuelTanks.AsNoTracking().Where(x => tankIds.Contains(x.Id)
                        && !db.FuelMovements.Any(m => m.TankId == x.Id && m.Kind == FuelMovementKind.OpeningBalance))
                    .Select(x => x.Code).ToListAsync(ct);
                if (tanksWithoutOpening.Count > 0)
                    return Bad($"Record a measured, supervisor-approved opening balance for each mapped tank before opening: {string.Join(", ", tanksWithoutOpening)}.");

                var previous = await db.StationShifts.AsNoTracking()
                    .Where(x => x.BranchId == branch && x.Status == ShiftStatus.Closed)
                    .OrderByDescending(x => x.ClosedAt).FirstOrDefaultAsync(ct);
                var previousReadings = previous is null ? new Dictionary<int, decimal>()
                    : await db.StationShiftNozzleMeters.AsNoTracking().Where(x => x.StationShiftId == previous.Id && x.Closing != null)
                        .ToDictionaryAsync(x => x.PositionId, x => x.Closing!.Value, ct);
                var supplied = req.Meters ?? [];
                if (supplied.Select(x => x.PositionId).Distinct().Count() != supplied.Count
                    || supplied.Any(x => !positions.Any(p => p.Id == x.PositionId)
                        || x.Reading is < 0 or >= 1_000_000_000 || decimal.Round(x.Reading, 3) != x.Reading))
                    return Bad("Opening readings must be valid, unique, three-decimal values for active nozzles.");

                var resolved = new List<FuelEndpoints.MeterInput>();
                var resetReasons = req.MeterResetReasons ?? new Dictionary<int, string>();
                foreach (var position in positions)
                {
                    var entered = supplied.SingleOrDefault(x => x.PositionId == position.Id);
                    if (previousReadings.TryGetValue(position.Id, out var carried))
                    {
                        if (entered is not null && entered.Reading != carried)
                        {
                            var reason = resetReasons.GetValueOrDefault(position.Id)?.Trim();
                            if (string.IsNullOrWhiteSpace(reason))
                                return Bad($"{position.Label} must carry forward {carried:0.000} L. A meter reset needs a supervisor reason.");
                            db.FuelExceptions.Add(new FuelException
                            {
                                ClientRef = Guid.NewGuid(), BranchId = branch, StationShiftId = previous?.Id,
                                PositionId = position.Id, Kind = "MeterReset", Description = $"Opening meter changed from {carried:0.000} L to {entered.Reading:0.000} L.",
                                Reason = reason, Status = FuelExceptionStatus.Approved, ReportedById = me.Id,
                                ReviewedById = me.Id, CreatedAt = DateTime.UtcNow, ReviewedAt = DateTime.UtcNow,
                            });
                            resolved.Add(entered);
                        }
                        else resolved.Add(new(position.Id, carried));
                    }
                    else if (entered is not null) resolved.Add(entered);
                    else return Bad($"Enter the opening meter for {position.Label}; no previous closing reading is available.");
                }

                var now = DateTime.UtcNow;
                var stationShift = new StationShift
                {
                    BranchId = branch, OpenedById = me.Id, OpenedAt = now, Status = ShiftStatus.Open,
                    PreviousStationShiftId = previous?.Id,
                };
                db.StationShifts.Add(stationShift);
                await db.SaveChangesAsync(ct);
                foreach (var reading in resolved)
                {
                    var position = positions.Single(x => x.Id == reading.PositionId);
                    var mapping = await db.FuelControllerMappings.AsNoTracking().Where(x => x.BranchId == branch
                            && x.PositionId == position.Id && x.Active)
                        .OrderBy(x => x.Id).Select(x => new { x.ControllerId, x.EquipmentKey }).FirstOrDefaultAsync(ct);
                    var controllerBaseline = mapping is null ? null : await db.FuelControllerEvents.AsNoTracking()
                        .Where(x => x.ControllerId == mapping.ControllerId && x.EquipmentKey == mapping.EquipmentKey
                            && x.EventType == "nozzle.total" && x.DeviceAt <= now && x.CumulativeLiters != null)
                        .OrderByDescending(x => x.DeviceAt).Select(x => x.CumulativeLiters).FirstOrDefaultAsync(ct);
                    db.StationShiftNozzleMeters.Add(new StationShiftNozzleMeter
                    {
                        StationShiftId = stationShift.Id, PositionId = position.Id, PositionLabel = position.Label,
                        Opening = reading.Reading, ReadingResolution = 0.001m,
                        ControllerOpening = controllerBaseline, ControllerClosing = controllerBaseline,
                    });
                }
                AuditLog.Add(db, user, "StationShiftOpened", "StationShift", stationShift.Id.ToString(), null,
                    new { stationShift.BranchId, stationShift.OpenedAt, stationShift.PreviousStationShiftId, meters = resolved });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Created($"/api/till/station-shift/{stationShift.Id}", new { stationShift.Id, stationShift.OpenedAt, meters = resolved });
            });
        });

        group.MapPost("/{id:int}/close", async (int id, CloseStationShiftRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.FuelReconciliationApprove);
            if (error is not null) return error;
            var branch = me!.BranchId;
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<IResult>(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var shift = await db.StationShifts.FromSqlInterpolated($"""
                    SELECT * FROM dbo.StationShifts WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id} AND BranchId = {branch}
                    """).SingleOrDefaultAsync(ct);
                if (shift is null) return Results.NotFound();
                if (shift.Status != ShiftStatus.Open) return Conflict("This station shift is already closed.");
                if (await db.Shifts.AnyAsync(x => x.StationShiftId == id && x.Status == ShiftStatus.Open, ct))
                    return Conflict("Close every open cashier till session before closing the station fuel shift.");

                var meters = await db.StationShiftNozzleMeters.Where(x => x.StationShiftId == id).ToListAsync(ct);
                if (!FuelEndpoints.ValidMeters(req.Meters, meters.Select(x => x.PositionId)))
                    return Bad("Enter each nozzle's closing meter reading in liters.");

                var differences = new List<NozzleDifference>();
                foreach (var meter in meters)
                {
                    var closing = req.Meters!.Single(x => x.PositionId == meter.PositionId).Reading;
                    if (closing < meter.Opening) return Bad($"Closing reading for {meter.PositionLabel} cannot be below its opening.");
                    var dispensed = await db.FuelDeliveries.Where(x => x.StationShiftId == id && x.PositionId == meter.PositionId)
                        .SumAsync(x => (decimal?)x.Liters, ct) ?? 0m;
                    var testDraw = await db.FuelMovements.Where(x => x.StationShiftId == id && x.PositionId == meter.PositionId && x.Kind == FuelMovementKind.TestDraw)
                        .SumAsync(x => (decimal?)x.QuantityLiters, ct) ?? 0m;
                    var expected = dispensed - testDraw;
                    var variance = decimal.Round(closing - meter.Opening - expected, 3, MidpointRounding.AwayFromZero);
                    meter.Closing = closing;
                    meter.RecordedLiters = expected;
                    meter.VarianceLiters = variance;
                    decimal? controllerVariance = meter.ControllerOpening is { } controllerOpen && meter.ControllerClosing is { } controllerClose
                        ? decimal.Round((controllerClose - controllerOpen) - expected, 3, MidpointRounding.AwayFromZero)
                        : null;
                    if (variance != 0 || controllerVariance is not null and not 0)
                    {
                        differences.Add(new NozzleDifference(meter.PositionId, meter.PositionLabel, meter.Opening, closing,
                            expected, variance, meter.ControllerOpening, meter.ControllerClosing, controllerVariance));
                    }
                }

                var openFuel = await OutstandingAsync(db, branch, ct, id);
                if (openFuel.Count > 0 && !req.TransferOutstanding)
                    return Bad("Confirm the outstanding fuel handover before closing this station shift.");

                var tankRows = await BuildTankChecksAsync(db, branch, id, ct);
                var tankDifferences = tankRows.Where(row => row.HasVariance).ToList();
                var unresolvedEvents = await db.FuelControllerEvents.CountAsync(x => x.BranchId == branch
                    && x.StationShiftId == id && (x.ProcessingStatus == "NeedsReview" || x.ProcessingStatus == "PriceMismatch"
                        || x.ProcessingStatus == "NeedsMapping" || x.ProcessingStatus == "NeedsManualMatchReview"
                        || x.ProcessingStatus == "NeedsReceiptMatch" || x.ProcessingStatus == "NeedsStationShift"), ct);
                var unresolvedExceptions = await db.FuelExceptions.CountAsync(x => x.BranchId == branch
                    && x.StationShiftId == id && x.Status == FuelExceptionStatus.Open, ct);
                if ((openFuel.Count > 0 || differences.Count > 0 || tankDifferences.Count > 0 || unresolvedEvents > 0 || unresolvedExceptions > 0)
                    && string.IsNullOrWhiteSpace(req.Reason))
                    return Bad("A supervisor reason is required to document outstanding fuel or unresolved reconciliation issues.");

                var closedAt = DateTime.UtcNow;
                var closeReason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim();
                foreach (var difference in differences)
                {
                    db.FuelExceptions.Add(new FuelException
                    {
                        ClientRef = Guid.NewGuid(), BranchId = branch, StationShiftId = id, PositionId = difference.PositionId,
                        Kind = "NozzleMeterVariance", Description = $"{difference.PositionLabel} closed with a meter variance of {difference.VarianceLiters:0.000} L.",
                        Reason = closeReason ?? "Nozzle meter variance was recorded during supervisor close.",
                        Status = FuelExceptionStatus.Approved, ReportedById = me.Id, ReviewedById = me.Id,
                        CreatedAt = closedAt, ReviewedAt = closedAt,
                    });
                }
                foreach (var item in tankDifferences)
                {
                    db.FuelExceptions.Add(new FuelException
                    {
                        ClientRef = Guid.NewGuid(), BranchId = branch, StationShiftId = id, TankId = item.Id,
                        Kind = "TankStockVariance", Description = $"Station shift closed with a tank-stock variance of {item.VarianceLiters:0.000} L.",
                        Reason = closeReason!, Status = FuelExceptionStatus.Approved, ReportedById = me.Id,
                        ReviewedById = me.Id, CreatedAt = closedAt, ReviewedAt = closedAt,
                    });
                }
                // Save close-generated exception IDs before freezing the shift snapshot.
                await db.SaveChangesAsync(ct);

                var unpaidByNozzle = await db.FuelDeliveries.AsNoTracking().Where(x => x.BranchId == branch
                        && x.StationShiftId == id && x.OrderId == null)
                    .GroupBy(x => x.PositionId).Select(g => new { PositionId = g.Key, Amount = g.Sum(x => (decimal?)x.Total) ?? 0m })
                    .ToDictionaryAsync(x => x.PositionId, x => x.Amount, ct);
                var nozzleReadings = meters.OrderBy(x => x.PositionLabel).Select(x => new
                {
                    positionId = x.PositionId, positionLabel = x.PositionLabel, opening = x.Opening, closing = x.Closing,
                    recorded = x.RecordedLiters, variance = x.VarianceLiters, controllerOpening = x.ControllerOpening,
                    controllerClosing = x.ControllerClosing,
                    controllerVariance = x.ControllerOpening is { } controllerOpen && x.ControllerClosing is { } controllerClose
                        ? decimal.Round(controllerClose - controllerOpen - x.RecordedLiters, 3, MidpointRounding.AwayFromZero) : (decimal?)null,
                    unpaid = unpaidByNozzle.GetValueOrDefault(x.PositionId),
                }).ToList();
                var tillRows = await db.Shifts.AsNoTracking().Where(x => x.StationShiftId == id)
                    .OrderBy(x => x.TillNumber).Select(x => new
                    {
                        x.Id, x.TillNumber, x.TillLabel, x.AssociateId, Cashier = x.Associate!.Name, x.Status, x.OpenedAt, x.ClosedAt,
                        x.ExpectedCash, x.ActualCash, x.Variance, x.ClosingReason,
                        CashPayments = db.Payments.Where(p => p.ShiftId == x.Id && p.Method == TenderMethod.Cash && p.Order!.Status != OrderStatus.Cancelled)
                            .Sum(p => (decimal?)p.Amount) ?? 0m,
                        NonCashPayments = db.Payments.Where(p => p.ShiftId == x.Id && p.Method != TenderMethod.Cash && p.Order!.Status != OrderStatus.Cancelled)
                            .Sum(p => (decimal?)p.Amount) ?? 0m,
                    }).ToListAsync(ct);
                var controllerEvents = await db.FuelControllerEvents.AsNoTracking().Where(x => x.BranchId == branch && x.StationShiftId == id)
                    .OrderBy(x => x.ReceivedAt).Select(x => new { x.Id, x.ControllerId, x.EventKey, x.EventType, x.EquipmentKey,
                        x.DeviceAt, x.ReceivedAt, x.ProcessingStatus, x.Liters, x.PricePerLiter, x.Amount, x.CumulativeLiters,
                        x.EquipmentStatus, x.PositionId, x.TankId, x.FuelDeliveryId, x.MatchedReceiptId }).ToListAsync(ct);
                var exceptionsAtClose = await db.FuelExceptions.AsNoTracking().Where(x => x.BranchId == branch && x.StationShiftId == id)
                    .OrderBy(x => x.CreatedAt).Select(x => new { x.Id, x.StationShiftId, x.PositionId, x.TankId, x.FuelDeliveryId,
                        x.ControllerEventId, x.Kind, x.Description, x.Reason, x.Status, x.CreatedAt, x.ReviewedAt }).ToListAsync(ct);
                shift.OutstandingFuelJson = JsonSerializer.Serialize(openFuel);
                shift.ClosedAt = closedAt;
                shift.ClosedById = me.Id;
                shift.ApprovedById = me.Id;
                shift.ClosingReason = closeReason;
                shift.Status = ShiftStatus.Closed;
                var snapshot = new
                {
                    stationShiftId = id, closedAt, meterDifferences = differences, nozzleReadings,
                    tankChecks = tankRows, tankDifferences, unresolvedControllerEvents = unresolvedEvents,
                    unresolvedExceptions, tillSessions = tillRows, outstandingFuel = openFuel,
                    controllerEvents, exceptionsAtClose,
                };
                shift.ClosingSnapshotJson = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                AuditLog.Add(db, user, "StationShiftClosed", "StationShift", id.ToString(), null, snapshot, req.Reason);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(snapshot);
            });
        });
    }

    private sealed record OutstandingFuel(string Type, int? DeliveryId, int[] DeliveryIds, int? OrderId,
        int? StationShiftId, string? OrderNumber, string? PositionLabel, string? GradeName,
        decimal? Liters, decimal? Total, decimal Balance, DateTime? DispensedAt, bool RequiresReview);

    internal static async Task<List<object>> OutstandingAsync(AppDb db, int branch, CancellationToken ct, int? stationShiftId = null)
    {
        var rows = new List<object>();
        var unclaimed = await db.FuelDeliveries.AsNoTracking().Where(x => x.BranchId == branch && x.OrderId == null
                && (stationShiftId == null || x.StationShiftId == stationShiftId))
            .OrderBy(x => x.DispensedAt).Select(x => new OutstandingFuel("Unclaimed", x.Id, new[] { x.Id }, null,
                x.StationShiftId, null, x.PositionLabel, x.GradeName, x.Liters, x.Total, x.Total, x.DispensedAt, x.RequiresReview))
            .ToListAsync(ct);
        rows.AddRange(unclaimed);

        var assignedDeliveries = await db.FuelDeliveries.AsNoTracking().Where(x => x.BranchId == branch && x.OrderId != null
                && (stationShiftId == null || x.StationShiftId == stationShiftId))
            .Select(x => new { x.Id, OrderId = x.OrderId!.Value, x.StationShiftId, x.Liters, x.RequiresReview })
            .ToListAsync(ct);
        var orderIds = assignedDeliveries.Select(x => x.OrderId).Distinct().ToArray();
        var orders = await db.Orders.AsNoTracking().Where(x => orderIds.Contains(x.Id) && x.BranchId == branch
                && x.Status != OrderStatus.Completed && x.Status != OrderStatus.Cancelled)
            .Select(x => new
            {
                x.Id, x.Number, x.Total, Paid = x.Payments.Sum(p => (decimal?)p.Amount) ?? 0m,
            }).ToListAsync(ct);
        var orderById = orders.ToDictionary(x => x.Id);
        foreach (var group in assignedDeliveries.GroupBy(x => x.OrderId))
        {
            if (!orderById.TryGetValue(group.Key, out var order)) continue;
            rows.Add(new OutstandingFuel("AssignedSale", null, group.Select(x => x.Id).ToArray(), order.Id,
                group.Select(x => x.StationShiftId).FirstOrDefault(), order.Number, null, null,
                group.Sum(x => x.Liters), null, Math.Max(order.Total - order.Paid, 0m), null, group.Any(x => x.RequiresReview)));
        }
        return rows;
    }

    internal static async Task<List<TankCheck>> BuildTankChecksAsync(AppDb db, int branch, int stationShiftId, CancellationToken ct)
    {
        var tanks = await db.FuelTanks.AsNoTracking().Where(x => x.BranchId == branch && x.Active).OrderBy(x => x.Code).ToListAsync(ct);
        var rows = new List<TankCheck>();
        foreach (var tank in tanks)
        {
            var measurement = await db.FuelTankMeasurements.AsNoTracking().Where(x => x.TankId == tank.Id && x.StationShiftId == stationShiftId)
                .OrderByDescending(x => x.MeasuredAt).FirstOrDefaultAsync(ct);
            var book = measurement is null ? await db.FuelMovements.AsNoTracking().Where(x => x.TankId == tank.Id)
                .SumAsync(x => (decimal?)x.QuantityLiters, ct) ?? 0m
                : await db.FuelMovements.AsNoTracking().Where(x => x.TankId == tank.Id && x.OccurredAt <= measurement.MeasuredAt)
                    .SumAsync(x => (decimal?)x.QuantityLiters, ct) ?? 0m;
            var observed = measurement?.ObservedLiters;
            var variance = observed is null ? (decimal?)null : decimal.Round(observed.Value - book, 3, MidpointRounding.AwayFromZero);
            rows.Add(new TankCheck(tank.Id, tank.Code, tank.Name, tank.CapacityLiters, book, observed, variance,
                tank.VarianceToleranceLiters, variance is not null and not 0m,
                variance is { } v && Math.Abs(v) > tank.VarianceToleranceLiters));
        }
        return rows;
    }

    static IResult Bad(string message) => Results.Problem(message, statusCode: StatusCodes.Status400BadRequest);
    static IResult Conflict(string message) => Results.Problem(message, statusCode: StatusCodes.Status409Conflict);
}

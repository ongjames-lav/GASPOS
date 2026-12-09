using System.Data;
using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// The till: a shift a cashier opens with a starting cash count, cash in/out during it, and
/// the X/Y-reading pair that let them check or close it.
/// </summary>
public static class TillEndpoints
{

    internal sealed record ShiftDto(int Id, int BranchId, int AssociateId, string AssociateName,
        DateTime OpenedAt, decimal OpeningCash, ShiftStatus Status, int? StationShiftId, int? TillNumber, string? TillLabel);

    public static void MapTillEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/till");
        MapZReading(group);

        group.MapPost("/shift/open", async (OpenShiftRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;
            if (req.OpeningCash < 0)
                return Results.Problem("Opening cash cannot be negative.", statusCode: StatusCodes.Status400BadRequest);

            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var stationShift = await db.StationShifts.FromSqlInterpolated($"""
                    SELECT * FROM dbo.StationShifts WITH (UPDLOCK, HOLDLOCK)
                    WHERE BranchId = {me!.BranchId} AND Status = 0
                    """).SingleOrDefaultAsync(ct);
                if (stationShift is null)
                    return Results.Problem("Open the station fuel shift before opening a cashier till.", statusCode: StatusCodes.Status409Conflict);
                if (await db.Shifts.AnyAsync(s => s.BranchId == me.BranchId && s.AssociateId == me.Id && s.Status == ShiftStatus.Open, ct))
                    return Results.Problem("You already have an open till session.", statusCode: StatusCodes.Status409Conflict);
                var openTillNumbers = await db.Shifts.Where(s => s.BranchId == me.BranchId && s.StationShiftId == stationShift.Id && s.Status == ShiftStatus.Open)
                    .Select(s => s.TillNumber).ToListAsync(ct);
                if (openTillNumbers.Count >= 4)
                    return Results.Problem("This station already has four open till sessions.", statusCode: StatusCodes.Status409Conflict);
                var tillNumber = req.TillNumber ?? Enumerable.Range(1, 4).FirstOrDefault(n => !openTillNumbers.Contains(n));
                if (tillNumber is < 1 or > 4 || openTillNumbers.Contains(tillNumber))
                    return Results.Problem("Select an available till from 1 through 4.", statusCode: StatusCodes.Status409Conflict);

                // RMO 24-2023: nothing is recorded for a business date after its Z-reading, and every day gets its Z-reading.
                var clock = BusinessClock.For(await BusinessSettings.Load(db, ct));
                var today = clock.DateOf(DateTime.UtcNow);
                if (await db.ZReadings.AnyAsync(z => z.BranchId == me!.BranchId && z.BusinessDate == today, ct))
                    return Results.Problem("The end-of-day Z-reading for today is done. The till opens again on the next business day.",
                        statusCode: StatusCodes.Status409Conflict);
                var waiting = await db.Shifts.Where(s => s.BranchId == me!.BranchId && s.Status == ShiftStatus.Closed && s.ZReadingId == null)
                    .Select(s => s.ClosedAt).ToListAsync(ct);
                if (waiting.Any(c => c is { } closed && clock.DateOf(closed) < today))
                    return Results.Problem("Do the end-of-day Z-reading for the earlier business day before opening the till.",
                        statusCode: StatusCodes.Status409Conflict);

                var shift = new Shift
                {
                    BranchId = me!.BranchId,
                    StationShiftId = stationShift.Id,
                    TillNumber = tillNumber,
                    TillLabel = string.IsNullOrWhiteSpace(req.TillLabel) ? $"Till {tillNumber}" : req.TillLabel.Trim()[..Math.Min(60, req.TillLabel.Trim().Length)],
                    AssociateId = me.Id,
                    OpenedAt = DateTime.UtcNow,
                    OpeningCash = req.OpeningCash,
                    ExpectedCash = req.OpeningCash,
                    Status = ShiftStatus.Open,
                };
                db.Shifts.Add(shift);
                AuditLog.Add(db, user, "TillSessionOpened", "Shift", null, null,
                    new { shift.BranchId, shift.StationShiftId, shift.TillNumber, shift.TillLabel, shift.OpeningCash });
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);

                return Results.Created($"/api/till/shift/{shift.Id}", ToDto(shift, me.Name));
            });
        });

        group.MapGet("/shift/current", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;

            var shift = await db.Shifts.AsNoTracking().Include(s => s.Associate)
                .SingleOrDefaultAsync(s => s.BranchId == me!.BranchId && s.AssociateId == me.Id && s.Status == ShiftStatus.Open, ct);

            return shift is null ? Results.NoContent() : Results.Ok(ToDto(shift, shift.Associate!.Name));
        });

        group.MapPost("/shift/{id:int}/cash-movement", async (
            int id, CashMovementRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;
            if (req.Amount <= 0 || string.IsNullOrWhiteSpace(req.Reason))
                return Results.Problem("A positive amount and a reason are required.", statusCode: StatusCodes.Status400BadRequest);
            if (!Enum.TryParse<CashMovementType>(req.Type, ignoreCase: true, out var type))
                return Results.Problem("Movement type must be CashIn or CashOut.", statusCode: StatusCodes.Status400BadRequest);

            var shift = await db.Shifts.SingleOrDefaultAsync(s => s.Id == id && s.BranchId == me!.BranchId && s.Status == ShiftStatus.Open, ct);
            if (shift is null) return Results.NotFound();
            if (shift.AssociateId != me.Id) return Results.Forbid();

            var movement = new CashMovement
            {
                ShiftId = id,
                AssociateId = me!.Id,
                Type = type,
                Amount = req.Amount,
                Reason = req.Reason.Trim(),
                CreatedAt = DateTime.UtcNow,
            };
            db.CashMovements.Add(movement);
            shift.ExpectedCash += type == CashMovementType.CashIn ? req.Amount : -req.Amount;
            AuditLog.Add(db, user, "CashMovementCreated", "CashMovement", null, null,
                new { movement.ShiftId, Type = req.Type, movement.Amount }, movement.Reason);
            await db.SaveChangesAsync(ct);

            return Results.Ok(movement);
        });

        group.MapGet("/shift/{id:int}/x-reading", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;
            var shift = await db.Shifts.SingleOrDefaultAsync(s => s.Id == id && s.BranchId == me!.BranchId && s.Status == ShiftStatus.Open, ct);
            if (shift is null) return Results.NotFound();
            if (shift.AssociateId != me.Id) return Results.Forbid();
            return Results.Ok(await BuildReadingAsync(db, shift, ct));
        });

        // Closing a till at the end of a shift is the X-reading (RMO 24-2023); the Z-reading is the end-of-day one below.
        group.MapPost("/shift/{id:int}/close", async (int id, CloseShiftRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;
            if (req.ActualCash < 0)
                return Results.Problem("Actual cash cannot be negative.", statusCode: StatusCodes.Status400BadRequest);

            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                // Not filtered to Status = Open: a shift this plan only ever closes via this
                // same endpoint must still be found on a repeat attempt, so the check below
                // can tell "already has a Z-reading" (409) apart from "never existed" (404).
                var shift = await db.Shifts.FromSqlInterpolated($"""
                    SELECT * FROM dbo.Shifts WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id} AND BranchId = {me!.BranchId}
                    """).SingleOrDefaultAsync(ct);
                if (shift is null) return Results.NotFound();

                if (shift.Status != ShiftStatus.Open)
                    return Results.Problem("This shift is already closed.", statusCode: StatusCodes.Status409Conflict);

                var reading = await BuildReadingAsync(db, shift, ct);
                var variance = req.ActualCash - reading.ExpectedCash;
                if (variance != 0 && string.IsNullOrWhiteSpace(req.ClosingReason))
                    return Results.Problem("Enter a reason for the cash difference before closing this till.", statusCode: 400);
                shift.ExpectedCash = reading.ExpectedCash;
                shift.ActualCash = req.ActualCash;
                shift.Variance = variance;
                shift.ClosingReason = req.ClosingReason;
                shift.ClosedAt = DateTime.UtcNow;
                shift.Status = ShiftStatus.Closed;

                var record = new { reading, actualCash = req.ActualCash, variance, closingReason = req.ClosingReason, closedAt = shift.ClosedAt };
                AuditLog.Add(db, user, "TillSessionClosed", "Shift", id.ToString(), null, record, req.ClosingReason);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);

                return Results.Ok(record);
            });
        });
    }

    /// <summary>The biggest accumulated grand total a Z-reading holds: 12 digits including the two decimals (RMO 24-2023 IV.5.a).</summary>
    internal const decimal MaxAccumulated = 9_999_999_999.99m;

    static void MapZReading(RouteGroupBuilder group)
    {
        // Where the business day stands: is its Z-reading done, how many closed tills wait for it, is a till still open.
        group.MapGet("/day", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;
            var clock = BusinessClock.For(await BusinessSettings.Load(db, ct));
            var today = clock.DateOf(DateTime.UtcNow);
            var waiting = await db.Shifts.AsNoTracking().CountAsync(s => s.BranchId == me!.BranchId && s.Status == ShiftStatus.Closed && s.ZReadingId == null, ct);
            var open = await db.Shifts.AsNoTracking().AnyAsync(s => s.BranchId == me!.BranchId && s.Status == ShiftStatus.Open, ct);
            var done = await db.ZReadings.AsNoTracking().AnyAsync(z => z.BranchId == me!.BranchId && z.BusinessDate == today, ct);
            return Results.Ok(new { businessDate = today, waiting, open, zDone = done });
        });

        // The end-of-day reading: closes the business day for this terminal. One per business date, never edited.
        group.MapPost("/z-reading", async (ZReadingRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await CounterStaff(db, user, ct);
            if (error is not null) return error;
            if ((req.ManualInvoiceFrom?.Length ?? 0) > 30 || (req.ManualInvoiceTo?.Length ?? 0) > 30 || (req.Remarks?.Length ?? 0) > 250)
                return Results.Problem("The manual invoice numbers can be up to 30 characters and the remarks up to 250.", statusCode: StatusCodes.Status400BadRequest);

            var clock = BusinessClock.For(await BusinessSettings.Load(db, ct));
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                if (await db.Shifts.AnyAsync(s => s.BranchId == me!.BranchId && s.Status == ShiftStatus.Open, ct))
                    return Results.Problem("Close the open till (X-reading) before the end-of-day Z-reading.", statusCode: StatusCodes.Status409Conflict);

                var pending = await db.Shifts.Where(s => s.BranchId == me!.BranchId && s.Status == ShiftStatus.Closed && s.ZReadingId == null).ToListAsync(ct);
                if (pending.Count == 0)
                    return Results.Problem("There is no closed till waiting for a Z-reading.", statusCode: StatusCodes.Status409Conflict);

                // The business day is the one the last till closed on, so a Z-reading done just after midnight still reads that day.
                var start = pending.Min(s => s.OpenedAt);
                var end = pending.Max(s => s.ClosedAt!.Value);
                var date = clock.DateOf(end);
                if (await db.ZReadings.AnyAsync(z => z.BranchId == me!.BranchId && z.BusinessDate == date, ct))
                    return Results.Problem("This business day already has its Z-reading.", statusCode: StatusCodes.Status409Conflict);

                var last = await db.ZReadings.Where(z => z.BranchId == me!.BranchId).OrderByDescending(z => z.ZCounter).FirstOrDefaultAsync(ct);
                var paid = db.Orders.AsNoTracking().Where(o => o.BranchId == me!.BranchId && o.Status == OrderStatus.Completed);
                var day = await paid.Where(o => o.PaidAt >= start && o.PaidAt <= end).SumAsync(o => (decimal?)o.Total, ct) ?? 0m;
                // The first Z-reading carries in everything sold before it, so a branch that ran before this feature keeps its total.
                var previous = last?.PresAccum ?? await paid.Where(o => o.PaidAt < start).SumAsync(o => (decimal?)o.Total, ct) ?? 0m;
                var reset = last?.ResetCounter ?? 0;
                var present = previous + day;
                if (present > MaxAccumulated) { reset++; previous = 0m; present = day; }

                var z = new ZReading
                {
                    BranchId = me!.BranchId, BusinessDate = date, ZCounter = (last?.ZCounter ?? 0) + 1, ResetCounter = reset,
                    PrevAccum = previous, PresAccum = present, ClosedAt = DateTime.UtcNow, ClosedById = me.Id,
                    ManualInvoiceFrom = string.IsNullOrWhiteSpace(req.ManualInvoiceFrom) ? null : req.ManualInvoiceFrom.Trim(),
                    ManualInvoiceTo = string.IsNullOrWhiteSpace(req.ManualInvoiceTo) ? null : req.ManualInvoiceTo.Trim(),
                    Remarks = string.IsNullOrWhiteSpace(req.Remarks) ? null : req.Remarks.Trim(),
                };
                db.ZReadings.Add(z);
                await db.SaveChangesAsync(ct);
                foreach (var shift in pending) shift.ZReadingId = z.Id;
                AuditLog.Add(db, user, "ZReadingGenerated", "ZReading", z.Id.ToString(), null,
                    new { z.ZCounter, z.ResetCounter, z.PrevAccum, z.PresAccum, businessDate = date, shifts = pending.Select(s => s.Id) }, z.Remarks);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);

                return Results.Created($"/api/reports/zreadings/{z.Id}", new { id = z.Id, z.ZCounter, z.ResetCounter, z.BusinessDate, z.PrevAccum, z.PresAccum });
            });
        });
    }

    internal sealed record ShiftReadingDto(int ShiftId, int TransactionCount, decimal SalesTotal,
        decimal CashSales, decimal NonCashSales, decimal CashRefunds, decimal CashIn, decimal CashOut,
        decimal OpeningCash, decimal ExpectedCash, DateTime GeneratedAt, decimal Deposits = 0m);

    internal static async Task<ShiftReadingDto> BuildReadingAsync(AppDb db, Shift shift, CancellationToken ct)
    {
        var payments = await db.Payments.AsNoTracking().Where(p => p.ShiftId == shift.Id && p.Order!.Status != OrderStatus.Cancelled).ToListAsync(ct);
        var cashSales = payments.Where(p => p.Method == TenderMethod.Cash).Sum(p => p.Amount);
        var nonCashSales = payments.Where(p => p.Method != TenderMethod.Cash).Sum(p => p.Amount);
        var cashRefunds = await db.ReturnRequests.AsNoTracking()
            .Where(r => r.ShiftId == shift.Id && r.Resolution == ResolutionChannel.CashRefund)
            .SelectMany(r => r.Lines)
            .SumAsync(l => (decimal?)l.LineRefund, ct) ?? 0m;
        var cashIn = await db.CashMovements.AsNoTracking().Where(m => m.ShiftId == shift.Id && m.Type == CashMovementType.CashIn).SumAsync(m => (decimal?)m.Amount, ct) ?? 0m;
        var cashOut = await db.CashMovements.AsNoTracking().Where(m => m.ShiftId == shift.Id && m.Type == CashMovementType.CashOut).SumAsync(m => (decimal?)m.Amount, ct) ?? 0m;
        var expectedCash = shift.OpeningCash + cashSales - cashRefunds + cashIn - cashOut;

        return new ShiftReadingDto(shift.Id, payments.Count, cashSales + nonCashSales, cashSales,
            nonCashSales, cashRefunds, cashIn, cashOut, shift.OpeningCash, expectedCash, DateTime.UtcNow,
            // Taken on advance orders and not yet sales: in the drawer, but not on an invoice.
            payments.Where(p => p.DepositNo != null).Sum(p => p.Amount));
    }

    internal static Task<(Associate? Me, IResult? Error)> CounterStaff(AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        Authz.RequireAsync(db, user, ct, Perm.TillManage);

    static ShiftDto ToDto(Shift shift, string associateName) =>
        new(shift.Id, shift.BranchId, shift.AssociateId, associateName, shift.OpenedAt, shift.OpeningCash, shift.Status,
            shift.StationShiftId, shift.TillNumber, shift.TillLabel);
}

public sealed record OpenShiftRequest(decimal OpeningCash, int? TillNumber = null, string? TillLabel = null,
    IReadOnlyList<FuelEndpoints.MeterInput>? Meters = null);
public sealed record CashMovementRequest(string Type, decimal Amount, string Reason);
public sealed record CloseShiftRequest(decimal ActualCash, string? ClosingReason = null,
    IReadOnlyList<FuelEndpoints.MeterInput>? Meters = null);
public sealed record ZReadingRequest(string? ManualInvoiceFrom = null, string? ManualInvoiceTo = null, string? Remarks = null);

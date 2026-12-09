using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class DashboardEndpoints
{
    public static void MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dashboard", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.DashboardView);
            if (error is not null) return error;
            var branch = me!.BranchId;
            var now = DateTime.UtcNow;
            var (_, clock, start, end) = await ReportEndpoints.Period(db, null, null, ct);
            var sales = await ReportEndpoints.Sales(db, branch, start, end, ct);
            var branchName = await db.Branches.Where(b => b.Id == branch).Select(b => b.Name).SingleAsync(ct);

            var deliveries = db.FuelDeliveries.AsNoTracking().Where(d => d.BranchId == branch);
            var fuelByGrade = await deliveries.Where(d => d.DispensedAt >= start && d.DispensedAt < end)
                .GroupBy(d => d.GradeName)
                .Select(g => new { Grade = g.Key, Liters = g.Sum(d => d.Liters), Amount = g.Sum(d => d.Total) })
                .OrderBy(g => g.Grade).ToListAsync(ct);

            var pending = await deliveries.Where(d => d.OrderId == null)
                .GroupBy(_ => 1).Select(g => new { Count = g.Count(), Amount = g.Sum(d => d.Total) }).SingleOrDefaultAsync(ct);
            var activePumps = await db.FuelPositions.CountAsync(p => p.BranchId == branch && p.Active && p.Grade.Active, ct);
            var openTills = await db.Shifts.AsNoTracking().Where(s => s.BranchId == branch && s.Status == ShiftStatus.Open)
                .OrderByDescending(s => s.OpenedAt).Select(s => new { Cashier = s.Associate!.Name, s.OpenedAt }).FirstOrDefaultAsync(ct);
            var openTillCount = await db.Shifts.CountAsync(s => s.BranchId == branch && s.Status == ShiftStatus.Open, ct);
            var lastShift = await db.StationShifts.AsNoTracking().Where(s => s.BranchId == branch && s.Status == ShiftStatus.Closed)
                .OrderByDescending(s => s.ClosedAt).Select(s => new { s.Id, s.ClosedAt, s.ClosingReason }).FirstOrDefaultAsync(ct);
            var meterDifferences = lastShift is null ? 0 : await db.StationShiftNozzleMeters.CountAsync(m => m.StationShiftId == lastShift.Id && m.Closing != null
                && m.VarianceLiters != 0m, ct);
            var tanks = await db.FuelTanks.AsNoTracking().Where(t => t.BranchId == branch && t.Active).OrderBy(t => t.Code)
                .Select(t => new
                {
                    t.Id, t.Code, t.Name, Grade = t.Grade.Name, t.CapacityLiters,
                    BookLiters = db.FuelMovements.Where(m => m.TankId == t.Id).Sum(m => (decimal?)m.QuantityLiters) ?? 0m,
                    LastMeasurement = db.FuelTankMeasurements.Where(m => m.TankId == t.Id).OrderByDescending(m => m.MeasuredAt)
                        .Select(m => (decimal?)m.ObservedLiters).FirstOrDefault(),
                }).ToListAsync(ct);
            var businessDate = clock.DateOf(now);
            var zReadingDone = await db.ZReadings.AnyAsync(z => z.BranchId == branch && z.BusinessDate == businessDate, ct);

            return Results.Ok(new
            {
                Branch = branchName, At = now, Sales = sales.Sum(s => s.Total), Transactions = sales.Count,
                Liters = fuelByGrade.Sum(g => g.Liters), FuelByGrade = fuelByGrade,
                PendingCount = pending?.Count ?? 0, PendingAmount = pending?.Amount ?? 0m,
                ActivePumps = activePumps, OpenTill = openTills, OpenTillCount = openTillCount, LastShift = lastShift, MeterDifferences = meterDifferences,
                ZReadingDone = zReadingDone, Tanks = tanks,
            });
        });
    }
}

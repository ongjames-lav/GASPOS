using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>The associate's home screen: their own sales, counter queue and open quotes.</summary>
public static class DayEndpoints
{
    public static void MapDayEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/me/day", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } me || !int.TryParse(user.FindFirstValue("branchId"), out var branchId))
                return Results.Unauthorized();

            var now = DateTime.UtcNow;
            var clock = BusinessClock.For(await BusinessSettings.Load(db, ct));
            var day = clock.Day(now);
            var month = clock.Month(now);

            // A month-to-date figure always contains today, so one query serves both.
            var paid = await db.Orders
                .Where(o => o.AssociateId == me && o.Status == OrderStatus.Completed
                    && o.PaidAt >= month.StartUtc && o.PaidAt < month.EndUtc)
                .Select(o => new { o.PaidAt, o.Total })
                .ToListAsync(ct);
            var today = paid.Where(p => p.PaidAt >= day.StartUtc && p.PaidAt < day.EndUtc).ToList();

            var open = await db.Orders
                .Include(o => o.Lines).Include(o => o.Customer).Include(o => o.Associate)
                .Where(o => o.AssociateId == me
                    && (o.Status == OrderStatus.SentToCashier || (o.Status == OrderStatus.Quote && o.ValidUntil >= now)))
                .ToListAsync(ct);

            var unclaimed = await db.Wishlists
                .CountAsync(w => w.BranchId == branchId && w.ClaimedAt == null && w.ExpiresAt > now, ct);

            return Results.Ok(new MyDayDto(
                new MoneyCountDto(today.Sum(p => p.Total), today.Count),
                new MoneyCountDto(paid.Sum(p => p.Total), paid.Count),
                open.Where(o => o.Status == OrderStatus.SentToCashier)
                    .OrderBy(o => o.SentAt ?? o.CreatedAt).Select(Mappers.OrderSummary).ToList(),
                open.Where(o => o.Status == OrderStatus.Quote)
                    .OrderBy(o => o.ValidUntil).Select(Mappers.OrderSummary).ToList(),
                unclaimed));
        });
    }
}

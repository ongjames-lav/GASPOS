using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>The loyalty settings, and a customer's points: balance, history and a manager's adjustment.</summary>
public static class PointsEndpoints
{
    public sealed record LoyaltyDto(bool PointsEnabled, decimal SpendPerPoint, decimal PointValue);
    public sealed record PointsEntryDto(int Id, PointsKind Kind, int Points, string Note, string? OrderNumber, DateTime CreatedAt);
    public sealed record PointsDto(int Balance, IReadOnlyList<PointsEntryDto> Entries);
    public sealed record AdjustPointsRequest(int Points, string? Note, Guid? ClientRef);

    /// <summary>One way to pay as set up: Card, GCash and Maya (no id, no name) and the ones the business added (Method Other, with id and name).</summary>
    public sealed record TenderOptionDto(int? Id, TenderMethod Method, string? Name, bool Enabled, bool AskReference, bool AskBank, bool AskDate);

    static async Task<List<TenderOptionDto>> TendersAsync(AppDb db, CancellationToken ct)
    {
        var rows = await db.TenderSetups.AsNoTracking().ToListAsync(ct);
        var added = await db.OtherTenders.AsNoTracking().OrderBy(o => o.Id).ToListAsync(ct);
        return TenderSetup.Methods.Select(m => rows.SingleOrDefault(r => r.Method == m) ?? TenderSetup.Default(m))
            .Select(t => new TenderOptionDto(null, t.Method, null, t.Enabled, t.AskReference, t.AskBank, t.AskDate))
            .Concat(added.Select(o => new TenderOptionDto(o.Id, TenderMethod.Other, o.Name, o.Enabled, o.AskReference, o.AskBank, o.AskDate)))
            .ToList();
    }

    public static void MapPointsEndpoints(this IEndpointRouteBuilder app)
    {
        // Kept apart from the business settings, whose form sends every field it shows and would reset these.
        app.MapGet("/api/loyalty", async (AppDb db, CancellationToken ct) =>
        {
            var s = await BusinessSettings.Load(db, ct);
            return Results.Ok(new LoyaltyDto(s.PointsEnabled, s.SpendPerPoint, s.PointValue));
        });

        app.MapPut("/api/loyalty", async (LoyaltyDto req, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.SettingsManage) is { } deny) return deny;
            if (req.SpendPerPoint is <= 0m or >= 1e9m || req.PointValue is <= 0m or >= 1e9m)
                return Results.Problem("The spend per point and the value of a point must be more than 0.", statusCode: StatusCodes.Status400BadRequest);

            var s = await db.Settings.SingleAsync(x => x.Id == 1, ct);
            var old = new LoyaltyDto(s.PointsEnabled, s.SpendPerPoint, s.PointValue);
            s.PointsEnabled = req.PointsEnabled;
            s.SpendPerPoint = req.SpendPerPoint;
            s.PointValue = req.PointValue;
            AuditLog.Add(db, user, "LoyaltyUpdated", "Settings", "1", old, req);
            await db.SaveChangesAsync(ct);
            return Results.Ok(req);
        });

        // Card, GCash and Maya: whether the till offers each, and what it must record when one is used.
        app.MapGet("/api/tenders", async (AppDb db, CancellationToken ct) => Results.Ok(await TendersAsync(db, ct)));

        app.MapPut("/api/tenders", async (TenderOptionDto[] req, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.SettingsManage) is { } deny) return deny;
            var builtIn = req.Where(t => t.Method != TenderMethod.Other).ToList();
            var added = req.Where(t => t.Method == TenderMethod.Other).Select(t => t with { Name = t.Name?.Trim() }).ToList();
            if (builtIn.Any(t => !TenderSetup.Methods.Contains(t.Method)) || builtIn.DistinctBy(t => t.Method).Count() != builtIn.Count)
                return Results.Problem("Card, GCash and Maya are set up once each.", statusCode: StatusCodes.Status400BadRequest);
            if (added.Any(t => string.IsNullOrEmpty(t.Name) || t.Name.Length > 40))
                return Results.Problem("Each payment method needs a name of at most 40 characters.", statusCode: StatusCodes.Status400BadRequest);
            if (added.Select(t => t.Name!.ToUpperInvariant()).Distinct().Count() != added.Count
                || added.Any(t => Enum.GetNames<TenderMethod>().Any(n => n.Equals(t.Name, StringComparison.OrdinalIgnoreCase))))
                return Results.Problem("Each payment method needs its own name, not Cash, Card, GCash, Maya, Points or Other.", statusCode: StatusCodes.Status400BadRequest);

            var old = await TendersAsync(db, ct);
            var rows = await db.TenderSetups.ToListAsync(ct);
            foreach (var t in builtIn)
            {
                var row = rows.SingleOrDefault(r => r.Method == t.Method);
                if (row is null) db.TenderSetups.Add(row = new TenderSetup { Method = t.Method });
                (row.Enabled, row.AskReference, row.AskBank, row.AskDate) = (t.Enabled, t.AskReference, t.AskBank, t.AskDate);
            }

            // Past payments keep the name they were taken under, so a removed or renamed method changes nothing already recorded.
            var existing = await db.OtherTenders.ToListAsync(ct);
            db.OtherTenders.RemoveRange(existing.Where(e => added.All(t => t.Id != e.Id)));
            foreach (var t in added)
            {
                var row = existing.SingleOrDefault(e => e.Id == t.Id);
                if (row is null) db.OtherTenders.Add(row = new OtherTender());
                (row.Name, row.Enabled, row.AskReference, row.AskBank, row.AskDate) = (t.Name!, t.Enabled, t.AskReference, t.AskBank, t.AskDate);
            }
            AuditLog.Add(db, user, "TendersUpdated", "Settings", "1", old, req);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await TendersAsync(db, ct));
        });

        app.MapGet("/api/customers/{id:int}/points", async (int id, AppDb db, CancellationToken ct) =>
        {
            if (!await db.Customers.AnyAsync(c => c.Id == id, ct)) return Results.NotFound();
            var entries = await (
                    from e in db.PointsEntries.AsNoTracking()
                    where e.CustomerId == id
                    orderby e.Id descending
                    select new PointsEntryDto(e.Id, e.Kind, e.Points, e.Note,
                        db.Orders.Where(o => o.Id == e.OrderId).Select(o => o.ReceiptNumber ?? o.Number).FirstOrDefault(), e.CreatedAt))
                .Take(50).ToListAsync(ct);
            return Results.Ok(new PointsDto(await Points.BalanceAsync(db, id, ct), entries));
        });

        // A manager's correction (a goodwill gift, a mistake undone); the reason goes on the history and the audit trail.
        app.MapPost("/api/customers/{id:int}/points", async (int id, AdjustPointsRequest req, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.DiscountsAny) is { } deny) return deny;
            if (!await db.Customers.AnyAsync(c => c.Id == id, ct)) return Results.NotFound();
            if (req.ClientRef is { } replay && await db.PointsEntries.AnyAsync(e => e.ClientRef == replay, ct))
                return Results.Ok(new { balance = await Points.BalanceAsync(db, id, ct) });

            var note = req.Note?.Trim() ?? "";
            if (req.Points == 0 || Math.Abs(req.Points) > 1_000_000)
                return Results.Problem("Add or take away some points.", statusCode: StatusCodes.Status400BadRequest);
            if (note.Length is < 1 or > 200)
                return Results.Problem("Say why (up to 200 characters).", statusCode: StatusCodes.Status400BadRequest);
            if (await Points.BalanceAsync(db, id, ct) + req.Points < 0)
                return Results.Problem("That would leave the customer with fewer than 0 points.", statusCode: StatusCodes.Status400BadRequest);

            db.PointsEntries.Add(new PointsEntry
            {
                CustomerId = id, Kind = PointsKind.Adjust, Points = req.Points, Note = note, ClientRef = req.ClientRef,
                AssociateId = user.AssociateId(), CreatedAt = DateTime.UtcNow,
            });
            AuditLog.Add(db, user, "PointsAdjusted", "Customer", id.ToString(), null, new { req.Points, note });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { balance = await Points.BalanceAsync(db, id, ct) });
        });
    }
}

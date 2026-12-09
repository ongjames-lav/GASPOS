using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>Saving the branch's floor plan: the room size and its zones (areas, shelves, racks...) in one go.</summary>
public static class FloorPlanEndpoints
{
    public static readonly IReadOnlySet<string> Kinds = new HashSet<string> { "area", "shelf", "rack", "table", "counter", "wall" };

    /// <summary>The branch's plan as the screens read it; <paramref name="staff"/> false hides how many stock rows sit on each zone.</summary>
    internal static async Task<FloorPlanDto?> BuildAsync(AppDb db, int branchId, bool staff, CancellationToken ct)
    {
        var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == branchId, ct);
        if (branch is null) return null;

        var zones = await db.FloorZones.AsNoTracking().Where(z => z.BranchId == branchId).OrderBy(z => z.SortOrder).ThenBy(z => z.Id).ToListAsync(ct);
        var used = staff
            ? await db.Inventory.AsNoTracking().Where(i => i.BranchId == branchId && i.ZoneId != null)
                .GroupBy(i => i.ZoneId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct)
            : [];
        return new FloorPlanDto(branch.PlanWidth, branch.PlanHeight,
            zones.Select(z => new FloorZoneDto(z.Id, z.Name, z.X, z.Y, z.Width, z.Height, z.Kind, z.Rise, used.GetValueOrDefault(z.Id))).ToList());
    }

    public static void MapFloorPlanEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/floorplan", async (FloorPlanWrite req, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.FloorplanManage) is { } deny) return deny;
            static IResult Bad(string text) => Results.Problem(text, statusCode: StatusCodes.Status400BadRequest);

            var branchId = int.Parse(user.FindFirstValue("branchId")!);
            var branch = await db.Branches.SingleOrDefaultAsync(b => b.Id == branchId, ct);
            if (branch is null) return Results.NotFound();

            var incoming = req.Zones ?? [];
            if (req.Width is < 20 or > 2000 || req.Height is < 20 or > 2000) return Bad("The room must be between 20 and 2000 units each way.");
            if (incoming.Count > 200) return Bad("A plan holds up to 200 pieces.");
            foreach (var z in incoming)
            {
                var name = z.Name?.Trim() ?? "";
                if (name == "" || name.Length > 60) return Bad("Every piece needs a name (up to 60 characters).");
                if (z.Kind is null || !Kinds.Contains(z.Kind)) return Bad($"{name}: the kind must be area, shelf, rack, table, counter or wall.");
                if (z.Width < 1 || z.Height < 1) return Bad($"{name}: the size must be at least 1.");
                if (z.X < 0 || z.Y < 0 || z.X + z.Width > req.Width || z.Y + z.Height > req.Height) return Bad($"{name} is outside the room.");
                if (z.Rise is < 0 or > 1000) return Bad($"{name}: the height must be between 0 and 1000.");
            }
            if (incoming.GroupBy(z => z.Name!.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                return Results.Problem("Two pieces have the same name.", statusCode: StatusCodes.Status409Conflict);

            var existing = await db.FloorZones.Where(z => z.BranchId == branchId).ToListAsync(ct);
            var kept = incoming.Where(z => z.Id is not null).Select(z => z.Id!.Value).ToHashSet();
            if (kept.Any(id => existing.All(z => z.Id != id))) return Bad("A piece in the plan does not belong to this branch.");

            var removed = existing.Where(z => !kept.Contains(z.Id)).ToList();
            var holding = await db.Inventory.Where(i => i.BranchId == branchId && i.ZoneId != null && removed.Select(z => z.Id).Contains(i.ZoneId.Value))
                .GroupBy(i => i.ZoneId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            if (holding.Count > 0)
            {
                var first = removed.First(z => z.Id == holding[0].Key);
                return Results.Problem($"{first.Name} still holds {holding[0].Count} product{(holding[0].Count == 1 ? "" : "s")}; move them first.", statusCode: StatusCodes.Status409Conflict);
            }

            // shortcut: swapping two names in one save trips the unique index (answered 409), upgrade if people do that.
            var order = 0;
            foreach (var z in incoming)
            {
                var name = z.Name!.Trim();
                var zone = z.Id is { } id ? existing.Single(e => e.Id == id) : db.FloorZones.Add(new FloorZone { BranchId = branchId }).Entity;
                zone.Name = name; zone.Kind = z.Kind!; zone.X = z.X; zone.Y = z.Y; zone.Width = z.Width; zone.Height = z.Height;
                zone.Rise = z.Rise; zone.SortOrder = order++;
            }
            db.FloorZones.RemoveRange(removed);
            branch.PlanWidth = req.Width;
            branch.PlanHeight = req.Height;

            AuditLog.Add(db, user, "FloorPlanChanged", "Branch", branchId.ToString(), null, new { zones = incoming.Count, req.Width, req.Height });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Results.Problem("Two pieces have the same name.", statusCode: StatusCodes.Status409Conflict); }

            return Results.Ok(await BuildAsync(db, branchId, staff: true, ct));
        });
    }
}

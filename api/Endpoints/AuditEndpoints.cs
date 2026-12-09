using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class AuditEndpoints
{
    public static void MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/audit", async (
            string? entityType, string? action, int? page, int? pageSize, AppDb db,
            ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.AuditView) is { } deny) return deny;

            // A plain (non-nullable) int query parameter with no default in the lambda
            // signature is required by minimal-API binding and 500s the whole request
            // before this handler ever runs if the caller omits it — nullable + a fallback
            // here is what actually makes paging optional.
            var pageNumber = Math.Clamp(page ?? 1, 1, 100000);
            var pageSizeValue = Math.Clamp(pageSize ?? 50, 1, 200);

            var query = db.AuditEvents.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(e => e.EntityType == entityType);
            if (!string.IsNullOrWhiteSpace(action)) query = query.Where(e => e.Action == action);

            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(e => e.Id)
                .Skip((pageNumber - 1) * pageSizeValue).Take(pageSizeValue).ToListAsync(ct);

            // The log keeps the id only; the screen shows who it was.
            var actorIds = items.Where(e => e.ActorAssociateId != null).Select(e => e.ActorAssociateId!.Value).Distinct().ToList();
            var names = await db.Associates.AsNoTracking().Where(a => actorIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name, ct);
            var rows = items.Select(e => new
            {
                e.Id, e.ActorAssociateId,
                ActorName = e.ActorAssociateId is { } id && names.TryGetValue(id, out var name) ? name : null,
                e.CreatedAt, e.Action, e.EntityType, e.EntityId, e.OldValuesJson, e.NewValuesJson, e.Reason,
            });

            return Results.Ok(new { page = pageNumber, pageSize = pageSizeValue, items = rows, total });
        });
    }
}

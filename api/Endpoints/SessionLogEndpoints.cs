using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>Who is signed in now, for the admin: the list, and a live stream that says when it changed. Head office reads a business's own list with ?business=.</summary>
public static class SessionLogEndpoints
{
    public sealed record ActiveSessionDto(Guid Id, string Name, int BranchId, string BranchName, string Device, DateTime SignedInAt, DateTime LastSeenAt);

    public static void MapSessionLogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/sessions");

        group.MapGet("/active", async (string? business, AppDb hq, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(hq, user, ct, Perm.SessionsView) is { } deny) return deny;
            var (target, refused) = await Target.OpenAsync(hq, user, context, registry, business, ct);
            if (refused is not null) return refused;
            await using var scope = target;
            var db = target!.Db;

            var since = DateTime.UtcNow - Sessions.ActiveWindow;
            var rows = await db.UserSessions.AsNoTracking().Where(s => s.SignedOutAt == null && s.LastSeenAt > since).OrderBy(s => s.Name).ToListAsync(ct);
            var branches = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
            return Results.Ok(rows.Select(s => new ActiveSessionDto(s.Id, s.Name, s.BranchId, branches.GetValueOrDefault(s.BranchId, ""), s.DeviceId, s.SignedInAt, s.LastSeenAt)));
        });

        // Only a hint to read the list again; "last seen" changes are picked up by the page's own refresh.
        group.MapGet("/stream", async (string? business, AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, QueueSignals signals, HttpContext http, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.SessionsView) is { } deny) return deny;
            var key = Tenant.Current;
            if (!string.IsNullOrWhiteSpace(business))
            {
                if (!registry.Multi || !context.IsHq || await registry.FindAsync(business.Trim(), ct) is not { IsHq: false } tenant) return Results.NotFound();
                key = tenant.Code;
            }

            var subscription = signals.Subscribe(0, null, false, sessions: true, tenant: key);
            try
            {
                await QueueSignals.StreamAsync(http, subscription, ct);
            }
            finally
            {
                signals.Unsubscribe(subscription);
            }
            return Results.Empty;
        });
    }
}

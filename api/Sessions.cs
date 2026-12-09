using System.Security.Claims;
using System.Text.Json;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Endpoints; // AssociateId()
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>
/// Who is signed in. Signing in and signing out are written to the audit trail; an automatic sign-out (the idle lock) only closes the
/// row, and a tablet that simply goes away drops off the active list by itself.
/// </summary>
public static class Sessions
{
    /// <summary>The cookie claim that ties a request to its <see cref="UserSession"/> row.</summary>
    public const string Claim = "sid";

    /// <summary>A tablet pings about once a minute; unseen for longer than this and it is not counted as signed in.</summary>
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromMinutes(3);

    public static async Task<string> OpenAsync(AppDb db, QueueSignals signals, HttpContext http, Associate associate, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var device = Session.DeviceKey(http);
        if (device.Length > 64) device = device[..64];
        // The same person signing in again on the same device (the old screen locked or closed) replaces the old row.
        await db.UserSessions.Where(s => s.AssociateId == associate.Id && s.DeviceId == device && s.SignedOutAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SignedOutAt, now), ct);
        db.UserSessions.Add(new UserSession { Id = id, AssociateId = associate.Id, BranchId = associate.BranchId, Name = associate.Name, DeviceId = device, SignedInAt = now, LastSeenAt = now });
        db.AuditEvents.Add(new AuditEvent
        {
            ActorAssociateId = associate.Id,
            CreatedAt = now,
            Action = "SignedIn",
            EntityType = "Session",
            EntityId = id.ToString(),
            NewValuesJson = JsonSerializer.Serialize(new { branchId = associate.BranchId, device }),
        });
        await db.SaveChangesAsync(ct);
        signals.SessionsChanged();
        return id.ToString();
    }

    /// <summary>Closes the caller's session. <paramref name="audit"/> is false for the idle lock, which is not worth an audit line.</summary>
    public static async Task CloseAsync(AppDb db, QueueSignals signals, ClaimsPrincipal user, bool audit, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (!Guid.TryParse(user.FindFirstValue(Claim), out var id))
        {
            // A session from before sessions were tracked: still say that the person signed out.
            if (audit && user.AssociateId() is { } who)
            {
                db.AuditEvents.Add(new AuditEvent { ActorAssociateId = who, CreatedAt = now, Action = "SignedOut", EntityType = "Session" });
                await db.SaveChangesAsync(ct);
            }
            return;
        }

        var closed = await db.UserSessions.Where(s => s.Id == id && s.SignedOutAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SignedOutAt, now), ct);
        if (closed == 0) return;
        if (audit)
        {
            db.AuditEvents.Add(new AuditEvent { ActorAssociateId = user.AssociateId(), CreatedAt = now, Action = "SignedOut", EntityType = "Session", EntityId = id.ToString() });
            await db.SaveChangesAsync(ct);
        }
        signals.SessionsChanged();
    }

    public static async Task PingAsync(AppDb db, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(Claim), out var id)) return;
        var now = DateTime.UtcNow;
        await db.UserSessions.Where(s => s.Id == id && s.SignedOutAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastSeenAt, now), ct);
    }
}

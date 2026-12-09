using System.Security.Claims;
using System.Text.Json;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Endpoints; // AssociateId() extension lives here (AuthEndpoints.cs)

namespace IlawAtbp.Api.Security;

/// <summary>
/// Queues an audit row into the caller's own <see cref="AppDb"/>; it is saved by whatever
/// SaveChangesAsync the caller already makes, so it lands atomically with the write it
/// documents and never costs a separate round trip.
/// </summary>
public static class AuditLog
{
    public static void Add(
        AppDb db, ClaimsPrincipal user, string action, string entityType, string? entityId = null,
        object? oldValues = null, object? newValues = null, string? reason = null)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            ActorAssociateId = user.AssociateId(),
            CreatedAt = DateTime.UtcNow,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OldValuesJson = oldValues is null ? null : JsonSerializer.Serialize(oldValues),
            NewValuesJson = newValues is null ? null : JsonSerializer.Serialize(newValues),
            Reason = reason,
        });
    }
}

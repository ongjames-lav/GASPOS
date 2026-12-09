using System.Security.Claims;
using System.Text.Json;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Endpoints; // AssociateId()
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>
/// The books a head-office edit works on: this database (no business named), or at head office in multi mode the named
/// business's own database. Permissions are always checked against head office's own database and user; the business is
/// opened explicitly and never signed in to. Every change is written to the business's audit log as "Head office: name"
/// and to head office's own audit log under <c>EntityType@code</c>.
/// </summary>
public sealed class Target : IAsyncDisposable
{
    readonly AppDb hq;
    readonly ClaimsPrincipal user;
    readonly AppDb? owned;

    /// <summary>Where the data to read or change lives.</summary>
    public AppDb Db { get; }
    public string? Code { get; }
    public bool Remote => owned is not null;
    string Actor { get; }

    Target(AppDb hq, ClaimsPrincipal user, AppDb? owned, string? code, string actor)
    {
        this.hq = hq;
        this.user = user;
        this.owned = owned;
        Db = owned ?? hq;
        Code = code;
        Actor = actor;
    }

    public static async Task<(Target? Target, IResult? Refused)> OpenAsync(
        AppDb hq, ClaimsPrincipal user, TenantContext context, TenantRegistry registry, string? business, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(business)) return (new Target(hq, user, null, null, ""), null);
        if (!registry.Multi || !context.IsHq) return (null, Results.NotFound());
        if (await registry.FindAsync(business.Trim(), ct) is not { IsHq: false } tenant) return (null, Results.NotFound());
        try
        {
            await registry.EnsureReadyAsync(tenant, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (null, Results.Problem("That business could not be reached just now.", statusCode: StatusCodes.Status503ServiceUnavailable));
        }
        var id = user.AssociateId();
        var actor = await hq.Associates.Where(a => a.Id == id).Select(a => a.Name).FirstOrDefaultAsync(ct) ?? "head office";
        return (new Target(hq, user, registry.Open(tenant), tenant.Code, actor), null);
    }

    public void Audit(string action, string entityType, string? entityId, object? before, object? after, string? reason = null)
    {
        if (!Remote)
        {
            AuditLog.Add(Db, user, action, entityType, entityId, before, after, reason);
            return;
        }
        AuditLog.Add(hq, user, action, $"{entityType}@{Code}", entityId, before, after, reason);
        Db.AuditEvents.Add(new AuditEvent
        {
            // The head-office user is not an associate of the business, so no id; the name goes in the reason.
            CreatedAt = DateTime.UtcNow,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OldValuesJson = before is null ? null : JsonSerializer.Serialize(before),
            NewValuesJson = after is null ? null : JsonSerializer.Serialize(after),
            Reason = reason is null ? $"Head office: {Actor}" : $"Head office: {Actor}. {reason}",
        });
    }

    /// <summary>The business's change first, then head office's record of it.</summary>
    public async Task SaveAsync(CancellationToken ct)
    {
        await Db.SaveChangesAsync(ct);
        if (Remote) await hq.SaveChangesAsync(ct);
    }

    public ValueTask DisposeAsync() => owned?.DisposeAsync() ?? ValueTask.CompletedTask;
}

using System.Security.Claims;
using System.Text.RegularExpressions;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class LicenseEndpoints
{
    public static void MapLicenseEndpoints(this IEndpointRouteBuilder app)
    {
        var staff = app.MapGroup("/api/staff/licensing");
        staff.MapGet("/seats", async (AppDb db, ClaimsPrincipal user, Licenses licenses, CancellationToken ct) =>
        {
            if ((await StaffEndpoints.AdminStaff(db, user, ct)).Error is { } error) return error;
            return await SeatsAsync(db, licenses.BusinessKey(Tenant.Current), licenses, ct);
        });
        staff.MapPut("/{id:int}", async (int id, AssignmentRequest req, AppDb db, ClaimsPrincipal user, Licenses licenses, CancellationToken ct) =>
        {
            var (actor, error) = await StaffEndpoints.AdminStaff(db, user, ct);
            if (error is not null) return error;
            var employee = await db.Associates.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (employee is null) return Results.NotFound();
            if (employee.RoleId != req.RoleId)
            {
                if (actor!.Id == id) return Results.Forbid();
                var (_, currentError) = await RoleEndpoints.ResolveAssignableAsync(db, employee.RoleId, null, ct);
                if (currentError is not null) return currentError;
                var (_, nextError) = await RoleEndpoints.ResolveAssignableAsync(db, req.RoleId, null, ct);
                if (nextError is not null) return nextError;
            }
            AuditLog.Add(db, user, "StaffLicenseRequested", "Associate", id.ToString(), null, new { req.RoleId });
            return await AssignAsync(db, licenses.BusinessKey(Tenant.Current), employee, req, licenses, ct);
        });

        staff.MapGet("/settings", async (AppDb db, ClaimsPrincipal user, Licenses licenses, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.RolesManage) is { } deny) return deny;
            var settings = await Licenses.SettingsAsync(db, ct);
            return Results.Ok(new
            {
                settings?.ClientId, Enforce = settings?.Enforce ?? false, licenses.ConnectorConfigured,
            });
        });

        staff.MapPut("/settings", async (SettingsRequest req, AppDb db, ClaimsPrincipal user, Licenses licenses, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.RolesManage) is { } deny) return deny;
            if (!IsPortalId(req.ClientId)) return Results.BadRequest(new { title = "Enter the portal client document ID." });
            var business = licenses.BusinessKey(Tenant.Current);
            var settings = await db.LicenseSettings.SingleOrDefaultAsync(x => x.Id == 1, ct);
            if (settings is not null && settings.ClientId != req.ClientId)
                return Conflict("This station is already mapped to a portal client.");
            if (settings is null)
            {
                if (!licenses.ConnectorConfigured || await licenses.AvailableAsync(business, req.ClientId, ct) is null)
                    return Unavailable();
                settings = new LicenseSettings { ClientId = req.ClientId };
                db.LicenseSettings.Add(settings);
            }
            if (req.Enforce && !settings.Enforce)
            {
                var me = await db.Associates.FindAsync([user.AssociateId()!.Value], ct);
                var assignment = await db.StaffLicenses.FindAsync([me!.Id], ct);
                if (assignment is null || !await licenses.RefreshAsync(db, business, settings.ClientId, [assignment], ct)
                    || !assignment.Allows(me.RoleId, DateTimeOffset.UtcNow)
                    || assignment.VerifiedAt <= DateTimeOffset.UtcNow.AddMinutes(-5))
                    return Conflict("Verify your Gas POS administrator seat before enforcing licenses.");
            }
            settings.Enforce = req.Enforce;
            AuditLog.Add(db, user, "LicenseSettingsChanged", "Business", business, null, new { req.Enforce });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        var hq = app.MapGroup("/api/hq/tenants/{code}/licensing");
        hq.MapGet("", async (string code, AppDb db, TenantContext context, TenantRegistry registry,
            ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (target, error) = await OpenAsync(code, db, context, registry, user, ct);
            if (error is not null) return error;
            await using var business = target!;
            var settings = await Licenses.SettingsAsync(business.Db, ct);
            var first = business.Remote ? await FirstAdminAsync(business.Db, ct) : null;
            var assignment = first is null || settings is null ? null : await business.Db.StaffLicenses.AsNoTracking()
                .SingleOrDefaultAsync(x => x.AssociateId == first.Id, ct);
            return Results.Ok(new
            {
                settings?.ClientId, Enforce = settings?.Enforce ?? false,
                FirstAdmin = first is null ? null : new { first.Username, License = Licenses.View(assignment, first.RoleId) },
            });
        });
        hq.MapPut("", async (string code, SettingsRequest req, AppDb db, TenantContext context, TenantRegistry registry,
            ClaimsPrincipal user, Licenses licenses, CancellationToken ct) =>
        {
            var (target, error) = await OpenAsync(code, db, context, registry, user, ct);
            if (error is not null) return error;
            await using var business = target!;
            var settings = await business.Db.LicenseSettings.SingleOrDefaultAsync(x => x.Id == 1, ct);
            if (!IsPortalId(req.ClientId)) return Results.BadRequest(new { title = "Enter the portal client document ID." });
            if (settings is not null && settings.ClientId != req.ClientId)
                return Conflict("This business is already mapped to a portal client.");
            if (settings is null)
            {
                if (await licenses.AvailableAsync(code, req.ClientId, ct) is null) return Unavailable();
                settings = new LicenseSettings { ClientId = req.ClientId };
                business.Db.LicenseSettings.Add(settings);
            }
            if (req.Enforce && !settings.Enforce)
            {
                var required = business.Remote ? Perm.StaffManage : Perm.TenantsManage;
                var actorId = user.AssociateId();
                var admins = await business.Db.Associates.Where(a => a.IsActive && a.Branch!.IsActive
                        && (business.Remote || a.Id == actorId) && a.RoleDef!.Permissions.Any(p => p.Permission == required))
                    .Select(a => new { a.Id, a.RoleId }).ToListAsync(ct);
                var ids = admins.Select(a => a.Id).ToArray();
                var seats = await business.Db.StaffLicenses.Where(x => ids.Contains(x.AssociateId)).ToListAsync(ct);
                var eligible = seats.Where(x => x.OperationId == null && !x.ReleaseRequested && x.SeatId != null).ToArray();
                if (eligible.Length == 0 || !await licenses.RefreshAsync(business.Db, code, settings.ClientId, eligible, ct))
                    return Conflict("Verify a licensed administrator with the subscription portal before enforcing licenses.");
                var now = DateTimeOffset.UtcNow;
                if (!admins.Any(a => seats.Any(x => x.AssociateId == a.Id && x.Allows(a.RoleId, now) && x.VerifiedAt > now.AddMinutes(-5))))
                    return Conflict(business.Remote ? "Verify a licensed staff administrator before enforcing licenses."
                        : "Verify your own HQ license before enforcing licenses.");
            }
            settings.Enforce = req.Enforce;
            business.Audit("LicenseSettingsChanged", "Business", code, null, new { req.Enforce });
            await business.SaveAsync(ct);
            return Results.NoContent();
        });
        hq.MapGet("/seats", async (string code, AppDb db, TenantContext context, TenantRegistry registry,
            ClaimsPrincipal user, Licenses licenses, CancellationToken ct) =>
        {
            var (target, error) = await OpenAsync(code, db, context, registry, user, ct);
            if (error is not null) return error;
            await using var business = target!;
            return await SeatsAsync(business.Db, code, licenses, ct);
        });
        hq.MapPut("/first-admin", async (string code, FirstAdminRequest req, AppDb db, TenantContext context,
            TenantRegistry registry, ClaimsPrincipal user, Licenses licenses, CancellationToken ct) =>
        {
            var (target, error) = await OpenAsync(code, db, context, registry, user, ct);
            if (error is not null) return error;
            await using var business = target!;
            if (!business.Remote || await FirstAdminAsync(business.Db, ct) is not { } employee) return Results.NotFound();
            business.Audit("StaffLicenseRequested", "Associate", employee.Id.ToString(), null, new { employee.RoleId });
            var result = await AssignAsync(business.Db, code, employee, new(req.SeatId, employee.RoleId), licenses, ct);
            if (result is IStatusCodeHttpResult { StatusCode: 200 or 202 }) await db.SaveChangesAsync(ct);
            return result;
        });
    }

    static Task<Associate?> FirstAdminAsync(AppDb db, CancellationToken ct) => db.Associates
        .SingleOrDefaultAsync(a => a.EmployeeCode == "EMP-0001" && a.RoleDef!.SystemKey == "Admin", ct);

    static async Task<(Target? Target, IResult? Error)> OpenAsync(string code, AppDb db, TenantContext context,
        TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!registry.Multi || !context.IsHq) return (null, Results.NotFound());
        if (await Authz.DenyAsync(db, user, ct, Perm.TenantsManage) is { } error) return (null, error);
        return await Target.OpenAsync(db, user, context, registry, code == context.Code ? null : code, ct);
    }

    static async Task<IResult> SeatsAsync(AppDb db, string business, Licenses licenses, CancellationToken ct)
    {
        if (business == "" || await Licenses.SettingsAsync(db, ct) is not { } settings) return Results.NotFound();
        var available = await licenses.AvailableAsync(business, settings.ClientId, ct);
        return available is null ? Unavailable() : Results.Ok(available);
    }

    static async Task<IResult> AssignAsync(AppDb db, string business, Associate employee, AssignmentRequest request,
        Licenses licenses, CancellationToken ct)
    {
        if (business == "" || await Licenses.SettingsAsync(db, ct) is not { } settings) return Results.NotFound();
        if (!employee.IsActive) return Conflict("Reactivate this employee before assigning a license.");
        if (!IsPortalId(request.SeatId)) return Results.BadRequest(new { title = "Choose a license seat." });
        var row = await db.StaffLicenses.SingleOrDefaultAsync(x => x.AssociateId == employee.Id, ct);
        if (row?.OperationId is not null || row?.ReleaseRequested == true) return Conflict("A license change is already pending.");
        if (row?.SeatId == request.SeatId) return Conflict("Choose a different seat for this assignment.");
        if (await licenses.AvailableAsync(business, settings.ClientId, ct) is not { } available) return Unavailable();
        if (!available.Any(x => x.SeatId == request.SeatId)) return Conflict("This seat is no longer available.");

        if (row is null)
        {
            row = new StaffLicense { AssociateId = employee.Id };
            db.StaffLicenses.Add(row);
        }
        row.OperationId = Guid.NewGuid();
        row.NextSeatId = request.SeatId;
        row.NextRoleId = request.RoleId;
        row.AssignmentRejected = false;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict("The account or license changed. Reload and try again."); }

        try
        {
            if (await licenses.ApplyAsync(db, business, settings.ClientId, row, ct))
                return row.AssignmentRejected ? Conflict("The portal rejected this seat assignment. Choose an available seat.")
                    : Results.Ok(Licenses.View(row, employee.RoleId));
        }
        catch (DbUpdateConcurrencyException) { }
        return Results.Json(Licenses.View(row, employee.RoleId) with { Status = "Pending", Pending = true }, statusCode: 202);
    }

    static bool IsPortalId(string? value) => value is { Length: > 0 and <= 128 } && Regex.IsMatch(value, "\\A[A-Za-z0-9_-]+\\z");
    static IResult Conflict(string title) => Results.Problem(title, statusCode: 409);
    static IResult Unavailable() => Results.Problem("The subscription portal could not verify this business. Try again shortly.", statusCode: 503);

    public sealed record AssignmentRequest(string SeatId, int RoleId);
    public sealed record FirstAdminRequest(string SeatId);
    public sealed record SettingsRequest(string ClientId, bool Enforce);
}

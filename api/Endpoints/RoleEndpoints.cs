using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>Roles and what each may do: the built-in roles can be re-permissioned, and new ones created, renamed and deleted.</summary>
public static class RoleEndpoints
{
    static readonly PermissionDto[] StationPermissions =
    [
        new(Perm.RegisterUse, "Register and shifts", "Record fuel and take payment at the register", false),
        new(Perm.CounterUse, "Register and shifts", "Review transactions and void invoices", false),
        new(Perm.TillManage, "Register and shifts", "Open and close tills, record cash, and run X/Z readings", false),
        new(Perm.CustomersUse, "Register and shifts", "Manage customer details for invoices", false),
        new(Perm.ReturnsUse, "Register and shifts", "Request a return or refund", false),
        new(Perm.ReturnsApprove, "Register and shifts", "Approve returns and refunds with a PIN", false),
        new(Perm.DashboardView, "Station reporting", "View station sales, dispensed fuel, and shift status", false),
        new(Perm.AuditView, "Station reporting", "View BIR reports, fuel reconciliation, and the audit trail", false),
        new(Perm.ProductsManage, "Station setup", "Maintain fuel grades, pumps, units, and shop products", false),
        new(Perm.SettingsManage, "Station setup", "Maintain the business, invoice setup, tenders, modules, and typography", false),
        new(Perm.BranchesManage, "Station setup", "Maintain stations and sign-in locations", false),
        new(Perm.InvoiceBranchManage, "Station setup", "Maintain terminal invoice details and invoice numbering", false),
        new(Perm.StaffManage, "People and access", "Manage station users and reset passwords and PINs", false),
        new(Perm.RolesManage, "People and access", "Manage station roles and employee licensing", false),
        new(Perm.SessionsView, "People and access", "View active sign-in sessions", false),
        new(Perm.LoginAnywhere, "People and access", "Allow sign-in outside the station's configured area", false),
    ];
    public static void MapRoleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/roles");

        // The staff screen needs the list to offer a role, so staff managers may read it too.
        group.MapGet("", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.RolesManage, Perm.StaffManage) is { } deny) return deny;
            return Results.Ok(await ListAsync(db, ct));
        });

        group.MapPost("", async (RoleRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.RolesManage) is { } deny) return deny;

            var name = req.Name?.Trim() ?? "";
            if (NameProblem(name) is { } nameProblem) return Results.Problem(nameProblem, statusCode: StatusCodes.Status400BadRequest);
            if (await db.Roles.AnyAsync(r => r.Name == name, ct))
                return Results.Problem("A role with that name already exists.", statusCode: StatusCodes.Status409Conflict);

            // Start from another role's permissions, or from nothing.
            var start = req.CopyFromRoleId is { } from
                ? await Authz.OfRoleAsync(db, from, ct)
                : [];
            var role = new RoleDef { Name = name, Sort = 100 };
            foreach (var key in start) role.Permissions.Add(new RolePermission { Permission = key });
            db.Roles.Add(role);
            await db.SaveChangesAsync(ct);

            AuditLog.Add(db, user, "RoleCreated", "Role", role.Id.ToString(), null, new { name, permissions = start });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/roles/{role.Id}", (await ListAsync(db, ct)).Roles.Single(r => r.Id == role.Id));
        });

        group.MapPut("/{id:int}", async (int id, RoleRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.RolesManage) is { } deny) return deny;

            var role = await db.Roles.Include(r => r.Permissions).SingleOrDefaultAsync(r => r.Id == id, ct);
            if (role is null) return Results.NotFound();
            var system = Perm.SystemRoles.FirstOrDefault(s => s.Key == role.SystemKey);
            if (role.SystemKey == "SuperAdmin")
                return Results.Problem("The super admin role cannot be changed.", statusCode: StatusCodes.Status400BadRequest);

            var oldName = role.Name;
            var oldPermissions = role.Permissions.Select(p => p.Permission).Order().ToList();

            // A built-in role keeps its name; a custom one may be renamed.
            if (system is null && req.Name is not null && req.Name.Trim() != role.Name)
            {
                var name = req.Name.Trim();
                if (NameProblem(name) is { } nameProblem) return Results.Problem(nameProblem, statusCode: StatusCodes.Status400BadRequest);
                if (await db.Roles.AnyAsync(r => r.Name == name && r.Id != id, ct))
                    return Results.Problem("A role with that name already exists.", statusCode: StatusCodes.Status409Conflict);
                role.Name = name;
            }

            if (req.Permissions is { } wanted)
            {
                var keys = wanted.Distinct().ToList();
                if (keys.FirstOrDefault(k => !Perm.Keys.Contains(k)) is { } unknown)
                    return Results.Problem($"Unknown permission '{unknown}'.", statusCode: StatusCodes.Status400BadRequest);
                if (system is not null && system.Locked.FirstOrDefault(k => !keys.Contains(k)) is { } locked)
                    return Results.Problem(
                        $"\"{Perm.All.First(d => d.Key == locked).Label}\" cannot be taken away from {role.Name}.",
                        statusCode: StatusCodes.Status400BadRequest);

                db.RolePermissions.RemoveRange(role.Permissions.Where(p => !keys.Contains(p.Permission)));
                foreach (var key in keys.Where(k => role.Permissions.All(p => p.Permission != k)))
                    role.Permissions.Add(new RolePermission { Permission = key });
            }

            AuditLog.Add(db, user, "RoleUpdated", "Role", id.ToString(),
                new { name = oldName, permissions = oldPermissions },
                new { name = role.Name, permissions = (req.Permissions ?? oldPermissions).Distinct().Order().ToList() });
            await db.SaveChangesAsync(ct);

            return Results.Ok((await ListAsync(db, ct)).Roles.Single(r => r.Id == id));
        });

        group.MapDelete("/{id:int}", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.RolesManage) is { } deny) return deny;

            var role = await db.Roles.SingleOrDefaultAsync(r => r.Id == id, ct);
            if (role is null) return Results.NotFound();
            if (role.SystemKey is not null)
                return Results.Problem("A built-in role cannot be deleted.", statusCode: StatusCodes.Status400BadRequest);
            var staff = await db.Associates.CountAsync(a => a.RoleId == id, ct);
            if (staff > 0)
                return Results.Problem($"{staff} staff have this role. Give them another role first.", statusCode: StatusCodes.Status409Conflict);
            if (await db.StaffLicenses.AnyAsync(x => x.NextRoleId == id, ct))
                return Results.Problem("A pending license assignment uses this role.", statusCode: StatusCodes.Status409Conflict);

            db.Roles.Remove(role);
            AuditLog.Add(db, user, "RoleDeleted", "Role", id.ToString(), new { role.Name }, null);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    static string? NameProblem(string name) =>
        name.Length is < 2 or > 40 ? "A role name is 2-40 characters." : null;

    internal static async Task<RolesDto> ListAsync(AppDb db, CancellationToken ct)
    {
        var roles = await db.Roles.AsNoTracking().Include(r => r.Permissions).OrderBy(r => r.Sort).ThenBy(r => r.Name).ToListAsync(ct);
        var counts = await db.Associates.AsNoTracking().GroupBy(a => a.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.RoleId, x => x.Count, ct);

        return new RolesDto(
            StationPermissions.ToList(),
            roles.Select(r => new RoleDto(
                r.Id, r.Name, r.SystemKey is not null,
                Perm.SystemRoles.FirstOrDefault(s => s.Key == r.SystemKey)?.Locked ?? [],
                r.Permissions.Select(p => p.Permission).Order().ToList(),
                counts.GetValueOrDefault(r.Id))).ToList());
    }

    /// <summary>The role a staff request names, by id or by name; an error when it is unknown or not one to hand out here.</summary>
    internal static async Task<(RoleDef? Role, IResult? Error)> ResolveAssignableAsync(
        AppDb db, int? roleId, string? roleName, CancellationToken ct)
    {
        var role = roleId is { } id
            ? await db.Roles.Include(r => r.Permissions).SingleOrDefaultAsync(r => r.Id == id, ct)
            : !string.IsNullOrWhiteSpace(roleName)
                ? await db.Roles.Include(r => r.Permissions).SingleOrDefaultAsync(r => r.Name == roleName.Trim(), ct)
                : null;
        if (role is null)
            return (null, Results.Problem("Choose a role.", statusCode: StatusCodes.Status400BadRequest));

        // A role that can manage staff or roles is an administrator: those are not handed out from the staff screen.
        if (role.SystemKey == "SuperAdmin" || role.Permissions.Any(p => p.Permission is Perm.StaffManage or Perm.RolesManage))
            return (null, Results.Problem("That role cannot be given from here.", statusCode: StatusCodes.Status400BadRequest));
        return (role, null);
    }
}

public sealed record RoleRequest(string? Name, IReadOnlyList<string>? Permissions = null, int? CopyFromRoleId = null);
public sealed record PermissionDto(string Key, string Section, string Label, bool PageOnly);
public sealed record RoleDto(int Id, string Name, bool IsSystem, IReadOnlyList<string> Locked, IReadOnlyList<string> Permissions, int StaffCount);
public sealed record RolesDto(IReadOnlyList<PermissionDto> Permissions, IReadOnlyList<RoleDto> Roles);

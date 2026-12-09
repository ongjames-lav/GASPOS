using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// HQ-level staff management: an Admin can list, create, edit, reset the PIN for, and
/// deactivate/reactivate an Associate at any branch. Admin/SuperAdmin accounts are never
/// created or promoted to here — that is a manual seed, same as every other role today.
/// </summary>
public static class StaffEndpoints
{
    public static void MapStaffEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/staff");

        group.MapGet("", async (int? branchId, string? role, bool? active, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await AdminStaff(db, user, ct);
            if (error is not null) return error;

            var query = db.Associates.AsNoTracking().Include(a => a.Branch).Include(a => a.RoleDef).AsQueryable();
            if (branchId is { } b) query = query.Where(a => a.BranchId == b);
            if (!string.IsNullOrWhiteSpace(role))
                query = query.Where(a => a.RoleDef!.Name == role);
            if (active is { } act) query = query.Where(a => a.IsActive == act);

            var items = await query.OrderBy(a => a.Branch!.Name).ThenBy(a => a.Name).ToListAsync(ct);
            if (await Licenses.SettingsAsync(db, ct) is null)
                return Results.Ok(items.Select(Mappers.Staff));
            var assignments = await db.StaffLicenses.AsNoTracking().ToDictionaryAsync(x => x.AssociateId, ct);
            return Results.Ok(items.Select(a => Mappers.Staff(a) with { License = Licenses.View(assignments.GetValueOrDefault(a.Id), a.RoleId) }));
        });

        group.MapPost("", async (CreateStaffRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await AdminStaff(db, user, ct);
            if (error is not null) return error;
            if (string.IsNullOrWhiteSpace(req.Name))
                return Results.Problem("Name is required.", statusCode: StatusCodes.Status400BadRequest);
            var (role, roleError) = await RoleEndpoints.ResolveAssignableAsync(db, req.RoleId, req.Role, ct);
            if (roleError is not null) return roleError;
            if (!await db.Branches.AnyAsync(b => b.Id == req.BranchId, ct))
                return Results.Problem("Unknown branch.", statusCode: StatusCodes.Status400BadRequest);
            if (string.IsNullOrWhiteSpace(req.Pin) || req.Pin.Length != 4 || !req.Pin.All(char.IsAsciiDigit))
                return Results.Problem("Enter a 4-digit PIN.", statusCode: StatusCodes.Status400BadRequest);
            if (await PinCollidesAsync(db, req.BranchId, req.Pin, null, ct))
                return Results.Problem("That PIN is already in use at this branch.", statusCode: StatusCodes.Status409Conflict);
            if (Passwords.UsernameProblem(req.Username) is { } usernameProblem)
                return Results.Problem(usernameProblem, statusCode: StatusCodes.Status400BadRequest);
            if (Passwords.PasswordProblem(req.Password) is { } passwordProblem)
                return Results.Problem(passwordProblem, statusCode: StatusCodes.Status400BadRequest);
            var username = Passwords.NormaliseUsername(req.Username);
            if (await db.Associates.AnyAsync(a => a.Username == username, ct))
                return Results.Problem("That username is taken.", statusCode: StatusCodes.Status409Conflict);

            // Older business seeds created EMP-0001 without initializing the employee counter.
            string employeeCode;
            do
            {
                employeeCode = $"EMP-{await db.NextValueAsync("employee", ct):D4}";
            } while (await db.Associates.AnyAsync(a => a.EmployeeCode == employeeCode, ct));

            var (hash, salt) = PinHasher.Create(req.Pin);
            var associate = new Associate
            {
                EmployeeCode = employeeCode,
                Username = username,
                Name = req.Name.Trim(),
                PinHash = hash,
                PinSalt = salt,
                Role = Enum.TryParse<AssociateRole>(role!.SystemKey, out var legacy) ? legacy : AssociateRole.Associate,
                RoleId = role.Id,
                BranchId = req.BranchId,
                IsActive = true,
            };
            Passwords.Set(associate, req.Password!);
            db.Associates.Add(associate);
            AuditLog.Add(db, user, "StaffCreated", "Associate", null, null,
                new { associate.EmployeeCode, associate.Username, associate.Name, Role = role.Name, associate.BranchId });
            await db.SaveChangesAsync(ct);

            var withBranch = await db.Associates.AsNoTracking().Include(a => a.Branch).Include(a => a.RoleDef).SingleAsync(a => a.Id == associate.Id, ct);
            var staff = Mappers.Staff(withBranch);
            if (await Licenses.SettingsAsync(db, ct) is not null)
                staff = staff with { License = Licenses.View(null, staff.RoleId) };
            return Results.Created($"/api/staff/{associate.Id}", staff);
        });

        group.MapPut("/{id:int}", async (int id, UpdateStaffRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await AdminStaff(db, user, ct);
            if (error is not null) return error;
            if (id == me!.Id)
                return Results.Problem("You cannot edit your own account here.", statusCode: StatusCodes.Status400BadRequest);

            var target = await db.Associates.SingleOrDefaultAsync(a => a.Id == id, ct);
            if (target is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Name))
                return Results.Problem("Name is required.", statusCode: StatusCodes.Status400BadRequest);
            var (role, roleError) = await RoleEndpoints.ResolveAssignableAsync(db, req.RoleId, req.Role, ct);
            if (roleError is not null) return roleError;
            if (role!.Id != target.RoleId && await Licenses.SettingsAsync(db, ct) is not null)
                return Results.Problem("Assign a replacement license seat to change this account's role.", statusCode: 409);
            if (!await db.Branches.AnyAsync(b => b.Id == req.BranchId, ct))
                return Results.Problem("Unknown branch.", statusCode: StatusCodes.Status400BadRequest);

            var newUsername = string.IsNullOrWhiteSpace(req.Username) ? target.Username : Passwords.NormaliseUsername(req.Username);
            if (newUsername != target.Username)
            {
                if (Passwords.UsernameProblem(newUsername) is { } usernameProblem)
                    return Results.Problem(usernameProblem, statusCode: StatusCodes.Status400BadRequest);
                if (await db.Associates.AnyAsync(a => a.Username == newUsername && a.Id != id, ct))
                    return Results.Problem("That username is taken.", statusCode: StatusCodes.Status409Conflict);
            }

            var oldRole = (await db.Roles.AsNoTracking().SingleAsync(r => r.Id == target.RoleId, ct)).Name;
            var old = new { target.Name, target.Username, Role = oldRole, target.BranchId };
            target.Name = req.Name.Trim();
            target.Username = newUsername;
            target.Role = Enum.TryParse<AssociateRole>(role!.SystemKey, out var legacyRole) ? legacyRole : AssociateRole.Associate;
            target.RoleId = role.Id;
            target.BranchId = req.BranchId;
            AuditLog.Add(db, user, "StaffUpdated", "Associate", id.ToString(), old, new { target.Name, target.Username, Role = role.Name, target.BranchId });
            await db.SaveChangesAsync(ct);

            var withBranch = await db.Associates.AsNoTracking().Include(a => a.Branch).Include(a => a.RoleDef).SingleAsync(a => a.Id == id, ct);
            return Results.Ok(Mappers.Staff(withBranch));
        });

        group.MapPost("/{id:int}/reset-pin", async (int id, ResetPinRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await AdminStaff(db, user, ct);
            if (error is not null) return error;

            var target = await db.Associates.SingleOrDefaultAsync(a => a.Id == id, ct);
            if (target is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Pin) || req.Pin.Length != 4 || !req.Pin.All(char.IsAsciiDigit))
                return Results.Problem("Enter a 4-digit PIN.", statusCode: StatusCodes.Status400BadRequest);
            if (await PinCollidesAsync(db, target.BranchId, req.Pin, target.Id, ct))
                return Results.Problem("That PIN is already in use at this branch.", statusCode: StatusCodes.Status409Conflict);

            var (hash, salt) = PinHasher.Create(req.Pin);
            target.PinHash = hash;
            target.PinSalt = salt;
            AuditLog.Add(db, user, "PinReset", "Associate", id.ToString(), null, null);
            await db.SaveChangesAsync(ct);

            return Results.NoContent();
        });

        // The person is not told the new password by the system: the admin hands it over, and the
        // person changes it from their account menu.
        group.MapPost("/{id:int}/reset-password", async (int id, ResetPasswordRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await AdminStaff(db, user, ct);
            if (error is not null) return error;

            var target = await db.Associates.SingleOrDefaultAsync(a => a.Id == id, ct);
            if (target is null) return Results.NotFound();
            if (Passwords.PasswordProblem(req.Password) is { } problem)
                return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);

            Passwords.Set(target, req.Password!);
            AuditLog.Add(db, user, "PasswordReset", "Associate", id.ToString(), null, null);
            await db.SaveChangesAsync(ct);

            return Results.NoContent();
        });

        group.MapPost("/{id:int}/deactivate", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await AdminStaff(db, user, ct);
            if (error is not null) return error;
            if (id == me!.Id)
                return Results.Problem("You cannot deactivate your own account.", statusCode: StatusCodes.Status400BadRequest);

            var target = await db.Associates.SingleOrDefaultAsync(a => a.Id == id, ct);
            if (target is null) return Results.NotFound();

            target.IsActive = false;
            if (await Licenses.SettingsAsync(db, ct) is not null)
            {
                var license = await db.StaffLicenses.SingleOrDefaultAsync(x => x.AssociateId == id, ct);
                if (license is null)
                    db.StaffLicenses.Add(new StaffLicense { AssociateId = id });
                else
                {
                    license.ReleaseRequested = license.SeatId is not null || license.OperationId is not null;
                    license.Active = false;
                    db.Entry(license).Property(x => x.ReleaseRequested).IsModified = true;
                }
            }
            AuditLog.Add(db, user, "StaffDeactivated", "Associate", id.ToString(), null, null);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Results.Problem("The account's license changed. Reload and try again.", statusCode: 409); }

            return Results.NoContent();
        });

        group.MapPost("/{id:int}/reactivate", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await AdminStaff(db, user, ct);
            if (error is not null) return error;

            var target = await db.Associates.SingleOrDefaultAsync(a => a.Id == id, ct);
            if (target is null) return Results.NotFound();

            target.IsActive = true;
            AuditLog.Add(db, user, "StaffReactivated", "Associate", id.ToString(), null, null);
            await db.SaveChangesAsync(ct);

            return Results.NoContent();
        });
    }

    /// <summary>The signed-in associate, if their role may manage staff.</summary>
    internal static Task<(Associate? Me, IResult? Error)> AdminStaff(AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        Authz.RequireAsync(db, user, ct, Perm.StaffManage);

    /// <summary>Hashes are salted, so the only way to check a collision is to verify against
    /// every other active associate at the branch — the same approach login already uses.</summary>
    internal static async Task<bool> PinCollidesAsync(AppDb db, int branchId, string pin, int? excludeAssociateId, CancellationToken ct)
    {
        var others = await db.Associates.AsNoTracking()
            .Where(a => a.BranchId == branchId && a.IsActive && a.Id != (excludeAssociateId ?? -1))
            .ToListAsync(ct);
        return others.Any(a => PinHasher.Verify(pin, a.PinHash, a.PinSalt));
    }
}

public sealed record CreateStaffRequest(string Name, string? Role, int BranchId, string Pin, string? Username, string? Password, int? RoleId = null);
public sealed record UpdateStaffRequest(string Name, string? Role, int BranchId, string? Username = null, int? RoleId = null);
public sealed record ResetPasswordRequest(string? Password);
public sealed record ResetPinRequest(string Pin);

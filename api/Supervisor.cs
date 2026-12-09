using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>A supervisor's PIN at the counter, checked the way a return approval is: this branch only, locked out after repeated misses.</summary>
public static class Supervisor
{
    /// <summary>The supervisor whose PIN this is (anyone at the branch who may approve returns), or the answer to send back.</summary>
    public static async Task<(Associate? Approver, IResult? Error)> ApproveAsync(
        AppDb db, HttpContext http, PinAttempts attempts, int branchId, string? pin, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pin))
            return (null, Results.Problem("A supervisor PIN is required.", statusCode: StatusCodes.Status400BadRequest));

        var device = Session.DeviceKey(http);
        var now = DateTime.UtcNow;
        if (attempts.LockedFor(branchId, device, now) is { } lockedFor)
            return (null, Results.Json(new
            {
                title = "Too many incorrect attempts.",
                message = $"Try again in {Math.Ceiling(lockedFor.TotalSeconds)} seconds.",
                attemptsRemaining = 0,
                retryAfterSeconds = (int)Math.Ceiling(lockedFor.TotalSeconds),
            }, statusCode: StatusCodes.Status429TooManyRequests));

        var approvers = await db.Associates
            .Where(a => a.BranchId == branchId && a.IsActive && a.RoleDef!.Permissions.Any(p => p.Permission == Perm.ReturnsApprove))
            .ToListAsync(ct);
        var approver = approvers.FirstOrDefault(a => PinHasher.Verify(pin, a.PinHash, a.PinSalt));
        if (approver is null)
        {
            attempts.RegisterFailure(branchId, device, now);
            return (null, Results.Json(new { title = "Supervisor PIN rejected." }, statusCode: StatusCodes.Status403Forbidden));
        }

        attempts.Reset(branchId, device);
        if (!await Licenses.AllowsAsync(db, approver.Id, ct)) return (null, Licenses.Denied());
        return (approver, null);
    }
}

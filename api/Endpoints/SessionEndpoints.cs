using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class SessionEndpoints
{
    public static void MapSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/session");

        // Staff only (fallback policy): re-issues the same associate's cookie as client mode.
        group.MapPost("/client-mode", async (ClaimsPrincipal user, HttpContext http, AppDb db, CancellationToken ct) =>
        {
            // The showroom is a module: a shop without it has no client mode at all.
            if (!(await BusinessSettings.Load(db, ct)).ShowroomEnabled)
                return Results.NotFound();
            if (user.AssociateId() is not { } id)
                return Results.Unauthorized();
            if (await Authz.DenyAsync(db, user, ct, Perm.ShowroomUse) is { } deny)
                return deny;

            var associate = await db.Associates.SingleOrDefaultAsync(a => a.Id == id, ct);
            if (associate is null)
                return Results.Unauthorized();

            await Session.SignInAsync(http, associate, Session.Client, user.FindFirstValue(Sessions.Claim));
            return Results.NoContent();
        });

        group.MapPost("/staff-mode", async (
            StaffModeRequest req,
            ClaimsPrincipal user,
            AppDb db,
            HttpContext http,
            PinAttempts attempts,
            QueueSignals signals,
            CancellationToken ct) =>
        {
            if (!int.TryParse(user.FindFirstValue("branchId"), out var branchId))
                return Results.Unauthorized();

            var device = Session.DeviceKey(http);
            var now = DateTime.UtcNow;

            if (attempts.LockedFor(branchId, device, now) is { } lockedFor)
            {
                return Results.Json(new
                {
                    title = "Too many incorrect attempts.",
                    message = $"Try again in {Math.Ceiling(lockedFor.TotalSeconds)} seconds.",
                    attemptsRemaining = 0,
                    retryAfterSeconds = (int)Math.Ceiling(lockedFor.TotalSeconds),
                }, statusCode: StatusCodes.Status429TooManyRequests);
            }

            if (string.IsNullOrWhiteSpace(req.Pin) || req.Pin.Length != 4 || !req.Pin.All(char.IsAsciiDigit))
                return Results.Problem("Enter a 4-digit PIN.", statusCode: StatusCodes.Status400BadRequest);

            var candidates = await db.Associates.Include(a => a.Branch)
                .Where(a => a.BranchId == branchId && a.IsActive)
                .ToListAsync(ct);
            var associate = candidates.FirstOrDefault(a => PinHasher.Verify(req.Pin, a.PinHash, a.PinSalt));

            if (associate is null)
            {
                var outcome = attempts.RegisterFailure(branchId, device, now);
                return Results.Json(new
                {
                    title = "Incorrect PIN.",
                    message = outcome.LockedFor is { } l
                        ? $"Terminal locked for {Math.Ceiling(l.TotalSeconds)} seconds."
                        : $"Try again ({outcome.Remaining} attempts remaining)",
                    attemptsRemaining = outcome.Remaining,
                    retryAfterSeconds = outcome.LockedFor is { } s ? (int)Math.Ceiling(s.TotalSeconds) : (int?)null,
                }, statusCode: StatusCodes.Status401Unauthorized);
            }

            attempts.Reset(branchId, device);
            if (!await Licenses.AllowsAsync(db, associate.Id, ct)) return Licenses.Denied();
            // The tablet goes back to staff in the hands of whoever's PIN it was: another person starts their own session.
            var sid = user.FindFirstValue(Sessions.Claim);
            if (sid is null || associate.Id != user.AssociateId())
            {
                await Sessions.CloseAsync(db, signals, user, audit: true, ct);
                sid = await Sessions.OpenAsync(db, signals, http, associate, ct);
            }
            await Session.SignInAsync(http, associate, Session.Staff, sid);
            return Results.Ok(await Mappers.AssociateAsync(db, associate, Session.Staff, ct));
        })
        .RequireAuthorization(Session.ShowroomPolicy)
        .RequireRateLimiting("pin-login");
    }
}

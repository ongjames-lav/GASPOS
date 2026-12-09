using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

public static class AuthEndpoints
{
    /// <summary>"420 m" under a kilometre, "1.3 km" beyond, so the message stays short.</summary>
    static string RoundDistance(double metres) => metres < 1000 ? $"{Math.Round(metres / 10) * 10:0} m" : $"{metres / 1000:0.0} km";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", async (
            LoginRequest req,
            AppDb db,
            HttpContext http,
            PinAttempts attempts,
            QueueSignals signals,
            ILoggerFactory logs,
            CancellationToken ct) =>
        {
            var log = logs.CreateLogger("IlawAtbp.Auth");
            var now = DateTime.UtcNow;
            var device = Session.DeviceKey(http);

            var username = Passwords.NormaliseUsername(req.Username);
            if (username == "" || string.IsNullOrEmpty(req.Password))
                return Results.Problem("Enter your username and password.", statusCode: StatusCodes.Status400BadRequest);

            var associate = await db.Associates.Include(a => a.Branch)
                .SingleOrDefaultAsync(a => a.Username == username && a.IsActive && a.Branch!.IsActive, ct);

            // Failures are counted per device and per branch; a username nobody has counts under branch 0.
            var branchId = associate?.BranchId ?? 0;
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

            var verified = associate is not null && Passwords.Verify(associate, req.Password);
            if (associate is null) Passwords.SpendTheSameTime(req.Password);

            if (!verified)
            {
                var outcome = attempts.RegisterFailure(branchId, device, now);
                log.LogInformation("Failed sign-in for {Username}; {Remaining} attempts left", username, outcome.Remaining);

                // The same answer whether the username exists or not.
                return Results.Json(new
                {
                    title = "Incorrect username or password.",
                    message = outcome.LockedFor is { } l
                        ? $"Terminal locked for {Math.Ceiling(l.TotalSeconds)} seconds."
                        : $"Try again ({outcome.Remaining} attempts remaining)",
                    attemptsRemaining = outcome.Remaining,
                    retryAfterSeconds = outcome.LockedFor is { } s ? (int)Math.Ceiling(s.TotalSeconds) : (int?)null,
                }, statusCode: StatusCodes.Status401Unauthorized);
            }

            attempts.Reset(branchId, device);

            // The branch's sign-in area: only after the password is right, so nobody can learn which accounts are fenced.
            if (associate!.Branch is { GeoEnabled: true, GeoLat: { } fenceLat, GeoLng: { } fenceLng } fence
                && !await Authz.HasAnyAsync(db, associate.RoleId, [Perm.LoginAnywhere], ct))
            {
                var here = req.Latitude is { } la && req.Longitude is { } lo && Geo.Valid(la, lo) ? (la, lo) : ((double, double)?)null;
                var away = here is { } p ? Geo.DistanceM(p.Item1, p.Item2, fenceLat, fenceLng) : (double?)null;
                if (here is null || away > fence.GeoRadiusM)
                {
                    db.AuditEvents.Add(new AuditEvent
                    {
                        ActorAssociateId = associate.Id, CreatedAt = now, Action = "SignInBlockedLocation", EntityType = "Session",
                        NewValuesJson = System.Text.Json.JsonSerializer.Serialize(new { branchId = fence.Id, located = here is not null, distanceM = away is { } d ? Math.Round(d) : (double?)null, accuracyM = req.AccuracyM, device }),
                    });
                    await db.SaveChangesAsync(ct);
                    log.LogInformation("{Associate} was refused a sign-in outside the area of branch {Branch}", associate.Name, fence.Code);
                    return Results.Json(here is null
                        ? new { title = "Location needed.", message = "Allow location for this site to sign in at this branch.", code = "location_required", distanceM = (int?)null }
                        : new { title = "Outside the branch.", message = $"You are about {RoundDistance(away!.Value)} from {fence.Name}. Sign in at the branch.", code = "outside_radius", distanceM = (int?)Math.Round(away.Value) },
                        statusCode: StatusCodes.Status403Forbidden);
                }
            }

            if (!await Licenses.AllowsAsync(db, associate!.Id, ct)) return Licenses.Denied();
            var sid = await Sessions.OpenAsync(db, signals, http, associate, ct);
            await Session.SignInAsync(http, associate!, Session.Staff, sid);

            log.LogInformation("{Associate} signed in at branch {BranchId}", associate!.Name, associate.BranchId);

            return Results.Ok(await Mappers.AssociateAsync(db, associate, Session.Staff, ct));
        })
        .AllowAnonymous()
        .RequireRateLimiting("pin-login");

        // reason=idle is the screen locking itself: the session is closed, but it is not an event worth the audit trail.
        group.MapPost("/logout", async (string? reason, HttpContext http, AppDb db, QueueSignals signals, ILoggerFactory logs, CancellationToken ct) =>
        {
            logs.CreateLogger("IlawAtbp.Auth")
                .LogInformation("{User} signed out", http.User.Identity?.Name);

            await Sessions.CloseAsync(db, signals, http.User, audit: reason != "idle", ct);
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        })
        .RequireAuthorization(Session.ShowroomPolicy);

        // The signed-in tablet says it is still there, about once a minute, whether or not anyone is touching it.
        group.MapPost("/ping", async (ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            await Sessions.PingAsync(db, user, ct);
            return Results.NoContent();
        })
        .RequireAuthorization(Session.ShowroomPolicy);

        // Re-confirms the signed-in user's own PIN before settings or sign-out open on a shared tablet.
        group.MapPost("/verify-pin", async (
            PinRequest req, ClaimsPrincipal user, AppDb db, HttpContext http, PinAttempts attempts, CancellationToken ct) =>
        {
            var (me, problem) = await CheckOwnPin(req.Pin, user, db, http, attempts, ct);
            return problem ?? Results.NoContent();
        })
        .RequireRateLimiting("pin-login");

        group.MapPost("/change-pin", async (
            ChangePinRequest req, ClaimsPrincipal user, AppDb db, HttpContext http, PinAttempts attempts, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.NewPin) || req.NewPin.Length != 4 || !req.NewPin.All(char.IsAsciiDigit))
                return Results.Problem("Enter a 4-digit PIN.", statusCode: StatusCodes.Status400BadRequest);

            var (me, problem) = await CheckOwnPin(req.CurrentPin, user, db, http, attempts, ct);
            if (problem is not null) return problem;
            if (await StaffEndpoints.PinCollidesAsync(db, me!.BranchId, req.NewPin, me.Id, ct))
                return Results.Problem("That PIN is already in use at this branch.", statusCode: StatusCodes.Status409Conflict);

            var (hash, salt) = PinHasher.Create(req.NewPin);
            me.PinHash = hash;
            me.PinSalt = salt;
            AuditLog.Add(db, user, "PinChanged", "Associate", me.Id.ToString());
            await db.SaveChangesAsync(ct);

            return Results.NoContent();
        })
        .RequireRateLimiting("pin-login");

        group.MapPost("/change-password", async (
            ChangePasswordRequest req, ClaimsPrincipal user, AppDb db, HttpContext http, PinAttempts attempts, CancellationToken ct) =>
        {
            if (Passwords.PasswordProblem(req.NewPassword) is { } weak)
                return Results.Problem(weak, statusCode: StatusCodes.Status400BadRequest);

            var (me, problem) = await CheckOwnPassword(req.CurrentPassword, user, db, http, attempts, ct);
            if (problem is not null) return problem;

            Passwords.Set(me!, req.NewPassword!);
            AuditLog.Add(db, user, "PasswordChanged", "Associate", me!.Id.ToString());
            await db.SaveChangesAsync(ct);

            return Results.NoContent();
        })
        .RequireRateLimiting("pin-login");

        group.MapGet("/me", async (ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            if (user.AssociateId() is not { } id)
                return Results.Unauthorized();

            var associate = await db.Associates.Include(a => a.Branch)
                .SingleOrDefaultAsync(a => a.Id == id, ct);

            return associate is null
                ? Results.Unauthorized()
                : Results.Ok(await Mappers.AssociateAsync(db, associate, user.FindFirstValue(Session.ModeClaim) ?? Session.Staff, ct));
        })
        .RequireAuthorization(Session.ShowroomPolicy);
    }

    /// <summary>The signed-in associate, proven again by their own PIN; counts failures like login does.</summary>
    static Task<(Associate? Me, IResult? Problem)> CheckOwnPin(
        string? pin, ClaimsPrincipal user, AppDb db, HttpContext http, PinAttempts attempts, CancellationToken ct) =>
        CheckOwnSecret(pin, user, db, http, attempts, ct,
            malformed: s => s is not { Length: 4 } || !s.All(char.IsAsciiDigit) ? "Enter a 4-digit PIN." : null,
            verify: (me, s) => PinHasher.Verify(s, me.PinHash, me.PinSalt),
            wrongTitle: "Incorrect PIN.");

    /// <summary>The signed-in associate, proven again by their own password (or PIN while they have no password yet).</summary>
    static Task<(Associate? Me, IResult? Problem)> CheckOwnPassword(
        string? password, ClaimsPrincipal user, AppDb db, HttpContext http, PinAttempts attempts, CancellationToken ct) =>
        CheckOwnSecret(password, user, db, http, attempts, ct,
            malformed: s => string.IsNullOrEmpty(s) ? "Enter your current password." : null,
            verify: (me, s) => Passwords.Verify(me, s),
            wrongTitle: "Incorrect password.");

    static async Task<(Associate? Me, IResult? Problem)> CheckOwnSecret(
        string? secret, ClaimsPrincipal user, AppDb db, HttpContext http, PinAttempts attempts, CancellationToken ct,
        Func<string?, string?> malformed, Func<Associate, string, bool> verify, string wrongTitle)
    {
        if (user.AssociateId() is not { } id) return (null, Results.Unauthorized());
        var me = await db.Associates.SingleOrDefaultAsync(a => a.Id == id && a.IsActive, ct);
        if (me is null) return (null, Results.Unauthorized());

        var device = Session.DeviceKey(http);
        var now = DateTime.UtcNow;
        if (attempts.LockedFor(me.BranchId, device, now) is { } lockedFor)
            return (null, Results.Json(new
            {
                title = "Too many incorrect attempts.",
                message = $"Try again in {Math.Ceiling(lockedFor.TotalSeconds)} seconds.",
                attemptsRemaining = 0,
                retryAfterSeconds = (int)Math.Ceiling(lockedFor.TotalSeconds),
            }, statusCode: StatusCodes.Status429TooManyRequests));

        if (malformed(secret) is { } problem)
            return (null, Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest));

        if (!verify(me, secret!))
        {
            var outcome = attempts.RegisterFailure(me.BranchId, device, now);
            return (null, Results.Json(new
            {
                title = wrongTitle,
                message = outcome.LockedFor is { } l
                    ? $"Terminal locked for {Math.Ceiling(l.TotalSeconds)} seconds."
                    : $"Try again ({outcome.Remaining} attempts remaining)",
                attemptsRemaining = outcome.Remaining,
                retryAfterSeconds = outcome.LockedFor is { } s ? (int)Math.Ceiling(s.TotalSeconds) : (int?)null,
            }, statusCode: StatusCodes.Status401Unauthorized));
        }

        attempts.Reset(me.BranchId, device);
        return (me, null);
    }

    /// <summary>Null when the cookie is absent or carries no usable id.</summary>
    public static int? AssociateId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(raw, out var id) ? id : null;
    }
}

public sealed record PinRequest(string? Pin);
public sealed record ChangePinRequest(string? CurrentPin, string? NewPin);
public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

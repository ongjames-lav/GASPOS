using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

public sealed class LicenseSettings
{
    public int Id { get; set; } = 1;
    [MaxLength(128)] public string ClientId { get; set; } = "";
    public bool Enforce { get; set; }
    [Timestamp] public byte[] Version { get; set; } = [];
}

public sealed class StaffLicense
{
    [Key] public int AssociateId { get; set; }
    [MaxLength(128)] public string? SeatId { get; set; }
    [MaxLength(128)] public string? SeatCode { get; set; }
    public int? RoleId { get; set; }
    public bool Active { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Guid? OperationId { get; set; }
    [MaxLength(128)] public string? NextSeatId { get; set; }
    public int? NextRoleId { get; set; }
    public bool ReleaseRequested { get; set; }
    public bool AssignmentRejected { get; set; }
    [Timestamp] public byte[] Version { get; set; } = [];

    public bool Allows(int roleId, DateTimeOffset now) =>
        SeatId is not null && RoleId == roleId && Active && OperationId is null && !ReleaseRequested
        && ExpiresAt > now && VerifiedAt > now.AddHours(-24);
}

public sealed record SeatOption(string SeatId, string SeatCode, DateTimeOffset ExpiresAt);
public sealed record SeatStatus(string Employee, string? SeatId, string? SeatCode, bool Active, DateTimeOffset? ExpiresAt, DateTimeOffset CheckedAt);
public sealed record LicenseView(string Status, string? SeatCode, DateTimeOffset? ExpiresAt, bool Pending, bool AssignmentRejected);

public sealed class Licenses(IHttpClientFactory clients, IConfiguration config, ILogger<Licenses> log)
{
    public string BusinessKey(string tenant) => tenant.Length > 0 ? tenant : config["Licensing:BusinessKey"]?.Trim() ?? "";

    public bool ConnectorConfigured => BusinessKey("") != ""
        && Uri.TryCreate(config["Licensing:Url"], UriKind.Absolute, out var url)
        && url.Scheme == Uri.UriSchemeHttps && config["Licensing:Token"] is { Length: >= 32 };

    public static Task<LicenseSettings?> SettingsAsync(AppDb db, CancellationToken ct) =>
        db.LicenseSettings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1, ct);

    public static async Task<bool> AllowsAsync(AppDb db, int employeeId, CancellationToken ct)
    {
        if (await SettingsAsync(db, ct) is not { } settings) return true;
        var employee = await db.Associates.AsNoTracking().Where(a => a.Id == employeeId)
            .Select(a => new { a.IsActive, a.RoleId }).SingleOrDefaultAsync(ct);
        if (employee is not { IsActive: true }) return false;
        if (!settings.Enforce) return true;
        var assignment = await db.StaffLicenses.AsNoTracking().SingleOrDefaultAsync(x => x.AssociateId == employeeId, ct);
        return assignment?.Allows(employee.RoleId, DateTimeOffset.UtcNow) == true;
    }

    public static IResult Denied() => Results.Problem("Your staff license is unavailable. Contact your administrator.",
        statusCode: StatusCodes.Status403Forbidden, extensions: new Dictionary<string, object?> { ["code"] = "license_required" });

    public static LicenseView View(StaffLicense? assignment, int roleId)
    {
        var now = DateTimeOffset.UtcNow;
        var pending = assignment is not null && (assignment.OperationId is not null || assignment.ReleaseRequested);
        var status = pending ? "Pending" : assignment?.SeatId is null ? "Unassigned"
            : assignment.Allows(roleId, now) ? "Active"
            : assignment.ExpiresAt <= now ? "Expired" : "Unavailable";
        return new(status, assignment?.SeatCode, assignment?.ExpiresAt, pending, assignment?.AssignmentRejected == true);
    }

    public Task<SeatOption[]?> AvailableAsync(string business, string clientId, CancellationToken ct) =>
        SendAsync<SeatOption[]>(new { action = "available", business, clientId }, ct);

    static string Employee(string business, int id) => FormattableString.Invariant($"{business}:{id}");

    public async Task<bool> ApplyAsync(AppDb db, string business, string clientId, StaffLicense row, CancellationToken ct)
    {
        if (row.OperationId is null && row.ReleaseRequested)
        {
            if (row.SeatId is null)
            {
                row.ReleaseRequested = false;
                await db.SaveChangesAsync(ct);
                return true;
            }
            row.OperationId = Guid.NewGuid();
            await db.SaveChangesAsync(ct);
        }
        if (row.OperationId is not { } operation) return true;

        var employeeId = Employee(business, row.AssociateId);
        var result = await SendAsync<OperationResult>(new
        {
            action = "assign", business, clientId, operationId = operation.ToString("N"), employee = employeeId,
            expectedSeatId = row.SeatId, seatId = row.NextSeatId,
        }, ct);
        if (result is null) return false;

        if (result.Accepted && result.Status is { } status && status.Employee == employeeId && status.SeatId == row.NextSeatId)
        {
            Record(row, status, DateTimeOffset.UtcNow);
            row.SeatId = status.SeatId;
            row.RoleId = row.NextRoleId;
            if (row.NextRoleId is { } nextRole)
            {
                var employee = await db.Associates.SingleAsync(a => a.Id == row.AssociateId, ct);
                var systemKey = await db.Roles.Where(r => r.Id == nextRole).Select(r => r.SystemKey).SingleAsync(ct);
                employee.RoleId = nextRole;
                employee.Role = Enum.TryParse<AssociateRole>(systemKey, out var legacy) ? legacy : AssociateRole.Associate;
            }
        }
        else if (result.Accepted)
        {
            return false;
        }
        row.AssignmentRejected = !result.Accepted;
        if (row.NextSeatId is null) row.ReleaseRequested = false;
        row.OperationId = null;
        row.NextSeatId = null;
        row.NextRoleId = null;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> RefreshAsync(AppDb db, string business, string clientId, IReadOnlyList<StaffLicense> rows, CancellationToken ct)
    {
        var result = await SendAsync<SeatStatus[]>(new
        {
            action = "status", business, clientId, employees = rows.Select(r => Employee(business, r.AssociateId)),
        }, ct);
        if (result is null) return false;
        var byEmployee = new Dictionary<string, SeatStatus>(StringComparer.Ordinal);
        foreach (var status in result)
            if (!byEmployee.TryAdd(status.Employee, status)) return false;
        if (rows.Any(row => !byEmployee.ContainsKey(Employee(business, row.AssociateId)))) return false;
        foreach (var row in rows)
        {
            var status = byEmployee[Employee(business, row.AssociateId)];
            Record(row, status with { Active = status.SeatId == row.SeatId && status.Active }, DateTimeOffset.UtcNow);
        }
        await db.SaveChangesAsync(ct);
        return true;
    }

    static void Record(StaffLicense row, SeatStatus status, DateTimeOffset now)
    {
        row.Active = status.Active;
        row.SeatCode = status.SeatCode;
        row.ExpiresAt = status.ExpiresAt;
        row.VerifiedAt = status.CheckedAt < now ? status.CheckedAt : now;
    }

    sealed record OperationResult(bool Accepted, SeatStatus? Status);

    async Task<T?> SendAsync<T>(object payload, CancellationToken ct) where T : class
    {
        if (!Uri.TryCreate(config["Licensing:Url"], UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttps && !(url.IsLoopback && url.Scheme == Uri.UriSchemeHttp))
            || config["Licensing:Token"] is not { Length: >= 32 } token) return null;
        try
        {
            using var client = clients.CreateClient("licensing");
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(payload) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return await response.Content.ReadFromJsonAsync<T>(ct);
            log.LogWarning("Subscription service returned HTTP {Status}", (int)response.StatusCode);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            log.LogWarning("Subscription service unavailable ({Failure})", ex.GetType().Name);
        }
        return null;
    }
}

public sealed class LicenseSync(TenantRegistry registry, Licenses licenses, IServiceScopeFactory scopes, ILogger<LicenseSync> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!registry.Multi && !licenses.ConnectorConfigured) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                if (!registry.Multi)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await SyncDbAsync(scope.ServiceProvider.GetRequiredService<AppDb>(), licenses.BusinessKey(""), ct);
                    continue;
                }
                await Parallel.ForEachAsync(await registry.AllAsync(ct), new ParallelOptions
                {
                    MaxDegreeOfParallelism = 4, CancellationToken = ct,
                }, async (tenant, token) =>
                {
                    try { await SyncAsync(tenant, token); }
                    catch (Exception ex) when (!token.IsCancellationRequested)
                    {
                        log.LogWarning(ex, "Could not sync licenses for business {Business}", tenant.Code);
                    }
                });
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning(ex, "Could not read businesses for license sync");
            }
        }
    }

    async Task SyncAsync(TenantInfo tenant, CancellationToken ct)
    {
        await registry.EnsureReadyAsync(tenant, ct);
        await using var db = registry.Open(tenant);
        await SyncDbAsync(db, tenant.Code, ct);
    }

    async Task SyncDbAsync(AppDb db, string business, CancellationToken ct)
    {
        if (await Licenses.SettingsAsync(db, ct) is not { } settings) return;
        var operations = await db.StaffLicenses.Where(x => x.OperationId != null || x.ReleaseRequested)
            .OrderBy(x => x.AssociateId).Take(50).ToListAsync(ct);
        foreach (var row in operations)
            if (!await licenses.ApplyAsync(db, business, settings.ClientId, row, ct)) break;

        db.ChangeTracker.Clear();
        var threshold = DateTimeOffset.UtcNow.AddMinutes(-5);
        var stale = await db.StaffLicenses.Where(x => x.SeatId != null && x.OperationId == null && !x.ReleaseRequested
                && (x.VerifiedAt == null || x.VerifiedAt <= threshold))
            .OrderBy(x => x.VerifiedAt).ThenBy(x => x.AssociateId).Take(100).ToListAsync(ct);
        if (stale.Count > 0) await licenses.RefreshAsync(db, business, settings.ClientId, stale, ct);
    }
}

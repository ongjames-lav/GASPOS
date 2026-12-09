using System.Collections.Concurrent;
using IlawAtbp.Api.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>
/// Which business a request is for. Set once per request from the host name (multi mode); empty in single mode, where
/// every key that includes it behaves exactly as before. In-process state (lockouts, live streams) keys on it so two
/// businesses never share a counter or a stream.
/// </summary>
public static class Tenant
{
    static readonly AsyncLocal<string?> current = new();

    public static string Current
    {
        get => current.Value ?? "";
        set => current.Value = value;
    }
}

/// <summary>A business known to the registry. The connection string is plain here, protected only at rest.</summary>
public sealed record TenantInfo(string Code, string Name, string Host, string ConnectionString, bool IsActive, bool IsHq);

/// <summary>What this request's <see cref="AppDb"/> connects to. A null connection string means the configured (head office or single) database.</summary>
public sealed class TenantContext
{
    public string Code { get; set; } = "";
    public string? ConnectionString { get; set; }
    public bool IsHq { get; set; }
}

/// <summary>A business in the head-office registry (table Tenants, kept in the head-office database).</summary>
public class TenantRecord
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>The address people type, without a port: bgc.point7ven.online.</summary>
    public string Host { get; set; } = "";

    /// <summary>The connection string, protected with Data Protection. Empty for the head office itself.</summary>
    public string ProtectedConnection { get; set; } = "";

    public bool IsActive { get; set; } = true;
    public bool IsHq { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>What a new business starts with (see <see cref="Seed.SeedTenantAsync"/>).</summary>
public sealed record TenantSeed(string BranchCode, string BranchName, string BusinessName, string TaxId, bool VatRegistered,
    string BirBranchCode, string AdminUsername, string AdminPassword, string AdminPin);

/// <summary>
/// The list of businesses and how to reach them. Multi mode (<c>Tenancy:Mode</c> = multi) keeps one database per business
/// plus the head-office database that holds this registry; single mode (the default) never looks at it.
/// </summary>
public sealed class TenantRegistry(IConfiguration config, IDataProtectionProvider protection, ILogger<TenantRegistry> log)
{
    public bool Multi => string.Equals(config["Tenancy:Mode"], "multi", StringComparison.OrdinalIgnoreCase);

    readonly string hqConnection = config.GetConnectionString("GasPos") ?? throw new InvalidOperationException("Connection string 'GasPos' is not configured.");
    readonly IDataProtector protector = protection.CreateProtector("tenant-connection");
    readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new();
    readonly ConcurrentDictionary<string, bool> ready = new();
    (IReadOnlyList<TenantInfo> Tenants, DateTime At) snapshot = ([], DateTime.MinValue);

    /// <summary>The same SQL Server settings every connection uses (see Program.cs).</summary>
    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(connectionString, sql =>
        {
            // The showroom runs SQL Server 2014 Express, so pin EF to that dialect instead of
            // letting it emit T-SQL from a newer compatibility level.
            sql.UseCompatibilityLevel(130);
            sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
        });

    public static DbContextOptions<AppDb> Options(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<AppDb>();
        Configure(builder, connectionString);
        return builder.Options;
    }

    /// <summary>The head-office (or single-mode) database, opened on its own so it works outside a request.</summary>
    public AppDb OpenHq() => new(Options(hqConnection));

    /// <summary>A business's own database. The caller disposes it.</summary>
    public AppDb Open(TenantInfo tenant) => tenant.IsHq ? OpenHq() : new AppDb(Options(tenant.ConnectionString));

    public string Protect(string connectionString) => protector.Protect(connectionString);

    public async Task<IReadOnlyList<TenantInfo>> AllAsync(CancellationToken ct = default, bool refresh = false)
    {
        if (!refresh && DateTime.UtcNow - snapshot.At < TimeSpan.FromSeconds(30)) return snapshot.Tenants;

        await using var db = OpenHq();
        var rows = await db.Tenants.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        var list = rows
            .Select(r => new TenantInfo(r.Code, r.Name, r.Host, r.IsHq ? hqConnection : protector.Unprotect(r.ProtectedConnection), r.IsActive, r.IsHq))
            .ToList();
        snapshot = (list, DateTime.UtcNow);
        return list;
    }

    public void Invalidate() => snapshot = ([], DateTime.MinValue);

    public async Task<TenantInfo?> FindByHostAsync(string host, CancellationToken ct = default) =>
        (await AllAsync(ct)).FirstOrDefault(t => t.Host.Equals(host, StringComparison.OrdinalIgnoreCase));

    public async Task<TenantInfo?> FindAsync(string code, CancellationToken ct = default) =>
        (await AllAsync(ct)).FirstOrDefault(t => t.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The head-office row: made from <c>Tenancy:HqHost</c> on the first start, and kept in step with it.</summary>
    public async Task EnsureHqRowAsync(CancellationToken ct = default)
    {
        var host = config["Tenancy:HqHost"];
        if (string.IsNullOrWhiteSpace(host)) throw new InvalidOperationException("Tenancy:HqHost is required in multi mode (the address of the head office).");

        await using var db = OpenHq();
        var row = await db.Tenants.SingleOrDefaultAsync(t => t.IsHq, ct);
        if (row is null)
            db.Tenants.Add(new TenantRecord { Code = "hq", Name = config["Tenancy:HqName"] ?? "Head office", Host = host.Trim().ToLowerInvariant(), IsHq = true, IsActive = true, CreatedAt = DateTime.UtcNow });
        else
            row.Host = host.Trim().ToLowerInvariant();
        await db.SaveChangesAsync(ct);
        Invalidate();
        ready["hq"] = true; // the startup block already prepared this database
    }

    /// <summary>Brings a business's database up to the current schema, once per run, before its first request. Each business upgrades on its own.</summary>
    public async Task EnsureReadyAsync(TenantInfo tenant, CancellationToken ct = default)
    {
        if (ready.ContainsKey(tenant.Code)) return;
        var gate = gates.GetOrAdd(tenant.Code, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (ready.ContainsKey(tenant.Code)) return;
            await using var db = Open(tenant);
            db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
            await Seed.EnsureSeededAsync(db, Seed.TenantProfile, ct: ct);
            ready[tenant.Code] = true;
            log.LogInformation("Business {Code} is up to date", tenant.Code);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Marks a business as prepared (it was just created and seeded).</summary>
    public void MarkReady(string code) => ready[code] = true;
}

public static class TenantMiddleware
{
    /// <summary>Multi mode: the host name picks the business before anything touches a database. Single mode: does nothing.</summary>
    public static IApplicationBuilder UseTenants(this IApplicationBuilder app) => app.Use(async (http, next) =>
    {
        var registry = http.RequestServices.GetRequiredService<TenantRegistry>();
        if (!registry.Multi || http.Request.Path.StartsWithSegments("/api/health"))
        {
            await next();
            return;
        }

        var tenant = await registry.FindByHostAsync(http.Request.Host.Host, http.RequestAborted);
        if (tenant is null)
        {
            http.Response.StatusCode = StatusCodes.Status404NotFound;
            await http.Response.WriteAsync("This address is not set up.");
            return;
        }
        if (!tenant.IsActive)
        {
            http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await http.Response.WriteAsync("This branch is closed.");
            return;
        }

        await registry.EnsureReadyAsync(tenant, http.RequestAborted);
        var context = http.RequestServices.GetRequiredService<TenantContext>();
        context.Code = tenant.Code;
        context.IsHq = tenant.IsHq;
        context.ConnectionString = tenant.IsHq ? null : tenant.ConnectionString;
        Tenant.Current = tenant.Code;
        await next();
    });
}

/// <summary>After start-up (multi mode), upgrades every business's database in the background so a deploy reaches them all.</summary>
public sealed class TenantUpgradeService(TenantRegistry registry, ILogger<TenantUpgradeService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!registry.Multi) return;
        try
        {
            foreach (var tenant in await registry.AllAsync(ct, refresh: true))
            {
                try { await registry.EnsureReadyAsync(tenant, ct); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogError(ex, "Could not upgrade business {Code}; it will be tried again on its first request", tenant.Code);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Business upgrade pass failed");
        }
    }
}

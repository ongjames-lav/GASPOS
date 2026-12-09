using System.Security.Claims;
using System.Text.RegularExpressions;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Head office over the businesses (multi mode only): add a business as its own database, and read or change its
/// profile. Each call names the business explicitly and opens that business's own database; nothing here pretends to
/// be one of its users.
/// </summary>
public static class HqEndpoints
{
    public sealed record TenantRowDto(string Code, string Name, string Host, bool IsActive, bool IsHq, string? BusinessName, string? TaxId, bool? VatRegistered, bool Available);

    public sealed record TenantRequest(
        string Code, string Name, string Host, string BusinessName, string? TaxId, bool VatRegistered, string? BirBranchCode,
        string AdminUsername, string AdminPassword);

    public sealed record TenantCreatedDto(string Code, string Host, string AdminUsername, string AdminPin);

    public sealed record BranchProfileDto(string Name, string City, string Address, string TerminalCode, string PickupPoint, string PtuNumber,
        DateOnly? PtuDateIssued, string MachineId, string SerialNumber, string BirBranchCode,
        bool GeoEnabled = false, double? GeoLat = null, double? GeoLng = null, int GeoRadiusM = 150);

    public sealed record TenantProfileDto(SettingsDto Settings, BranchProfileDto Branch, bool BranchEditsCatalogue);

    public sealed record ActiveRequest(bool IsActive);

    public sealed record PublishRequest(string[]? Tenants, bool Preview = false);

    public sealed record PresenceRequest(string[]? Skus);
    public sealed record PresenceRow(string Code, decimal Price, bool Active, int OnHand);
    public sealed record PresenceDto(List<TenantRef> Businesses, Dictionary<string, List<PresenceRow>> Presence, List<string> Unavailable);
    public sealed record TenantRef(string Code, string Name);

    static readonly Regex CodePattern = new("^[a-z0-9]{2,20}$");
    static readonly Regex HostPattern = new(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)*$");

    public static void MapHqEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hq");

        group.MapGet("/tenants", async (AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Gate(db, context, registry, user, ct) is { } denied) return denied;
            var rows = new List<TenantRowDto>();
            foreach (var t in await registry.AllAsync(ct, refresh: true))
            {
                try
                {
                    await using var tdb = registry.Open(t);
                    var s = await BusinessSettings.Load(tdb, ct);
                    rows.Add(new TenantRowDto(t.Code, t.Name, t.Host, t.IsActive, t.IsHq, s.BusinessName, s.TaxId, s.VatRegistered, true));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // One business being unreachable must not hide the rest.
                    rows.Add(new TenantRowDto(t.Code, t.Name, t.Host, t.IsActive, t.IsHq, null, null, null, false));
                }
            }
            return Results.Ok(rows);
        });

        group.MapPost("/tenants", async (TenantRequest req, AppDb db, TenantContext context, TenantRegistry registry, IConfiguration config,
            ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Gate(db, context, registry, user, ct) is { } denied) return denied;

            var code = (req.Code ?? "").Trim().ToLowerInvariant();
            var host = (req.Host ?? "").Trim().ToLowerInvariant();
            if (!CodePattern.IsMatch(code)) return Bad("The code is 2 to 20 letters or digits, for example bgc.");
            if (!HostPattern.IsMatch(host)) return Bad("Enter the address without http:// or a port, for example bgc.point7ven.online.");
            if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.BusinessName)) return Bad("Enter the branch name and the business name.");
            if (string.IsNullOrWhiteSpace(req.AdminUsername) || (req.AdminPassword ?? "").Length < 8) return Bad("Enter a username and a password of at least 8 characters for the branch's first admin.");
            var bir = string.IsNullOrWhiteSpace(req.BirBranchCode) ? "00000" : req.BirBranchCode.Trim();
            if (bir.Length != 5 || !bir.All(char.IsAsciiDigit)) return Bad("The BIR branch code is 5 digits, for example 00000.");

            var template = config["Tenancy:ConnectionTemplate"];
            if (string.IsNullOrWhiteSpace(template) || !template.Contains("{db}"))
                return Results.Problem("Tenancy:ConnectionTemplate is not set. It is a connection string with {db} where the database name goes.", statusCode: StatusCodes.Status500InternalServerError);

            if (await db.Tenants.AnyAsync(t => t.Code == code || t.Host == host, ct)) return Conflict("A business with this code or address already exists.");

            var connection = template.Replace("{db}", (config["Tenancy:DatabasePrefix"] ?? "IlawAtbp_") + code);
            await using (var probe = new AppDb(TenantRegistry.Options(connection)))
                if (await probe.Database.CanConnectAsync(ct)) return Conflict("A database for this code already exists. Pick another code or remove it first.");

            var pin = Random.Shared.Next(1000, 10000).ToString();
            await using (var tdb = new AppDb(TenantRegistry.Options(connection)))
            {
                tdb.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
                await Seed.EnsureSeededAsync(tdb, Seed.TenantProfile,
                    new TenantSeed(code.ToUpperInvariant(), req.Name.Trim(), req.BusinessName.Trim(), req.TaxId?.Trim() ?? "", req.VatRegistered, bir,
                        req.AdminUsername.Trim().ToLowerInvariant(), req.AdminPassword, pin), ct);
            }

            db.Tenants.Add(new TenantRecord { Code = code, Name = req.Name.Trim(), Host = host, ProtectedConnection = registry.Protect(connection), IsActive = true, CreatedAt = DateTime.UtcNow });
            AuditLog.Add(db, user, "TenantCreated", "Tenant", code, null, new { code, host, req.Name });
            await db.SaveChangesAsync(ct);
            registry.Invalidate();
            registry.MarkReady(code);
            return Results.Created($"/api/hq/tenants/{code}", new TenantCreatedDto(code, host, req.AdminUsername.Trim().ToLowerInvariant(), pin));
        });

        group.MapGet("/tenants/{code}/profile", async (string code, AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Gate(db, context, registry, user, ct) is { } denied) return denied;
            if (await registry.FindAsync(code, ct) is not { } tenant) return Results.NotFound();
            await using var tdb = registry.Open(tenant);
            var branch = await tdb.Branches.AsNoTracking().OrderBy(b => b.Id).FirstOrDefaultAsync(ct);
            if (branch is null) return Results.NotFound();
            return Results.Ok(new TenantProfileDto(SettingsEndpoints.ToDto(await BusinessSettings.Load(tdb, ct)), ProfileOf(branch), (await BusinessSettings.Load(tdb, ct)).BranchEditsCatalogue));
        });

        group.MapPut("/tenants/{code}/profile", async (string code, TenantProfileDto req, AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Gate(db, context, registry, user, ct) is { } denied) return denied;
            if (await registry.FindAsync(code, ct) is not { } tenant) return Results.NotFound();
            if (SettingsEndpoints.Validate(req.Settings) is { } problem) return Bad(problem);
            var b = req.Branch;
            if (b.BirBranchCode.Length != 5 || !b.BirBranchCode.All(char.IsAsciiDigit)) return Bad("The BIR branch code is 5 digits, for example 00000.");
            if (string.IsNullOrWhiteSpace(b.Name)) return Bad("Enter the branch name.");
            if (b.GeoRadiusM is < 50 or > 2000) return Bad("The sign-in radius is between 50 and 2,000 metres.");
            if (b.GeoEnabled && (b.GeoLat is not { } la || b.GeoLng is not { } lo || !Geo.Valid(la, lo)))
                return Bad("Pin the branch on the map before turning the sign-in area on.");

            await using var tdb = registry.Open(tenant);
            var settings = await tdb.Settings.SingleAsync(s => s.Id == 1, ct);
            var branch = await tdb.Branches.OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
            if (branch is null) return Results.NotFound();
            SettingsEndpoints.Apply(req.Settings, settings);
            settings.BranchEditsCatalogue = req.BranchEditsCatalogue;
            branch.Name = b.Name.Trim();
            branch.City = b.City?.Trim() ?? "";
            branch.Address = b.Address?.Trim() ?? "";
            branch.TerminalCode = b.TerminalCode?.Trim() ?? "";
            branch.PickupPoint = b.PickupPoint?.Trim() ?? "";
            branch.PtuNumber = b.PtuNumber?.Trim() ?? "";
            branch.PtuDateIssued = b.PtuDateIssued;
            branch.MachineId = b.MachineId?.Trim() ?? "";
            branch.SerialNumber = b.SerialNumber?.Trim() ?? "";
            branch.BirBranchCode = b.BirBranchCode;
            (branch.GeoEnabled, branch.GeoRadiusM) = (b.GeoEnabled, b.GeoRadiusM);
            if (b.GeoLat is { } glat && b.GeoLng is { } glng && Geo.Valid(glat, glng)) (branch.GeoLat, branch.GeoLng) = (glat, glng);
            else (branch.GeoLat, branch.GeoLng) = (null, null);
            await tdb.SaveChangesAsync(ct);

            AuditLog.Add(db, user, "TenantProfileUpdated", "Tenant", tenant.Code, null, new { settings.BusinessName, settings.TaxId, settings.VatRegistered });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Copies the head-office catalogue into the named businesses (all open ones when none are named), one result each. A preview returns the same result without saving anything.
        group.MapPost("/publish", async (PublishRequest req, AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!registry.Multi || !context.IsHq) return Results.NotFound();
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } denied) return denied;

            var wanted = req.Tenants is { Length: > 0 } ? req.Tenants.Select(c => c.ToLowerInvariant()).ToHashSet() : null;
            var results = new List<Publisher.Result>();
            foreach (var t in await registry.AllAsync(ct, refresh: true))
            {
                if (t.IsHq || (wanted is not null && !wanted.Contains(t.Code)) || (wanted is null && !t.IsActive)) continue;
                try
                {
                    await registry.EnsureReadyAsync(t, ct);
                    await using var tdb = registry.Open(t);
                    results.Add(await Publisher.PublishAsync(db, t, tdb, !req.Preview, ct));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    results.Add(new Publisher.Result(t.Code, t.Name, false, 0, 0, ex.Message));
                }
            }
            if (!req.Preview)
            {
                AuditLog.Add(db, user, "CatalogPublished", "Tenant", "*", null, results.Select(r => new { r.Code, r.Ok, r.Created, r.Updated }));
                await db.SaveChangesAsync(ct);
            }
            return Results.Ok(results);
        });

        // Where these products (by SKU) are carried: each open business's price, retired state and count on hand.
        group.MapPost("/product-presence", async (PresenceRequest req, AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!registry.Multi || !context.IsHq) return Results.NotFound();
            if (await Authz.DenyAsync(db, user, ct, Perm.ProductsManage) is { } denied) return denied;
            var skus = (req.Skus ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().Take(200).ToList();
            var businesses = new List<TenantRef>();
            var presence = new Dictionary<string, List<PresenceRow>>();
            var unavailable = new List<string>();
            foreach (var t in await registry.AllAsync(ct))
            {
                if (t.IsHq || !t.IsActive) continue;
                businesses.Add(new TenantRef(t.Code, t.Name));
                try
                {
                    await registry.EnsureReadyAsync(t, ct);
                    await using var tdb = registry.Open(t);
                    var found = await tdb.Products.AsNoTracking().Where(p => skus.Contains(p.Sku))
                        .Select(p => new { p.Sku, p.Price, p.IsActive, OnHand = p.Inventory.Sum(i => (int?)i.Quantity) ?? 0 }).ToListAsync(ct);
                    foreach (var p in found)
                    {
                        if (!presence.TryGetValue(p.Sku, out var list)) presence[p.Sku] = list = [];
                        list.Add(new PresenceRow(t.Code, p.Price, p.IsActive, p.OnHand));
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    unavailable.Add(t.Name);
                }
            }
            return Results.Ok(new PresenceDto(businesses, presence, unavailable));
        });

        group.MapPut("/tenants/{code}/active", async (string code, ActiveRequest req, AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Gate(db, context, registry, user, ct) is { } denied) return denied;
            var row = await db.Tenants.SingleOrDefaultAsync(t => t.Code == code, ct);
            if (row is null) return Results.NotFound();
            if (row.IsHq) return Bad("The head office cannot be closed.");
            row.IsActive = req.IsActive;
            AuditLog.Add(db, user, req.IsActive ? "TenantOpened" : "TenantClosed", "Tenant", code, null, null);
            await db.SaveChangesAsync(ct);
            registry.Invalidate();
            return Results.NoContent();
        });
    }

    static BranchProfileDto ProfileOf(Branch b) =>
        new(b.Name, b.City, b.Address, b.TerminalCode, b.PickupPoint, b.PtuNumber, b.PtuDateIssued, b.MachineId, b.SerialNumber, b.BirBranchCode,
            b.GeoEnabled, b.GeoLat, b.GeoLng, b.GeoRadiusM);

    /// <summary>These endpoints exist only in multi mode, only at the head office, and only for a role holding tenants.manage.</summary>
    static async Task<IResult?> Gate(AppDb db, TenantContext context, TenantRegistry registry, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!registry.Multi || !context.IsHq) return Results.NotFound();
        return await Authz.DenyAsync(db, user, ct, Perm.TenantsManage);
    }

    static IResult Bad(string message) => Results.Problem(message, statusCode: StatusCodes.Status400BadRequest);
    static IResult Conflict(string message) => Results.Problem(message, statusCode: StatusCodes.Status409Conflict);
}

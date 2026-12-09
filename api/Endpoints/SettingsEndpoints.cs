using System.Security.Claims;
using System.Text.RegularExpressions;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>The business this install serves: read by anyone (the sign-in screen needs it), edited by Admin.</summary>
public static class SettingsEndpoints
{
    static readonly string[] HeadingFonts = ["playfair", "georgia", "inter", "segoe", "arial"];
    static readonly string[] InterfaceFonts = ["inter", "segoe", "arial", "verdana"];

    public static void MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/settings", async (AppDb db, CancellationToken ct) =>
            Results.Ok(ToDto(await BusinessSettings.Load(db, ct))))
            .AllowAnonymous();

        app.MapPut("/api/settings", async (SettingsDto req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.SettingsManage);
            if (error is not null) return error;

            if (Validate(req) is { } problem)
                return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);

            var settings = await db.Settings.SingleAsync(s => s.Id == 1, ct);
            var old = ToDto(settings);
            Apply(req, settings);
            AuditLog.Add(db, user, "SettingsUpdated", "Settings", "1", old, ToDto(settings));
            await db.SaveChangesAsync(ct);

            return Results.Ok(ToDto(settings));
        });

        app.MapPut("/api/settings/typography", async (TypographyInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Authz.DenyAsync(db, user, ct, Perm.SettingsManage) is { } denied) return denied;
            if (req.HeadingFont is not { } heading || !HeadingFonts.Contains(heading)
                || req.InterfaceFont is not { } body || !InterfaceFonts.Contains(body))
                return Results.Problem("Choose a heading font and an interface font from the available options.", statusCode: 400);

            var settings = await db.Settings.SingleAsync(s => s.Id == 1, ct);
            var before = new { settings.HeadingFont, settings.InterfaceFont };
            (settings.HeadingFont, settings.InterfaceFont) = (heading, body);
            AuditLog.Add(db, user, "TypographyUpdated", "Settings", "1", before, new { settings.HeadingFont, settings.InterfaceFont });
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(settings));
        });

        app.MapGet("/api/settings/logo", async (HttpContext http, AppDb db, CancellationToken ct) =>
        {
            var logo = await db.Logos.AsNoTracking().SingleOrDefaultAsync(l => l.Id == 1, ct);
            if (logo is null) return Results.NotFound();
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(logo.Data, logo.ContentType);
        }).AllowAnonymous();

        app.MapPost("/api/settings/logo", async (HttpRequest http, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.SettingsManage);
            if (error is not null) return error;

            var file = http.HasFormContentType ? (await http.ReadFormAsync(ct)).Files["file"] : null;
            if (file is null || file.Length == 0)
                return Results.Problem("Choose an image file.", statusCode: StatusCodes.Status400BadRequest);
            if (file.Length > MaxLogoBytes)
                return Results.Problem("The logo must be 512 KB or smaller.", statusCode: StatusCodes.Status400BadRequest);

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            var data = buffer.ToArray();
            // The bytes decide the type, never the file name or the browser's claim (no SVG: it can carry script).
            if (ImageType(data) is not { } contentType)
                return Results.Problem("The logo must be a PNG, JPEG or WebP image.", statusCode: StatusCodes.Status400BadRequest);

            var logo = await db.Logos.SingleOrDefaultAsync(l => l.Id == 1, ct);
            if (logo is null) db.Logos.Add(logo = new BusinessLogo { Id = 1 });
            logo.Data = data;
            logo.ContentType = contentType;
            logo.UpdatedAt = DateTime.UtcNow;

            var settings = await db.Settings.SingleAsync(s => s.Id == 1, ct);
            // The version makes browsers fetch the new image instead of a cached old one.
            settings.LogoUrl = $"api/settings/logo?v={logo.UpdatedAt.Ticks}";
            AuditLog.Add(db, user, "LogoUploaded", "Settings", "1", null, new { contentType, bytes = data.Length });
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(settings));
        }).DisableAntiforgery(); // the session cookie is SameSite=Strict, so a cross-site form cannot carry it

        app.MapDelete("/api/settings/logo", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.SettingsManage);
            if (error is not null) return error;

            await db.Logos.Where(l => l.Id == 1).ExecuteDeleteAsync(ct);
            var settings = await db.Settings.SingleAsync(s => s.Id == 1, ct);
            settings.LogoUrl = "";
            AuditLog.Add(db, user, "LogoRemoved", "Settings", "1", null, null);
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(settings));
        });
    }

    const int MaxLogoBytes = 512 * 1024;

    internal static string? ImageType(byte[] b) =>
        b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 ? "image/png"
        : b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : b.Length >= 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46
            && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50 ? "image/webp"
        : null;

    static bool IsTimeZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        try
        {
            BusinessClock.Find(id);
            return true;
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }

    /// <summary>What is wrong with these settings, or null. Shared by the business's own page and head office's edit of it.</summary>
    internal static string? Validate(SettingsDto req)
    {
        if (string.IsNullOrWhiteSpace(req.BusinessName) || string.IsNullOrWhiteSpace(req.CurrencySymbol))
            return "Business name and currency symbol are required.";
        if (!Regex.IsMatch(req.BrandColor ?? "", "^#[0-9A-Fa-f]{6}$"))
            return "Brand colour must look like #0F6B3A.";
        if (!IsTimeZone(req.TimeZone))
            return "Unknown time zone. Use an id such as Asia/Manila.";
        if (req.IdleTimeoutMinutes is < 0 or > 480)
            return "Automatic sign-out is 0 (never) to 480 minutes.";
        return null;
    }

    internal static void Apply(SettingsDto r, BusinessSettings s)
    {
        s.BusinessName = r.BusinessName.Trim();
        s.TaxIdLabel = r.TaxIdLabel?.Trim() ?? "";
        s.TaxId = r.TaxId?.Trim() ?? "";
        s.Address = r.Address?.Trim() ?? "";
        s.Phone = r.Phone?.Trim() ?? "";
        s.CurrencyCode = r.CurrencyCode?.Trim() ?? "";
        s.CurrencySymbol = r.CurrencySymbol.Trim();
        s.Locale = r.Locale?.Trim() ?? "";
        s.TimeZone = r.TimeZone.Trim();
        s.PricesIncludeTax = r.PricesIncludeTax;
        s.TaxLabel = r.TaxLabel?.Trim() ?? "";
        s.ReceiptHeader = r.ReceiptHeader ?? "";
        s.ReceiptFooter = r.ReceiptFooter ?? "";
        s.ConsentText = r.ConsentText ?? "";
        s.BrandColor = r.BrandColor;
        s.LogoUrl = r.LogoUrl?.Trim() ?? "";
        s.ShowroomEnabled = false;
        s.MerchandiseEnabled = r.MerchandiseEnabled;
        s.QuotesEnabled = false;
        s.StockroomEnabled = false;
        s.AdvanceOrdersEnabled = false;
        s.DrEnabled = false;
        var prefix = string.IsNullOrWhiteSpace(r.DrPrefix) ? "DR" : r.DrPrefix.Trim();
        s.DrPrefix = prefix.Length > 10 ? prefix[..10] : prefix;
        s.DrFooter = r.DrFooter?.Trim() ?? "";
        s.BranchPricing = r.BranchPricing;
        s.VatRegistered = r.VatRegistered;
        s.IdleTimeoutMinutes = r.IdleTimeoutMinutes;
    }

    internal static SettingsDto ToDto(BusinessSettings s) => new(
        s.BusinessName, s.TaxIdLabel, s.TaxId, s.Address, s.Phone, s.CurrencyCode, s.CurrencySymbol, s.Locale,
        s.TimeZone, s.PricesIncludeTax, s.TaxLabel, s.ReceiptHeader, s.ReceiptFooter, s.ConsentText,
        s.BrandColor, s.LogoUrl, s.ShowroomEnabled, s.QuotesEnabled, s.StockroomEnabled, s.AdvanceOrdersEnabled, s.DrEnabled, s.DrPrefix, s.DrFooter, s.BranchPricing, s.VatRegistered, s.IdleTimeoutMinutes,
        s.MerchandiseEnabled, s.HeadingFont, s.InterfaceFont);
}

public sealed record TypographyInput(string? HeadingFont, string? InterfaceFont);

public sealed record SettingsDto(
    string BusinessName, string TaxIdLabel, string TaxId, string Address, string Phone,
    string CurrencyCode, string CurrencySymbol, string Locale, string TimeZone, bool PricesIncludeTax,
    string TaxLabel, string ReceiptHeader, string ReceiptFooter, string ConsentText, string BrandColor,
    string LogoUrl, bool ShowroomEnabled, bool QuotesEnabled, bool StockroomEnabled = false, bool AdvanceOrdersEnabled = false,
    bool DrEnabled = false, string DrPrefix = "DR", string DrFooter = "", bool BranchPricing = false, bool VatRegistered = true,
    int IdleTimeoutMinutes = 5, bool MerchandiseEnabled = true, string HeadingFont = "playfair", string InterfaceFont = "inter");

using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>Tax classes: any staff member reads them, only an Admin changes them.</summary>
public static class TaxEndpoints
{
    public static void MapTaxEndpoints(this IEndpointRouteBuilder app)
    {
        var taxes = app.MapGroup("/api/tax-classes").ManagedByHeadOffice();

        taxes.MapGet("", async (AppDb db, CancellationToken ct) =>
            Results.Ok(await db.TaxClasses.AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct)));

        taxes.MapPost("", async (TaxClassRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.SettingsManage);
            if (error is not null) return error;
            if (Invalid(req) is { } problem) return problem;

            var tax = new TaxClass { Name = req.Name.Trim(), Rate = req.Rate, ZeroRated = req.Rate == 0m && req.ZeroRated };
            db.TaxClasses.Add(tax);
            AuditLog.Add(db, user, "TaxClassCreated", "TaxClass", null, null, new { tax.Name, tax.Rate, tax.ZeroRated });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/tax-classes/{tax.Id}", tax);
        });

        taxes.MapPut("/{id:int}", async (int id, TaxClassRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.SettingsManage);
            if (error is not null) return error;
            if (Invalid(req) is { } problem) return problem;

            var tax = await db.TaxClasses.SingleOrDefaultAsync(t => t.Id == id, ct);
            if (tax is null) return Results.NotFound();

            var old = new { tax.Name, tax.Rate, tax.ZeroRated };
            tax.Name = req.Name.Trim();
            tax.Rate = req.Rate;
            tax.ZeroRated = req.Rate == 0m && req.ZeroRated;
            AuditLog.Add(db, user, "TaxClassUpdated", "TaxClass", id.ToString(), old, new { tax.Name, tax.Rate, tax.ZeroRated });
            await db.SaveChangesAsync(ct);
            return Results.Ok(tax);
        });
    }

    /// <summary>Rate is a fraction (0.12 = 12%); a rate of 1 or more is a typo for a percentage.</summary>
    static IResult? Invalid(TaxClassRequest req) =>
        string.IsNullOrWhiteSpace(req.Name)
            ? Results.Problem("A tax class needs a name.", statusCode: StatusCodes.Status400BadRequest)
            : req.Rate is < 0m or >= 1m
                ? Results.Problem("Rate must be a fraction from 0 to under 1 (0.12 = 12%).", statusCode: StatusCodes.Status400BadRequest)
                : null;
}

/// <summary><paramref name="ZeroRated"/> only counts at a rate of 0: zero-rated sales, as against VAT-exempt sales.</summary>
public sealed record TaxClassRequest(string Name, decimal Rate, bool ZeroRated = false);

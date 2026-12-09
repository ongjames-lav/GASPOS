using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>The statutory discount types (SC, PWD ...): every till reads them, settings managers edit them.</summary>
public static class SpecialDiscountEndpoints
{
    public sealed record SpecialDiscountInput(string? Code, string? Name, decimal Percent, bool VatExempt, bool IsActive, int Sort);

    public static void MapSpecialDiscountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/special-discounts").RequireForWrites(Perm.SettingsManage);

        group.MapGet("", async (AppDb db, CancellationToken ct) =>
            Results.Ok(await db.SpecialDiscounts.AsNoTracking().OrderBy(d => d.Sort).ThenBy(d => d.Code).ToListAsync(ct)));

        group.MapPost("", async (SpecialDiscountInput req, AppDb db, CancellationToken ct) =>
        {
            var row = new SpecialDiscount();
            if (await ApplyAsync(db, row, req, ct) is { } problem) return problem;
            db.SpecialDiscounts.Add(row);
            await db.SaveChangesAsync(ct);
            return Results.Ok(row);
        });

        // Orders keep their own snapshot, so an edit only changes sales from now on.
        group.MapPut("/{id:int}", async (int id, SpecialDiscountInput req, AppDb db, CancellationToken ct) =>
        {
            var row = await db.SpecialDiscounts.SingleOrDefaultAsync(d => d.Id == id, ct);
            if (row is null) return Results.NotFound();
            if (await ApplyAsync(db, row, req, ct) is { } problem) return problem;
            await db.SaveChangesAsync(ct);
            return Results.Ok(row);
        });
    }

    static async Task<IResult?> ApplyAsync(AppDb db, SpecialDiscount row, SpecialDiscountInput req, CancellationToken ct)
    {
        var code = req.Code?.Trim().ToUpperInvariant() ?? "";
        var name = req.Name?.Trim() ?? "";
        if (code.Length is 0 or > 10 || name.Length is 0 or > 60)
            return Results.Problem("A code (up to 10 letters) and a name are required.", statusCode: StatusCodes.Status400BadRequest);
        if (req.Percent is <= 0m or > 100m)
            return Results.Problem("The percent must be more than 0 and at most 100.", statusCode: StatusCodes.Status400BadRequest);
        if (await db.SpecialDiscounts.AnyAsync(d => d.Code == code && d.Id != row.Id, ct))
            return Results.Problem($"{code} already exists.", statusCode: StatusCodes.Status409Conflict);
        (row.Code, row.Name, row.Percent, row.VatExempt, row.IsActive, row.Sort) = (code, name, req.Percent, req.VatExempt, req.IsActive, req.Sort);
        return null;
    }
}

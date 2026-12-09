using System.Security.Claims;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Internal reports over both document types, sales invoices and delivery receipts. They are read-only views for the
/// manager: they never touch a BIR reading, its Z counter or any BIR report, and a delivery value is never added to sales.
/// </summary>
public static class DocumentReportEndpoints
{
    internal sealed record DocumentRowDto(string Type, string Number, DateTime At, string Customer, string Cashier, int Lines, int Quantity,
        decimal Amount, string Payment, string Status, string? Related);

    /// <summary>The delivery receipts of one till session. Outstanding counts every open DR at the branch, whenever it was issued.</summary>
    internal sealed record DrReadingBlock(int IssuedCount, decimal IssuedValue, string? FirstNumber, string? LastNumber, int BilledCount, decimal BilledValue,
        int OpenCount, decimal OpenValue, int CancelledCount, decimal CancelledValue, int OutstandingCount, decimal OutstandingValue, int OutstandingOldestDays);

    /// <summary><c>Si</c> is the till's own reading as the BIR slip builds it; <c>Docs</c> is which side the screen shows: both, si or dr.</summary>
    internal sealed record InternalShiftReadingDto(ReportEndpoints.ReadingDto Si, DrReadingBlock Dr, string Docs, decimal CombinedValue);

    public static void MapDocumentReportEndpoints(this IEndpointRouteBuilder app)
    {
        // Every sales invoice and delivery receipt of the period, newest first. type is "si", "dr" or anything else for both.
        app.MapGet("/api/reports/documents", async (DateOnly? from, DateOnly? to, string? type, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.DrManage);
            if (error is not null) return error;
            var branch = me!.BranchId;
            var (_, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);
            var rows = new List<DocumentRowDto>();

            if (type != "dr")
            {
                var invoices = await db.Orders.AsNoTracking()
                    .Where(o => o.BranchId == branch && o.Status == OrderStatus.Completed && o.PaidAt >= start && o.PaidAt < end)
                    .Select(o => new
                    {
                        o.InvoiceNo, o.ReceiptNumber, o.Number, At = o.PaidAt!.Value, Customer = o.Customer != null ? o.Customer.Name : "Walk-in customer",
                        Cashier = o.Associate!.Name, Lines = o.Lines.Count, Quantity = o.Lines.Sum(l => l.Quantity), o.Total, o.DrNumber,
                    }).ToListAsync(ct);
                rows.AddRange(invoices.Select(o => new DocumentRowDto("SI", o.InvoiceNo is { } n ? InvoiceNumber.Format(n) : o.ReceiptNumber ?? o.Number, o.At,
                    o.Customer, o.Cashier, o.Lines, o.Quantity, o.Total, "Paid", "Issued", o.DrNumber)));
            }

            if (type != "si")
            {
                var receipts = await db.DeliveryReceipts.AsNoTracking()
                    .Where(d => d.BranchId == branch && d.IssuedAt >= start && d.IssuedAt < end)
                    .Select(d => new
                    {
                        d.Prefix, d.No, d.IssuedAt, Customer = d.Customer != null ? d.Customer.Name : "Walk-in customer", Cashier = d.IssuedBy!.Name,
                        Lines = d.Items.Count, Quantity = d.Items.Sum(i => i.Quantity), d.Total, d.Status, d.Order!.InvoiceNo,
                        Paid = d.Order.Payments.Sum(p => (decimal?)p.Amount) ?? 0m,
                    }).ToListAsync(ct);
                rows.AddRange(receipts.Select(d => new DocumentRowDto("DR", $"{d.Prefix}-{d.No:D6}", d.IssuedAt, d.Customer, d.Cashier, d.Lines, d.Quantity, d.Total,
                    d.Status == DrStatus.Billed ? "Paid" : d.Status == DrStatus.Cancelled ? "—" : d.Paid > 0m ? "Part paid" : "Unpaid",
                    d.Status.ToString(), d.InvoiceNo is { } n ? InvoiceNumber.Format(n) : null)));
            }

            return Results.Ok(rows.OrderByDescending(r => r.At).ToList());
        });

        // The till sessions of the period, as the BIR readings list them. An open one is an internal X, a closed one an internal Z.
        app.MapGet("/api/reports/internal-readings", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.DrManage);
            if (error is not null) return error;
            var (_, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);
            return Results.Ok(await db.Shifts.AsNoTracking()
                .Where(s => s.BranchId == me!.BranchId && s.OpenedAt < end && (s.ClosedAt == null || s.ClosedAt >= start))
                .OrderByDescending(s => s.OpenedAt)
                .Select(s => new ReportEndpoints.ShiftRowDto(s.Id, s.Associate!.Name, s.OpenedAt, s.ClosedAt, s.Status))
                .ToListAsync(ct));
        });

        // One till session with sales invoices and delivery receipts. It starts afresh with each till, like the BIR readings, and it
        // reads no BIR counter. Delivery receipts belong to the session of the cashier who issued them, between open and close.
        app.MapGet("/api/reports/internal-readings/{id:int}", async (int id, string? docs, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.DrManage);
            if (error is not null) return error;
            var shift = await db.Shifts.AsNoTracking().Include(s => s.Associate).Include(s => s.Branch)
                .SingleOrDefaultAsync(s => s.Id == id && s.BranchId == me!.BranchId, ct);
            if (shift is null) return Results.NotFound();

            var end = shift.ClosedAt ?? DateTime.UtcNow;
            var mine = db.DeliveryReceipts.AsNoTracking().Where(d => d.BranchId == shift.BranchId);
            var issued = await mine.Where(d => d.IssuedById == shift.AssociateId && d.IssuedAt >= shift.OpenedAt && d.IssuedAt < end).OrderBy(d => d.No).ToListAsync(ct);
            var billed = await mine.Where(d => d.Status == DrStatus.Billed && d.BilledAt >= shift.OpenedAt && d.BilledAt < end).Select(d => d.Total).ToListAsync(ct);
            var cancelled = await mine.Where(d => d.Status == DrStatus.Cancelled && d.CancelledAt >= shift.OpenedAt && d.CancelledAt < end).Select(d => d.Total).ToListAsync(ct);
            var outstanding = await mine.Where(d => d.Status == DrStatus.Open).Select(d => new { d.Total, d.IssuedAt }).ToListAsync(ct);
            var stillOpen = issued.Where(d => d.Status == DrStatus.Open).ToList();
            var now = DateTime.UtcNow;

            var si = await ReportEndpoints.Reading(db, shift, ct);
            var dr = new DrReadingBlock(
                issued.Count, issued.Sum(d => d.Total), issued.FirstOrDefault()?.Number, issued.LastOrDefault()?.Number,
                billed.Count, billed.Sum(), stillOpen.Count, stillOpen.Sum(d => d.Total), cancelled.Count, cancelled.Sum(),
                outstanding.Count, outstanding.Sum(d => d.Total), outstanding.Count == 0 ? 0 : outstanding.Max(d => (int)(now - d.IssuedAt).TotalDays));

            return Results.Ok(new InternalShiftReadingDto(si, dr, docs is "si" or "dr" ? docs : "both", si.Figures.Sales + dr.OpenValue));
        });
    }
}

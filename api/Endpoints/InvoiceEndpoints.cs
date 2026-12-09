using System.Security.Claims;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// The BIR sales invoice: printing and reprinting it, the setup an admin edits (wording, and each terminal's PTU / MIN /
/// serial number), and the report of every invoice issued.
/// </summary>
public static class InvoiceEndpoints
{
    public sealed record TemplateInput(string? Title, string? OperatedBy, string? FooterText, bool ShowLogo, bool ShowCashier,
        bool ShowTerminal, bool ShowSoldTo, bool ShowVatBreakdown, bool ShowWithholding, bool AutoPrint,
        string? BusinessStyle = null, string? SupplierName = null, string? SupplierAddress = null, string? SupplierTin = null,
        string? AccreditationNo = null, DateOnly? AccreditationIssued = null, DateOnly? AccreditationValidUntil = null, bool ShowSupplier = true);

    public sealed record TerminalInput(string? Address, string? PtuNumber, DateOnly? PtuDateIssued, string? MachineId,
        string? SerialNumber, int? NextInvoiceNo);

    internal sealed record TerminalDto(int BranchId, string Name, string TerminalCode, string Address, string PtuNumber,
        DateOnly? PtuDateIssued, string MachineId, string SerialNumber, int NextInvoiceNo, bool Locked, string BirBranchCode = "00000");

    internal sealed record SetupDto(InvoiceTemplate Template, List<TerminalDto> Terminals);

    internal sealed record InvoiceRowDto(string Order, string Invoice, DateTime PaidAt, string Cashier, string Terminal, string SoldTo,
        string Tin, string Tenders, decimal Gross, decimal Discount, decimal Vatable, decimal Tax, decimal Exempt, decimal Total,
        string Status, int Prints);

    public static void MapInvoiceEndpoints(this IEndpointRouteBuilder app)
    {
        // Opening an invoice to print it. The first time is the original; every later time is marked REPRINT with its date and time.
        app.MapPost("/api/invoices/{number}/print", async (string number, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.RegisterUse, Perm.CounterUse, Perm.AuditView, Perm.OrdersView);
            if (error is not null) return error;

            var order = await OrderEndpoints.Load(db, o => o.Number == number && o.BranchId == me!.BranchId, ct);
            if (order is null) return Results.NotFound();
            // A voided invoice still prints, marked VOID: its number stays in the books.
            if (order.Status != OrderStatus.Completed && !(order.Status == OrderStatus.Cancelled && order.InvoiceNo is not null))
                return Results.Problem("Only a paid order has an invoice.", statusCode: StatusCodes.Status409Conflict);

            var now = DateTime.UtcNow;
            await db.Orders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(s => s
                .SetProperty(o => o.InvoicePrints, o => o.InvoicePrints + 1)
                .SetProperty(o => o.InvoiceLastPrintedAt, now), ct);
            var prints = await db.Orders.Where(o => o.Id == order.Id).Select(o => o.InvoicePrints).SingleAsync(ct);
            var reprint = prints > 1;
            AuditLog.Add(db, user, reprint ? "InvoiceReprinted" : "InvoicePrinted", "Order", order.Number, null,
                new { Invoice = order.InvoiceNo, prints });
            await db.SaveChangesAsync(ct);

            var template = await db.InvoiceTemplates.AsNoTracking().SingleAsync(t => t.Id == 1, ct);
            var current = Invoices.Snapshot(await BusinessSettings.Load(db, ct), template, order.Branch!);
            return Results.Ok(Invoices.Build(order, current, reprint, now));
        });

        var setup = app.MapGroup("/api/invoice-setup");

        setup.MapGet("", async (AppDb db, CancellationToken ct) =>
        {
            var issued = (await db.Orders.AsNoTracking().Where(o => o.InvoiceNo != null).Select(o => o.BranchId).Distinct().ToListAsync(ct)).ToHashSet();
            var counters = await db.Counters.AsNoTracking().Where(c => c.Key.StartsWith("invoice:")).ToDictionaryAsync(c => c.Key, c => c.Value, ct);
            var terminals = (await db.Branches.AsNoTracking().OrderBy(b => b.Name).ToListAsync(ct))
                .Select(b => new TerminalDto(b.Id, b.Name, b.TerminalCode, b.Address, b.PtuNumber, b.PtuDateIssued, b.MachineId,
                    b.SerialNumber, counters.GetValueOrDefault($"invoice:{b.Id}") + 1, issued.Contains(b.Id), b.BirBranchCode))
                .ToList();
            return Results.Ok(new SetupDto(await db.InvoiceTemplates.AsNoTracking().SingleAsync(t => t.Id == 1, ct), terminals));
        });

        setup.MapPut("/template", async (TemplateInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.SettingsManage);
            if (error is not null) return error;

            var title = req.Title?.Trim() ?? "";
            var footer = req.FooterText?.Trim() ?? "";
            if (title.Length is 0 or > 60 || footer.Length > 250 || (req.OperatedBy?.Length ?? 0) > 160)
                return Results.Problem("A title (up to 60 letters) is required; the footer may be up to 250 and the operator line 160.",
                    statusCode: StatusCodes.Status400BadRequest);

            var t = await db.InvoiceTemplates.SingleAsync(x => x.Id == 1, ct);
            if ((req.BusinessStyle?.Length ?? 0) > 160 || (req.SupplierName?.Length ?? 0) > 160 || (req.SupplierAddress?.Length ?? 0) > 250
                || (req.SupplierTin?.Length ?? 0) > 30 || (req.AccreditationNo?.Length ?? 0) > 60)
                return Results.Problem("One of the supplier or accreditation fields is too long.", statusCode: StatusCodes.Status400BadRequest);

            var old = new { t.Title, t.OperatedBy, t.FooterText, t.ShowLogo, t.ShowCashier, t.ShowTerminal, t.ShowSoldTo, t.ShowVatBreakdown, t.ShowWithholding, t.AutoPrint,
                t.BusinessStyle, t.SupplierName, t.SupplierAddress, t.SupplierTin, t.AccreditationNo, t.AccreditationIssued, t.AccreditationValidUntil };
            (t.Title, t.OperatedBy, t.FooterText) = (title, req.OperatedBy?.Trim() ?? "", footer);
            (t.ShowLogo, t.ShowCashier, t.ShowTerminal, t.ShowSoldTo, t.ShowVatBreakdown, t.ShowWithholding, t.AutoPrint) =
                (req.ShowLogo, req.ShowCashier, req.ShowTerminal, req.ShowSoldTo, req.ShowVatBreakdown, req.ShowWithholding, req.AutoPrint);
            (t.BusinessStyle, t.SupplierName, t.SupplierAddress, t.SupplierTin, t.AccreditationNo) =
                (req.BusinessStyle?.Trim() ?? "", req.SupplierName?.Trim() ?? "", req.SupplierAddress?.Trim() ?? "", req.SupplierTin?.Trim() ?? "", req.AccreditationNo?.Trim() ?? "");
            (t.AccreditationIssued, t.AccreditationValidUntil) = (req.AccreditationIssued, req.AccreditationValidUntil);
            t.ShowSupplier = req.ShowSupplier;
            AuditLog.Add(db, user, "InvoiceTemplateUpdated", "InvoiceTemplate", "1", old, req);
            await db.SaveChangesAsync(ct);
            return Results.Ok(t);
        });

        setup.MapPut("/terminals/{branchId:int}", async (int branchId, TerminalInput req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.SettingsManage);
            if (error is not null) return error;

            var b = await db.Branches.SingleOrDefaultAsync(x => x.Id == branchId, ct);
            if (b is null) return Results.NotFound();
            if ((req.Address?.Length ?? 0) > 250 || (req.PtuNumber?.Length ?? 0) > 60 || (req.MachineId?.Length ?? 0) > 60 || (req.SerialNumber?.Length ?? 0) > 60)
                return Results.Problem("One of the fields is too long.", statusCode: StatusCodes.Status400BadRequest);

            var key = $"invoice:{b.Id}";
            if (req.NextInvoiceNo is { } next)
            {
                if (next is < 1 or > InvoiceNumber.Max)
                    return Results.Problem($"The next invoice number must be between 1 and {InvoiceNumber.Max}.", statusCode: StatusCodes.Status400BadRequest);
                var counter = await db.Counters.AsNoTracking().Where(c => c.Key == key).Select(c => (int?)c.Value).SingleOrDefaultAsync(ct) ?? 0;
                // The sequence is the BIR's: once a branch has issued an invoice the numbering is never set again.
                if (next != counter + 1)
                {
                    if (await db.Orders.AnyAsync(o => o.BranchId == b.Id && o.InvoiceNo != null, ct))
                        return Results.Problem("This terminal has already issued invoices, so its numbering can't be changed.", statusCode: StatusCodes.Status409Conflict);
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"IF EXISTS (SELECT 1 FROM Counters WHERE [Key] = {key}) UPDATE Counters SET [Value] = {next - 1} WHERE [Key] = {key} ELSE INSERT INTO Counters ([Key], [Value]) VALUES ({key}, {next - 1})", ct);
                }
            }

            var old = new { b.Address, b.PtuNumber, b.PtuDateIssued, b.MachineId, b.SerialNumber };
            (b.Address, b.PtuNumber, b.PtuDateIssued, b.MachineId, b.SerialNumber) =
                (req.Address?.Trim() ?? "", req.PtuNumber?.Trim() ?? "", req.PtuDateIssued, req.MachineId?.Trim() ?? "", req.SerialNumber?.Trim() ?? "");
            AuditLog.Add(db, user, "InvoiceTerminalUpdated", "Branch", b.Id.ToString(), old, req);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Every invoice in the period, oldest first, with what to hand to the BIR: its VAT split and how often it was printed.
        app.MapGet("/api/reports/invoices", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (settings, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);

            var rows = await db.Orders.AsNoTracking()
                .Where(o => o.BranchId == me!.BranchId && o.Status == OrderStatus.Completed && o.PaidAt >= start && o.PaidAt < end)
                .OrderBy(o => o.PaidAt)
                .Select(o => new
                {
                    o.Number, o.ReceiptNumber, o.InvoiceNo, PaidAt = o.PaidAt!.Value, o.InvoicePrints,
                    Cashier = o.Payments.OrderByDescending(p => p.Id).Select(p => p.ReceivedBy!.Name).FirstOrDefault() ?? o.Associate!.Name,
                    Terminal = o.Branch!.TerminalCode,
                    o.HolderName, o.HolderTin, CustomerName = o.Customer != null ? o.Customer.Name : "", CustomerTin = o.Customer != null ? o.Customer.Tin : "",
                    o.Subtotal, o.Discount, o.Tax, o.Total, o.PromoDiscount, o.SpecialCode, o.SpecialDiscount, o.SpecialVatExempt, o.VatAdjustment,
                    Exempt = o.Lines.Where(l => l.TaxRate == 0m && !l.ZeroRated).Sum(l => (decimal?)(l.Quantity * l.UnitPrice - l.PromoDiscount)) ?? 0m,
                    Zero = o.Lines.Where(l => l.TaxRate == 0m && l.ZeroRated).Sum(l => (decimal?)(l.Quantity * l.UnitPrice - l.PromoDiscount)) ?? 0m,
                    Tenders = o.Payments.Select(p => new { p.Method, p.MethodName, p.Amount }).ToList(),
                    Returned = db.ReturnRequests.Any(r => r.OrderId == o.Id && r.Status == ReturnStatus.Approved),
                })
                .ToListAsync(ct);

            return Results.Ok(rows.Select(r =>
            {
                var split = SalesMath.Summarise(
                    [new SaleRow("", r.Number, r.PaidAt, "", "", r.Subtotal, r.Discount, r.Tax, r.Total, r.Exempt, r.PromoDiscount,
                        r.SpecialCode, r.SpecialDiscount, r.SpecialVatExempt, r.VatAdjustment, r.Zero)],
                    0m, [], settings.PricesIncludeTax);
                return new InvoiceRowDto(r.Number, r.InvoiceNo is { } n ? InvoiceNumber.Format(n) : r.ReceiptNumber ?? r.Number, r.PaidAt,
                    r.Cashier, r.Terminal, r.HolderName ?? r.CustomerName, r.HolderTin ?? r.CustomerTin,
                    string.Join(", ", r.Tenders.Select(t => $"{Payment.Label(t.Method, t.MethodName)} {t.Amount:0.00}")), r.Subtotal, r.Discount, split.Vatable, r.Tax,
                    split.Exempt, r.Total, r.Returned ? "Returned" : "Issued", r.InvoicePrints);
            }).ToList());
        });
    }
}

using System.Security.Claims;
using System.Text;
using System.Text.Json;
using IlawAtbp.Api.Data;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// The BIR backend reports (RMO 24-2023): the electronic journal (invoices, X and Z readings, voids and cancels in one list, with a
/// daily text file), the BIR sales summary (one row per Z-reading), the daily sales summary, the statutory discount books and
/// the cancel report. Read-only, for the caller's branch; the invoice number is the 9-digit sales invoice number throughout.
/// </summary>
public static class BirReportEndpoints
{
    /// <summary>One paid sale as the BIR reports list it.</summary>
    internal sealed record InvRow(string Order, string Invoice, int Reset, DateTime PaidAt, string Cashier, string Terminal, string Customer,
        string? SpecialCode, string? HolderName, string? HolderId, string? HolderTin, decimal Subtotal, decimal Discount, decimal Tax,
        decimal Total, decimal Vatable, decimal Exempt, decimal Zero, decimal VatAdjustment, decimal SpecialDiscount, bool SpecialVatExempt,
        string Tenders, decimal Cash, decimal EWallet, decimal Card, decimal Payments, int Prints);

    internal sealed record DailyRowDto(string Date, DateTime PaidAt, string Order, string Invoice, string Reset, decimal TotalSales, decimal Discount,
        decimal VatAmount, decimal Vatable, decimal NetValue);

    internal sealed record BookRowDto(DateTime PaidAt, string Order, string Invoice, string Reset, string HolderName, string HolderIdNumber, string? HolderTin,
        string Category, decimal TotalSale, decimal VatAmount, decimal VatExemptSales, decimal Vatable, decimal Discount, decimal NetSales);

    /// <summary>One line of the electronic journal. Blank text / null where the entry has no such figure.</summary>
    internal sealed record JournalRow
    {
        public string Id { get; init; } = "";
        public string Transaction { get; init; } = "";
        public DateTime At { get; init; }
        public string ReportDate { get; init; } = "";
        public string ReportTime { get; init; } = "";
        public DateTime? StartDate { get; init; }
        public DateTime? EndDate { get; init; }
        public string Cashier { get; init; } = "";
        public string Terminal { get; init; } = "";
        public string Invoice { get; init; } = "";
        public string BegInvoice { get; init; } = "";
        public string EndInvoice { get; init; } = "";
        public string InvoiceReset { get; init; } = "";
        public string VoidNo { get; init; } = "";
        public string BegVoid { get; init; } = "";
        public string EndVoid { get; init; } = "";
        public string VoidReset { get; init; } = "";
        public string CancelNo { get; init; } = "";
        public string BegCancel { get; init; } = "";
        public string EndCancel { get; init; } = "";
        public string CancelReset { get; init; } = "";
        public string ZCounter { get; init; } = "";
        public string ZReset { get; init; } = "";
        public decimal? ResAccum { get; init; }
        public decimal? PrevAccum { get; init; }
        public decimal SalesForTheDay { get; init; }
        public decimal Vatable { get; init; }
        public decimal Vat { get; init; }
        public decimal Exempt { get; init; }
        public decimal ZeroRated { get; init; }
        public decimal Gross { get; init; }
        public decimal LessDiscount { get; init; }
        public decimal LessVatAdjustment { get; init; }
        public decimal NetOfVat { get; init; }
        public decimal Net { get; init; }
        public decimal Voided { get; init; }
        public decimal Cancelled { get; init; }
        public decimal Sc { get; init; }
        public decimal Pwd { get; init; }
        public decimal Naac { get; init; }
        public decimal Mov { get; init; }
        public decimal Sp { get; init; }
        public string Status { get; init; } = "";
        public decimal? OpeningFund { get; init; }
        public decimal? CashInDrawer { get; init; }
        public decimal CashPayment { get; init; }
        public decimal EWalletPayment { get; init; }
        public decimal CreditCardPayment { get; init; }
        public decimal LessWithdrawal { get; init; }
        public decimal TotalPayments { get; init; }
        public decimal? ShortOver { get; init; }
        public string Order { get; init; } = "";
        /// <summary>The Z-reading or X-reading (till) this line is, so the screen can reprint its slip.</summary>
        public int? ZId { get; init; }
        public int? XShiftId { get; init; }
    }

    /// <summary>The rows a report screen shows (after its filter and search), as written by the screen: text, numbers (money) or blanks.</summary>
    public sealed record XlsxRequest(string? Title, List<string>? Headers, List<List<JsonElement>>? Rows);

    const int MaxSheetRows = 100_000;

        static string No(int? n) => n is { } v ? InvoiceNumber.Format(v) : "";
    static string Reset(int? n) => n is { } v ? InvoiceNumber.FormatReset(v) : "";

    static int ResetOf(string? json)
    {
        if (json is null) return 0;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("resetCounter", out var v) && v.TryGetInt32(out var n) ? n : 0;
        }
        catch (JsonException) { return 0; }
    }

    /// <summary>Every paid sale in the period, oldest first, with what the BIR books ask for.</summary>
    internal static async Task<List<InvRow>> Sold(AppDb db, int branch, DateTime start, DateTime end, bool inclusive, CancellationToken ct)
    {
        var rows = await db.Orders.AsNoTracking()
            .Where(o => o.BranchId == branch && o.Status == OrderStatus.Completed && o.PaidAt >= start && o.PaidAt < end)
            .OrderBy(o => o.PaidAt)
            .Select(o => new
            {
                o.Number, o.ReceiptNumber, o.InvoiceNo, o.InvoiceJson, o.InvoicePrints, PaidAt = o.PaidAt!.Value,
                Cashier = o.Payments.OrderByDescending(p => p.Id).Select(p => p.ReceivedBy!.Name).FirstOrDefault() ?? o.Associate!.Name,
                Terminal = o.Branch!.TerminalCode,
                Customer = o.Customer != null ? o.Customer.Name : "",
                o.SpecialCode, o.HolderName, o.HolderIdNumber, o.HolderTin, o.Subtotal, o.Discount, o.Tax, o.Total, o.PromoDiscount,
                o.SpecialDiscount, o.SpecialVatExempt, o.VatAdjustment,
                Exempt = o.Lines.Where(l => l.TaxRate == 0m && !l.ZeroRated).Sum(l => (decimal?)(l.Quantity * l.UnitPrice - l.PromoDiscount)) ?? 0m,
                Zero = o.Lines.Where(l => l.TaxRate == 0m && l.ZeroRated).Sum(l => (decimal?)(l.Quantity * l.UnitPrice - l.PromoDiscount)) ?? 0m,
                Tenders = o.Payments.Select(p => new { p.Method, p.MethodName, p.Amount }).ToList(),
            })
            .ToListAsync(ct);

        return rows.Select(r =>
        {
            var one = SalesMath.Summarise(
                [new SaleRow("", r.Number, r.PaidAt, "", "", r.Subtotal, r.Discount, r.Tax, r.Total, r.Exempt, r.PromoDiscount,
                    r.SpecialCode, r.SpecialDiscount, r.SpecialVatExempt, r.VatAdjustment, r.Zero)], 0m, [], inclusive);
            decimal Of(Func<TenderMethod, bool> pick) => r.Tenders.Where(t => pick(t.Method)).Sum(t => t.Amount);
            return new InvRow(r.Number, r.InvoiceNo is { } n ? InvoiceNumber.Format(n) : r.ReceiptNumber ?? r.Number, ResetOf(r.InvoiceJson), r.PaidAt,
                r.Cashier, r.Terminal, r.Customer, r.SpecialCode, r.HolderName, r.HolderIdNumber, r.HolderTin, r.Subtotal, r.Discount, r.Tax, r.Total,
                one.Vatable, one.Exempt, one.ZeroRated, r.VatAdjustment, r.SpecialDiscount, r.SpecialVatExempt,
                string.Join(", ", r.Tenders.Select(t => $"{Payment.Label(t.Method, t.MethodName)} {t.Amount:0.00}")),
                Of(m => m == TenderMethod.Cash), Of(m => m is TenderMethod.GCash or TenderMethod.Maya), Of(m => m == TenderMethod.Card),
                r.Tenders.Sum(t => t.Amount), r.InvoicePrints);
        }).ToList();
    }

    public static void MapBirReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports");

        // BIR sales summary (Annex E-1): one row per end-of-day Z-reading in the period.
        group.MapGet("/bir", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, clock, _, _) = await ReportEndpoints.Period(db, from, to, ct);
            var first = from ?? to ?? clock.DateOf(DateTime.UtcNow);
            var last = to ?? first;
            if (last < first) (first, last) = (last, first);

            var zs = await db.ZReadings.AsNoTracking().Where(z => z.BranchId == me!.BranchId && z.BusinessDate >= first && z.BusinessDate <= last)
                .OrderBy(z => z.ZCounter).ToListAsync(ct);
            // shortcut: a few queries per Z-reading; fine for a month of daily closes, batch them if a year is slow.
            var rows = new List<ReportEndpoints.ReadingDto>();
            foreach (var z in zs)
                if (await ReportEndpoints.ReadingForDay(db, z, ct) is { } r) rows.Add(r);
            return Results.Ok(rows);
        });

        // Daily sales summary: one row per sales invoice, by day.
        group.MapGet("/daily", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (settings, clock, start, end) = await ReportEndpoints.Period(db, from, to, ct);
            var rows = await Sold(db, me!.BranchId, start, end, settings.PricesIncludeTax, ct);
            return Results.Ok(rows.Select(r => new DailyRowDto(clock.DateOf(r.PaidAt).ToString("yyyy-MM-dd"), r.PaidAt, r.Order, r.Invoice,
                InvoiceNumber.FormatReset(r.Reset), r.Total, r.Discount, r.Tax, r.Vatable, r.Total - r.Tax)).ToList());
        });

        // The statutory discount books (SC, PWD, NAAC, SP, MOV): one row per sale that gave the discount; a code gives one book.
        group.MapGet("/discounts", async (DateOnly? from, DateOnly? to, string? code, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (settings, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);
            var rows = await Sold(db, me!.BranchId, start, end, settings.PricesIncludeTax, ct);
            return Results.Ok(rows
                .Where(r => r.SpecialDiscount > 0m && (string.IsNullOrEmpty(code) || r.SpecialCode == code))
                .OrderBy(r => r.SpecialCode).ThenBy(r => r.PaidAt)
                .Select(r => new BookRowDto(r.PaidAt, r.Order, r.Invoice, InvoiceNumber.FormatReset(r.Reset), r.HolderName ?? "", r.HolderId ?? "", r.HolderTin,
                    r.SpecialCode!, r.Subtotal, r.SpecialVatExempt ? r.VatAdjustment : r.Tax, r.Exempt, r.Vatable, r.SpecialDiscount, r.Total))
                .ToList());
        });

        // Excel export of what a report screen shows. The screen sends the rows it already read (so the filter and search apply);
        // money arrives as numbers and stays numbers in the workbook.
        group.MapPost("/xlsx", async (XlsxRequest req, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (_, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            if (req.Headers is not { Count: > 0 } headers || req.Rows is null)
                return Results.Problem("There is nothing to export.", statusCode: StatusCodes.Status400BadRequest);
            if (req.Rows.Count > MaxSheetRows || headers.Count > 200)
                return Results.Problem("That is too much for one Excel sheet. Choose a shorter period.", statusCode: StatusCodes.Status400BadRequest);

            using var book = new XLWorkbook();
            var title = new string((req.Title ?? "Report").Where(c => !"[]:*?/\\".Contains(c)).Take(31).ToArray());
            var sheet = book.AddWorksheet(string.IsNullOrWhiteSpace(title) ? "Report" : title);
            for (var c = 0; c < headers.Count; c++)
            {
                var head = sheet.Cell(1, c + 1);
                head.Value = headers[c];
                head.Style.Font.Bold = true;
            }
            for (var r = 0; r < req.Rows.Count; r++)
                for (var c = 0; c < headers.Count && c < req.Rows[r].Count; c++)
                {
                    var value = req.Rows[r][c];
                    var cell = sheet.Cell(r + 2, c + 1);
                    switch (value.ValueKind)
                    {
                        case JsonValueKind.Number:
                            cell.Value = value.GetDecimal();
                            cell.Style.NumberFormat.Format = "#,##0.00";
                            break;
                        case JsonValueKind.String:
                            // Text stays text: an invoice number like 000000001 must keep its zeros, and a cell can never start a formula.
                            cell.SetValue(value.GetString() ?? "");
                            break;
                    }
                }
            sheet.Columns().AdjustToContents();
            sheet.SheetView.FreezeRows(1);

            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return Results.File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{(string.IsNullOrWhiteSpace(title) ? "report" : title)}.xlsx");
        });

        group.MapGet("/cancels", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await ReportEndpoints.Period(db, from, to, ct);
            return Results.Ok(await ReportEndpoints.Cancels(db, me!.BranchId, start, end, ct));
        });

        // Electronic journal: invoices, X and Z readings, voids and cancels in the period, oldest first. type = invoice|x|z|void|cancel, status = regular|discounted|void|cancel.
        group.MapGet("/journal", async (DateOnly? from, DateOnly? to, string? type, string? status, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (settings, clock, start, end) = await ReportEndpoints.Period(db, from, to, ct);
            var rows = await Journal(db, me!.BranchId, settings, clock, start, end, ct);
            if (!string.IsNullOrWhiteSpace(type))
                rows = rows.Where(r => string.Equals(r.Transaction, type == "x" ? "X-READ" : type == "z" ? "Z-READ" : type, StringComparison.OrdinalIgnoreCase)).ToList();
            if (!string.IsNullOrWhiteSpace(status))
                rows = rows.Where(r => string.Equals(r.Status, status, StringComparison.OrdinalIgnoreCase)).ToList();
            return Results.Ok(rows);
        });

        // The journal of one business day as a plain text file (RMO 24-2023: saved daily as a single .txt).
        group.MapGet("/journal/txt", async (DateOnly? date, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (settings, clock, start, end) = await ReportEndpoints.Period(db, date, date, ct);
            var day = date ?? clock.DateOf(DateTime.UtcNow);
            var branch = await db.Branches.AsNoTracking().SingleAsync(b => b.Id == me!.BranchId, ct);
            var rows = await Journal(db, me!.BranchId, settings, clock, start, end, ct);
            var text = await JournalText(db, branch, settings, clock, day, rows, ct);
            return Results.File(Encoding.UTF8.GetBytes(text), "text/plain; charset=utf-8", $"EJ-{branch.Code}-{day:yyyyMMdd}.txt");
        });
    }

    /// <summary>First and last number of a run, as text; blank when there is none.</summary>
    static (string Beg, string End) Span(IEnumerable<int?> numbers)
    {
        var list = numbers.Where(n => n is not null).Select(n => n!.Value).ToList();
        return list.Count == 0 ? ("", "") : (InvoiceNumber.Format(list.Min()), InvoiceNumber.Format(list.Max()));
    }

    static JournalRow FromReading(ReportEndpoints.ReadingDto r, BusinessClock clock, string begVoid, string endVoid, string voidReset,
        string begCancel, string endCancel, string cancelReset)
    {
        var f = r.Figures;
        decimal Tender(params string[] names) => r.Tenders.Where(t => names.Contains(t.Method)).Sum(t => t.Amount);
        decimal Code(string code) => f.Special.GetValueOrDefault(code);
        var at = r.ClosedAt ?? r.GeneratedAt;
        var local = clock.Local(at);
        return new JournalRow
        {
            Id = r.Kind == "Z" ? $"Z-{r.ZCounter:D6}" : $"X-{r.ShiftId}", Transaction = r.Kind == "Z" ? "Z-READ" : "X-READ",
            At = at, ReportDate = local.ToString("yyyy-MM-dd"), ReportTime = local.ToString("HH:mm:ss"), StartDate = r.OpenedAt, EndDate = r.ClosedAt,
            Cashier = r.Cashier, Terminal = r.Terminal, BegInvoice = r.BeginReceipt ?? "", EndInvoice = r.EndReceipt ?? "",
            BegVoid = begVoid, EndVoid = endVoid, VoidReset = voidReset, BegCancel = begCancel, EndCancel = endCancel, CancelReset = cancelReset,
            ZCounter = r.Kind == "Z" ? r.ZCounter?.ToString("D6") ?? "" : "", ZReset = r.Kind == "Z" ? InvoiceNumber.FormatReset(r.ResetCounter) : "",
            ResAccum = r.Kind == "Z" ? r.PresentAccumulated : null, PrevAccum = r.Kind == "Z" ? r.PreviousAccumulated : null,
            SalesForTheDay = f.Sales, Vatable = f.Vatable, Vat = f.Tax, Exempt = f.Exempt, ZeroRated = f.ZeroRated, Gross = f.Gross,
            LessDiscount = f.Discount + f.Special.Values.Sum(), LessVatAdjustment = f.VatAdjustment, NetOfVat = f.Sales - f.Tax, Net = f.NetSales,
            Voided = f.Voids, Cancelled = f.Cancels, Sc = Code("SC"), Pwd = Code("PWD"), Naac = Code("NAAC"), Mov = Code("MOV"), Sp = Code("SP"),
            Status = "REGULAR", OpeningFund = r.OpeningCash, CashInDrawer = r.ExpectedCash,
            CashPayment = Tender("Cash"), EWalletPayment = Tender("GCash", "Maya"), CreditCardPayment = Tender("Card"), LessWithdrawal = r.CashOut,
            TotalPayments = r.Tenders.Sum(t => t.Amount), ShortOver = r.Variance,
            ZId = r.ZId, XShiftId = r.Kind == "X" ? r.ShiftId : null,
        };
    }

    /// <summary>Everything the till recorded in the period, as journal lines oldest first.</summary>
    internal static async Task<List<JournalRow>> Journal(AppDb db, int branch, BusinessSettings settings, BusinessClock clock, DateTime start, DateTime end, CancellationToken ct)
    {
        var list = new List<JournalRow>();
        string Date(DateTime utc) => clock.Local(utc).ToString("yyyy-MM-dd");
        string Time(DateTime utc) => clock.Local(utc).ToString("HH:mm:ss");

        foreach (var r in await Sold(db, branch, start, end, settings.PricesIncludeTax, ct))
        {
            decimal Code(string c) => r.SpecialCode == c ? r.SpecialDiscount : 0m;
            list.Add(new JournalRow
            {
                Id = $"SI-{r.Invoice}", Transaction = "INVOICE", At = r.PaidAt, ReportDate = Date(r.PaidAt), ReportTime = Time(r.PaidAt),
                Cashier = r.Cashier, Terminal = r.Terminal, Invoice = r.Invoice, InvoiceReset = InvoiceNumber.FormatReset(r.Reset),
                SalesForTheDay = r.Total, Vatable = r.Vatable, Vat = r.Tax, Exempt = r.Exempt, ZeroRated = r.Zero, Gross = r.Subtotal,
                LessDiscount = r.Discount, LessVatAdjustment = r.VatAdjustment, NetOfVat = r.Total - r.Tax, Net = r.Total,
                Sc = Code("SC"), Pwd = Code("PWD"), Naac = Code("NAAC"), Mov = Code("MOV"), Sp = Code("SP"),
                Status = r.Discount > 0m || r.SpecialCode is not null ? "DISCOUNTED" : "REGULAR",
                CashPayment = r.Cash, EWalletPayment = r.EWallet, CreditCardPayment = r.Card, TotalPayments = r.Payments, Order = r.Order,
            });
        }

        var voids = await ReportEndpoints.Voids(db, branch, start, end, ct);
        foreach (var v in voids)
            list.Add(new JournalRow
            {
                Id = $"VOID-{v.VoidNo}", Transaction = "VOID", At = v.VoidedAt, ReportDate = Date(v.VoidedAt), ReportTime = Time(v.VoidedAt), Cashier = v.SoldBy, Invoice = v.Invoice,
                VoidNo = v.VoidNo, VoidReset = v.VoidReset, Voided = v.Total, Status = "VOID", Order = v.Order,
            });
        var cancels = await ReportEndpoints.Cancels(db, branch, start, end, ct);
        foreach (var c in cancels)
            list.Add(new JournalRow
            {
                Id = $"CAN-{c.CancelNo}", Transaction = "CANCEL", At = c.CancelledAt, ReportDate = Date(c.CancelledAt), ReportTime = Time(c.CancelledAt), Cashier = c.By,
                CancelNo = c.CancelNo, CancelReset = c.CancelReset, Cancelled = c.Total, Status = "CANCEL", Order = c.Order,
            });

        // X-readings: every till that closed (or is open) in the period; Z-readings: every day closed in it.
        var shifts = await db.Shifts.AsNoTracking().Include(s => s.Associate).Include(s => s.Branch)
            .Where(s => s.BranchId == branch && ((s.ClosedAt ?? DateTime.UtcNow) >= start && (s.ClosedAt ?? DateTime.UtcNow) < end)).ToListAsync(ct);
        foreach (var shift in shifts)
        {
            var r = await ReportEndpoints.Reading(db, shift, ct);
            var (bv, ev) = Span((await ReportEndpoints.Voids(db, branch, shift.OpenedAt, shift.ClosedAt ?? DateTime.UtcNow, ct)).Select(v => (int?)ParseNo(v.VoidNo)));
            var (bc, ec) = Span((await ReportEndpoints.Cancels(db, branch, shift.OpenedAt, shift.ClosedAt ?? DateTime.UtcNow, ct)).Select(c => (int?)ParseNo(c.CancelNo)));
            list.Add(FromReading(r, clock, bv, ev, voids.LastOrDefault()?.VoidReset ?? "", bc, ec, cancels.LastOrDefault()?.CancelReset ?? ""));
        }
        foreach (var z in await db.ZReadings.AsNoTracking().Where(z => z.BranchId == branch && z.ClosedAt >= start && z.ClosedAt < end).ToListAsync(ct))
            if (await ReportEndpoints.ReadingForDay(db, z, ct) is { } r)
            {
                var from = r.OpenedAt;
                var to = r.ClosedAt ?? r.GeneratedAt;
                var (bv, ev) = Span((await ReportEndpoints.Voids(db, branch, from, to.AddTicks(1), ct)).Select(v => (int?)ParseNo(v.VoidNo)));
                var (bc, ec) = Span((await ReportEndpoints.Cancels(db, branch, from, to.AddTicks(1), ct)).Select(c => (int?)ParseNo(c.CancelNo)));
                list.Add(FromReading(r, clock, bv, ev, "", bc, ec, ""));
            }

        return list.OrderBy(r => r.At).ThenBy(r => r.Id).ToList();
    }

    static int? ParseNo(string text) => int.TryParse(text, out var n) ? n : null;

    /// <summary>The day's journal as text: each invoice as it printed, each reading, void and cancel as a short block.</summary>
    static async Task<string> JournalText(AppDb db, Branch branch, BusinessSettings settings, BusinessClock clock, DateOnly day, List<JournalRow> rows, CancellationToken ct)
    {
        var sb = new StringBuilder();
        string Money(decimal v) => v.ToString("N2");
        string Stamp(DateTime utc) => clock.Local(utc).ToString("yyyy-MM-dd HH:mm:ss");
        sb.AppendLine($"ELECTRONIC JOURNAL  {settings.BusinessName}");
        sb.AppendLine($"{branch.Name}  Terminal {branch.TerminalCode}  Business date {day:yyyy-MM-dd}");
        sb.AppendLine(new string('=', 60));

        foreach (var row in rows)
        {
            sb.AppendLine();
            switch (row.Transaction)
            {
                case "INVOICE":
                    var order = await OrderEndpoints.Load(db, o => o.Number == row.Order && o.BranchId == branch.Id, ct);
                    if (order is null) { sb.AppendLine($"SALES INVOICE NO. {row.Invoice}  (missing)"); break; }
                    var template = await db.InvoiceTemplates.AsNoTracking().SingleAsync(t => t.Id == 1, ct);
                    var inv = Invoices.Build(order, Invoices.Snapshot(settings, template, branch), false, null);
                    var h = inv.Header;
                    sb.AppendLine(h.BusinessName);
                    sb.AppendLine(h.Address);
                    sb.AppendLine($"{(h.VatRegistered == false ? "NON VAT REG TIN" : "VAT REG TIN")}: {h.TaxId}-{h.BirBranchCode}  MIN: {h.MachineId}  S/N: {h.SerialNumber}");
                    sb.AppendLine($"{h.Title} NO. {inv.Number}   Reset counter {inv.ResetCounter}");
                    sb.AppendLine($"Cashier: {inv.Cashier}   Terminal: {h.Terminal}   {Stamp(inv.PaidAt)}");
                    foreach (var line in inv.Lines)
                        sb.AppendLine($"  {line.Quantity} x {line.Name} @ {Money(line.UnitPrice)}  {Money(line.Amount)}");
                    sb.AppendLine($"Total sales {Money(inv.TotalSales)}  Less VAT {Money(inv.LessVat)}  Net of VAT {Money(inv.NetOfVat)}");
                    sb.AppendLine($"Discount {inv.DiscountLabel} {Money(inv.DiscountValue)}  Add VAT {Money(inv.AddVat)}  AMOUNT DUE {Money(inv.AmountDue)}");
                    sb.AppendLine($"Received {Money(inv.AmountReceived)}  Change {Money(inv.Change)}  Paid by {inv.PaymentMethod}");
                    sb.AppendLine($"VATable {Money(inv.VatableSales)}  VAT {Money(inv.VatAmount)}  Zero-rated {Money(inv.ZeroRatedSales)}  VAT-exempt {Money(inv.VatExemptSales)}");
                    if (inv.SoldTo.Name != "" || inv.SoldTo.Tin != "" || inv.SoldTo.DiscountId != "")
                        sb.AppendLine($"Sold to: {inv.SoldTo.Name}  TIN {inv.SoldTo.Tin}  ID {inv.SoldTo.DiscountId}");
                    sb.AppendLine($"PTU NO: {h.PtuNumber}");
                    break;
                case "X-READ":
                case "Z-READ":
                    sb.AppendLine($"{row.Transaction}  {(row.Transaction == "Z-READ" ? "Z counter " + row.ZCounter + "  Reset " + row.ZReset : "")}");
                    sb.AppendLine($"Cashier {row.Cashier}  Terminal {row.Terminal}  {Stamp(row.StartDate ?? row.At)} to {Stamp(row.EndDate ?? row.At)}");
                    sb.AppendLine($"Invoices {row.BegInvoice} to {row.EndInvoice}   Voids {row.BegVoid} to {row.EndVoid}   Cancels {row.BegCancel} to {row.EndCancel}");
                    sb.AppendLine($"Gross {Money(row.Gross)}  Discounts {Money(row.LessDiscount)}  VAT adjustment {Money(row.LessVatAdjustment)}  Net {Money(row.Net)}");
                    sb.AppendLine($"VATable {Money(row.Vatable)}  VAT {Money(row.Vat)}  Exempt {Money(row.Exempt)}  Zero-rated {Money(row.ZeroRated)}  Voided {Money(row.Voided)}  Cancelled {Money(row.Cancelled)}");
                    sb.AppendLine($"SC {Money(row.Sc)}  PWD {Money(row.Pwd)}  NAAC {Money(row.Naac)}  MOV {Money(row.Mov)}  SP {Money(row.Sp)}");
                    sb.AppendLine($"Opening fund {Money(row.OpeningFund ?? 0)}  Cash {Money(row.CashPayment)}  E-wallet {Money(row.EWalletPayment)}  Card {Money(row.CreditCardPayment)}  Withdrawal {Money(row.LessWithdrawal)}  Total payments {Money(row.TotalPayments)}");
                    sb.AppendLine($"Cash in drawer {Money(row.CashInDrawer ?? 0)}  Short/over {Money(row.ShortOver ?? 0)}");
                    if (row.Transaction == "Z-READ") sb.AppendLine($"Prev. accumulated {Money(row.PrevAccum ?? 0)}  Present accumulated {Money(row.ResAccum ?? 0)}");
                    break;
                case "VOID":
                    sb.AppendLine($"VOID NO. {row.VoidNo}  Reset {row.VoidReset}  Order {row.Order}{(row.Invoice != "" ? "  Invoice " + row.Invoice : "")}  {Stamp(row.At)}  {row.Cashier}  Amount {Money(row.Voided)}");
                    break;
                default:
                    sb.AppendLine($"CANCEL NO. {row.CancelNo}  Reset {row.CancelReset}  Order {row.Order}  {Stamp(row.At)}  {row.Cashier}  Amount {Money(row.Cancelled)}");
                    break;
            }
            sb.AppendLine(new string('-', 60));
        }
        return sb.ToString();
    }
}

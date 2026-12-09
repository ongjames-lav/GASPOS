using System.Security.Claims;
using System.Text.Json;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api.Endpoints;

/// <summary>
/// Read-only reports for the caller's branch: sales, the BIR sales summary, X and Z readings, the
/// journal of receipts, voids, returns and stock. Periods are whole days in the business time zone.
/// </summary>
public static class ReportEndpoints
{
    internal sealed record TenderDto(string Method, int Count, decimal Amount);
    internal sealed record DayDto(DateOnly Date, int Receipts, decimal Gross, decimal Discount, decimal Sales);
    internal sealed record CategoryDto(string Category, int Quantity, decimal Amount);
    internal sealed record SellerDto(string Name, int Receipts, decimal Sales);
    internal sealed record SalesReportDto(SalesFigures Figures, List<DayDto> Days, List<TenderDto> Tenders,
        List<CategoryDto> Categories, List<SellerDto> Sellers);

    internal sealed record ShiftRowDto(int Id, string Cashier, DateTime OpenedAt, DateTime? ClosedAt, ShiftStatus Status);
    internal sealed record ReadingDto(int ShiftId, string Kind, int? ZCounter, string Branch, string Terminal, string Cashier,
        DateTime OpenedAt, DateTime? ClosedAt, DateTime GeneratedAt, string? BeginReceipt, string? EndReceipt,
        SalesFigures Figures, List<TenderDto> Tenders, decimal OpeningCash, decimal CashIn, decimal CashOut,
        decimal CashRefunds, decimal ExpectedCash, decimal? ActualCash, decimal? Variance,
        decimal PreviousAccumulated, decimal PresentAccumulated, int ResetCounter = 0, decimal Deposits = 0m,
        int? ZId = null, DateOnly? BusinessDate = null, bool Reprint = false, DateTime? PrintedAt = null,
        string? ManualInvoiceFrom = null, string? ManualInvoiceTo = null, string? Remarks = null, InvoiceSnapshot? Header = null,
        VoidDetailDto? VoidDetail = null);

    internal sealed record ZRowDto(int Id, int ZCounter, int ResetCounter, DateOnly BusinessDate, DateTime ClosedAt, string ClosedBy,
        decimal PrevAccum, decimal PresAccum, int Prints);

    internal sealed record JournalRowDto(string Receipt, string Order, DateTime PaidAt, string SoldBy, string Customer,
        decimal Gross, decimal Discount, decimal Vatable, decimal Tax, decimal Exempt, decimal Total, string Tenders);
    internal sealed record VoidRowDto(string Order, DateTime? SentAt, DateTime VoidedAt, string SoldBy, string Customer, int Items, decimal Total,
        string VoidNo = "", string VoidReset = "",
        string Invoice = "", string Reason = "", string ApprovedBy = "", string Slip = "", decimal Refunded = 0m, string RefundedAs = "", decimal RefundedCash = 0m);

    /// <summary>What the voids of a reading were: paid invoices (with what was handed back, in cash or otherwise) and unpaid tickets.</summary>
    internal sealed record VoidDetailDto(int PaidCount, decimal PaidTotal, decimal RefundedCash, decimal RefundedOther, int UnpaidCount, decimal UnpaidTotal,
        string? FirstVoidNo, string? LastVoidNo);
    internal sealed record CancelRowDto(string Order, DateTime CancelledAt, string By, string Customer, int Items, decimal Total, string CancelNo, string CancelReset);
    internal sealed record ReturnRowDto(string Number, string? Receipt, DateTime? ApprovedAt, string RaisedBy, string? ApprovedBy,
        ResolutionChannel Resolution, decimal Refund);

    internal sealed record DiscountRowDto(DateTime PaidAt, string HolderName, string HolderIdNumber, string? HolderTin,
        string Receipt, string Category, decimal TotalSale, decimal VatAmount, decimal VatExemptSales, decimal Discount, decimal NetSales);

    internal sealed record LowStockDto(string Sku, string Name, string Variant, string Category, int Quantity, string Aisle);
    internal sealed record OverStockDto(string Sku, string Name, string Variant, string Category, int Quantity, int Max, string Aisle);
    internal sealed record SlowMoverDto(string Sku, string Name, string Category, int OnHand, int Sold, DateTime? LastSold, decimal StockValue);
    internal sealed record MovementDto(DateTime At, string Kind, string Sku, string Name, string Variant, int Change,
        int? Before, int? After, string Reference, string By);
    internal sealed record TransferReportDto(string Number, string From, string To, string Status, int Units, int? ReceivedUnits, DateTime CreatedAt, DateTime? SentAt, DateTime? ReceivedAt);
    internal sealed record VarianceDto(DateTime At, string Sku, string Name, string Variant, int? Before, int After,
        int Variance, decimal Cost, decimal Value, string Reason, string By);

    public static void MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports");

        group.MapGet("/sales", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (settings, clock, start, end) = await Period(db, from, to, ct);
            return Results.Ok(await SalesReport(db, me!.BranchId, settings, clock, start, end, ct));
        });

        group.MapGet("/readings", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await Period(db, from, to, ct);

            var shifts = await db.Shifts.AsNoTracking()
                .Where(s => s.BranchId == me!.BranchId && s.OpenedAt < end && (s.ClosedAt == null || s.ClosedAt >= start))
                .OrderByDescending(s => s.OpenedAt)
                .Select(s => new ShiftRowDto(s.Id, s.Associate!.Name, s.OpenedAt, s.ClosedAt, s.Status))
                .ToListAsync(ct);
            return Results.Ok(shifts);
        });

        // An open shift reads as an X-reading, a closed one as its Z-reading.
        group.MapGet("/readings/{id:int}", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView, Perm.TillManage);
            if (error is not null) return error;
            var shift = await db.Shifts.AsNoTracking().Include(s => s.Associate).Include(s => s.Branch)
                .SingleOrDefaultAsync(s => s.Id == id && s.BranchId == me!.BranchId, ct);
            return shift is null ? Results.NotFound() : Results.Ok(await Reading(db, shift, ct));
        });

        // The end-of-day readings (Z) in the period, newest first; a till closed at the end of a shift is an X-reading (/readings).
        group.MapGet("/zreadings", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView, Perm.TillManage);
            if (error is not null) return error;
            var (_, clock, _, _) = await Period(db, from, to, ct);
            var today = clock.DateOf(DateTime.UtcNow);
            var first = from ?? to ?? today;
            var last = to ?? first;
            if (last < first) (first, last) = (last, first);
            return Results.Ok(await db.ZReadings.AsNoTracking()
                .Where(z => z.BranchId == me!.BranchId && z.BusinessDate >= first && z.BusinessDate <= last)
                .OrderByDescending(z => z.ZCounter)
                .Select(z => new ZRowDto(z.Id, z.ZCounter, z.ResetCounter, z.BusinessDate, z.ClosedAt, z.ClosedBy!.Name, z.PrevAccum, z.PresAccum, z.Prints))
                .ToListAsync(ct));
        });

        group.MapGet("/zreadings/{id:int}", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView, Perm.TillManage);
            if (error is not null) return error;
            var z = await db.ZReadings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.BranchId == me!.BranchId, ct);
            return z is null || await ReadingForDay(db, z, ct) is not { } reading ? Results.NotFound() : Results.Ok(reading);
        });

        // Opening the slip to print it. The first time is the original; every later time says REPRINT with its date and time.
        group.MapPost("/zreadings/{id:int}/print", async (int id, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView, Perm.TillManage);
            if (error is not null) return error;
            var z = await db.ZReadings.SingleOrDefaultAsync(x => x.Id == id && x.BranchId == me!.BranchId, ct);
            if (z is null) return Results.NotFound();
            z.Prints++;
            z.LastPrintedAt = DateTime.UtcNow;
            AuditLog.Add(db, user, z.Prints > 1 ? "ZReadingReprinted" : "ZReadingPrinted", "ZReading", z.Id.ToString(), null, new { z.ZCounter, z.Prints });
            await db.SaveChangesAsync(ct);
            return await ReadingForDay(db, z, ct) is { } reading ? Results.Ok(reading) : Results.NotFound();
        });

        group.MapGet("/voids", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await Period(db, from, to, ct);
            return Results.Ok(await Voids(db, me!.BranchId, start, end, ct));
        });

        group.MapGet("/returns", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await Period(db, from, to, ct);
            return Results.Ok(await Returns(db, me!.BranchId, start, end, ct));
        });

        group.MapGet("/stock/low", async (int? threshold, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            // A typed threshold applies to every product; left blank, each product's own minimum does (else the business default).
            var limit = Math.Clamp(threshold ?? 0, 0, 1_000_000);

            // shortcut: a variant's count is compared with its product's minimum; keep a minimum per variant if that proves too blunt.
            var rows = await db.Inventory.AsNoTracking()
                .Where(i => i.BranchId == me!.BranchId && i.Product!.IsActive
                    && (threshold != null ? i.Quantity <= limit : i.Quantity < (db.BranchStockLevels.Where(l => l.BranchId == i.BranchId && l.ProductId == i.ProductId).Select(l => l.MinStock).FirstOrDefault() ?? i.Product.MinStock ?? ProductEndpoints.LowStock + 1)))
                .OrderBy(i => i.Quantity).ThenBy(i => i.Product!.Name)
                .Select(i => new { i.Product!.Sku, i.Product.Name, i.Variant, i.Product.Category, i.Quantity, i.Aisle })
                .ToListAsync(ct);
            return Results.Ok(rows.Select(r => new LowStockDto(r.Sku, r.Name, ProductEndpoints.VariantLabel(r.Variant), r.Category, r.Quantity, r.Aisle)).ToList());
        });

        // Stock above the product's own maximum (products with no maximum are never listed).
        group.MapGet("/stock/over", async (AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;

            var rows = await db.Inventory.AsNoTracking()
                .Select(i => new
                {
                    i.BranchId, i.Quantity, i.Variant, i.Aisle, i.Product!.Sku, i.Product.Name, i.Product.Category, i.Product.IsActive,
                    Max = db.BranchStockLevels.Where(l => l.BranchId == i.BranchId && l.ProductId == i.ProductId).Select(l => l.MaxStock).FirstOrDefault() ?? i.Product.MaxStock,
                })
                .Where(i => i.BranchId == me!.BranchId && i.IsActive && i.Max != null && i.Quantity > i.Max)
                .OrderByDescending(i => i.Quantity - i.Max!.Value).ThenBy(i => i.Name)
                .Select(i => new { i.Sku, i.Name, i.Variant, i.Category, i.Quantity, Max = i.Max!.Value, i.Aisle })
                .ToListAsync(ct);
            return Results.Ok(rows.Select(r => new OverStockDto(r.Sku, r.Name, ProductEndpoints.VariantLabel(r.Variant), r.Category, r.Quantity, r.Max, r.Aisle)).ToList());
        });

        // What is on the shelf and has sold least in the last N days; never-sold stock first.
        group.MapGet("/stock/slow", async (int? days, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var branch = me!.BranchId;
            var since = DateTime.UtcNow.AddDays(-Math.Clamp(days ?? 90, 1, 3650));

            var onHand = await db.Inventory.AsNoTracking()
                .Where(i => i.BranchId == branch && i.Product!.IsActive && i.Quantity > 0)
                .GroupBy(i => new { i.ProductId, i.Product!.Sku, i.Product.Name, i.Product.Category, i.Product.Cost })
                .Select(g => new { g.Key.ProductId, g.Key.Sku, g.Key.Name, g.Key.Category, g.Key.Cost, Quantity = g.Sum(i => i.Quantity) })
                .ToListAsync(ct);
            var sold = await db.OrderLines.AsNoTracking()
                .Where(l => l.Order!.BranchId == branch && l.Order.Status == OrderStatus.Completed)
                .Select(l => new { l.ProductId, l.Quantity, l.Order!.PaidAt })
                // One pass with a conditional sum; a filtered Sum inside the group becomes a correlated subquery per product.
                .GroupBy(l => l.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    Recent = g.Sum(l => l.PaidAt >= since ? l.Quantity : 0),
                    Last = g.Max(l => l.PaidAt),
                })
                .ToDictionaryAsync(s => s.ProductId, ct);

            return Results.Ok(onHand
                .Select(p => new SlowMoverDto(p.Sku, p.Name, p.Category, p.Quantity,
                    sold.GetValueOrDefault(p.ProductId)?.Recent ?? 0, sold.GetValueOrDefault(p.ProductId)?.Last, p.Quantity * p.Cost))
                .OrderBy(p => p.Sold).ThenByDescending(p => p.StockValue)
                .Take(200).ToList());
        });

        group.MapGet("/stock/movements", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await Period(db, from, to, ct);
            var branch = me!.BranchId;

            var sold = await db.OrderLines.AsNoTracking()
                .Where(l => l.Order!.BranchId == branch && l.Order.Status == OrderStatus.Completed && l.Order.PaidAt >= start && l.Order.PaidAt < end)
                .Select(l => new { At = l.Order!.PaidAt!.Value, l.Product!.Sku, l.Product.Name, l.Options, l.Quantity, Receipt = l.Order.ReceiptNumber, By = l.Order.Associate!.Name })
                .ToListAsync(ct);
            var adjusted = await Adjustments(db, branch, start, end, ct);

            // Stock sent to another branch, what arrived from one, and what came back when a transfer was cancelled.
            var lines = db.StockTransferLines.AsNoTracking();
            var sentOut = await lines.Where(l => l.Transfer!.FromBranchId == branch && l.Transfer.SentAt >= start && l.Transfer.SentAt < end)
                .Select(l => new { At = l.Transfer!.SentAt!.Value, l.Product!.Sku, l.Product.Name, l.Options, l.SentQty, l.Transfer.Number, Other = l.Transfer.To!.Name, By = l.Transfer.SentBy!.Name }).ToListAsync(ct);
            var cameIn = await lines.Where(l => l.Transfer!.ToBranchId == branch && l.ReceivedQty > 0 && l.Transfer.ReceivedAt >= start && l.Transfer.ReceivedAt < end)
                .Select(l => new { At = l.Transfer!.ReceivedAt!.Value, l.Product!.Sku, l.Product.Name, l.Options, Qty = l.ReceivedQty!.Value, l.Transfer.Number, Other = l.Transfer.From!.Name, By = l.Transfer.ReceivedBy!.Name }).ToListAsync(ct);
            var cameBack = await lines.Where(l => l.Transfer!.FromBranchId == branch && l.Transfer.Status == TransferStatus.Cancelled && l.Transfer.SentAt != null && l.Transfer.CancelledAt >= start && l.Transfer.CancelledAt < end)
                .Select(l => new { At = l.Transfer!.CancelledAt!.Value, l.Product!.Sku, l.Product.Name, l.Options, l.SentQty, l.Transfer.Number, Other = l.Transfer.To!.Name }).ToListAsync(ct);

            return Results.Ok(sold
                .Select(s => new MovementDto(s.At, "Sale", s.Sku, s.Name, ProductEndpoints.VariantLabel(s.Options), -s.Quantity, null, null, s.Receipt ?? "", s.By))
                .Concat(adjusted.Select(a => new MovementDto(a.At, "Count", a.Sku, a.Name, a.Variant, a.Variance, a.Before, a.After, a.Reason, a.By)))
                .Concat(sentOut.Select(s => new MovementDto(s.At, "Transfer out", s.Sku, s.Name, ProductEndpoints.VariantLabel(s.Options), -s.SentQty, null, null, $"{s.Number} to {s.Other}", s.By)))
                .Concat(cameIn.Select(s => new MovementDto(s.At, "Transfer in", s.Sku, s.Name, ProductEndpoints.VariantLabel(s.Options), s.Qty, null, null, $"{s.Number} from {s.Other}", s.By)))
                .Concat(cameBack.Select(s => new MovementDto(s.At, "Transfer cancelled", s.Sku, s.Name, ProductEndpoints.VariantLabel(s.Options), s.SentQty, null, null, $"{s.Number} (was to {s.Other})", "")))
                .OrderByDescending(m => m.At).ToList());
        });

        // Transfers to and from this branch that were created in the period.
        group.MapGet("/stock/transfers", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await Period(db, from, to, ct);
            var branch = me!.BranchId;
            return Results.Ok(await db.StockTransfers.AsNoTracking()
                .Where(t => (t.FromBranchId == branch || (t.ToBranchId == branch && t.Status != TransferStatus.Draft)) && t.CreatedAt >= start && t.CreatedAt < end)
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => new TransferReportDto(t.Number, t.From!.Name, t.To!.Name, t.Status.ToString(), t.Lines.Sum(l => l.SentQty),
                    t.Lines.Sum(l => l.ReceivedQty), t.CreatedAt, t.SentAt, t.ReceivedAt))
                .ToListAsync(ct));
        });

        // Every manual count: what the system said, what was counted, and what the difference is worth at cost.
        group.MapGet("/stock/variance", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (me, error) = await Authz.RequireAsync(db, user, ct, Perm.AuditView);
            if (error is not null) return error;
            var (_, _, start, end) = await Period(db, from, to, ct);
            return Results.Ok(await Adjustments(db, me!.BranchId, start, end, ct));
        });
    }

    /// <summary>The sales report for one branch and period; the branch's own report and head office's use the same figures.</summary>
    internal static async Task<SalesReportDto> SalesReport(AppDb db, int branch, BusinessSettings settings, BusinessClock clock, DateTime start, DateTime end, CancellationToken ct)
    {
        var sales = await Sales(db, branch, start, end, ct);
        var figures = SalesMath.Summarise(sales, (await Returns(db, branch, start, end, ct)).Sum(r => r.Refund),
            (await Voids(db, branch, start, end, ct)).Select(v => v.Total).ToList(), settings.PricesIncludeTax);

        var days = sales.GroupBy(s => clock.DateOf(s.PaidAt)).OrderBy(g => g.Key)
            .Select(g => new DayDto(g.Key, g.Count(), g.Sum(s => s.Subtotal), g.Sum(s => s.Discount), g.Sum(s => s.Total)))
            .ToList();
        var categories = await db.OrderLines.AsNoTracking()
            .Where(l => l.Order!.BranchId == branch && l.Order.Status == OrderStatus.Completed && l.Order.PaidAt >= start && l.Order.PaidAt < end)
            .GroupBy(l => l.Product!.Category)
            .Select(g => new CategoryDto(g.Key, g.Sum(l => l.Quantity), g.Sum(l => l.Quantity * l.UnitPrice - l.PromoDiscount)))
            .ToListAsync(ct);
        var sellers = sales.GroupBy(s => s.SoldBy)
            .Select(g => new SellerDto(g.Key, g.Count(), g.Sum(s => s.Total))).OrderByDescending(s => s.Sales).ToList();

        return new SalesReportDto(figures, days,
            await Tenders(db.Payments.Where(p => p.Order!.BranchId == branch && p.ReceivedAt >= start && p.ReceivedAt < end), ct),
            categories.OrderByDescending(c => c.Amount).ToList(), sellers);
    }

    internal static async Task<(BusinessSettings Settings, BusinessClock Clock, DateTime Start, DateTime End)> Period(
        AppDb db, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var settings = await BusinessSettings.Load(db, ct);
        var clock = BusinessClock.For(settings);
        var today = clock.DateOf(DateTime.UtcNow);
        var first = from ?? to ?? today;
        var last = to ?? first;
        if (last < first) (first, last) = (last, first);
        var (start, end) = clock.Days(first, last);
        return (settings, clock, start, end);
    }

    /// <summary>Paid sales oldest first. A sale's <see cref="SaleRow.Receipt"/> is its 9-digit sales invoice number (the old REC- number for a sale made before invoices).</summary>
    internal static async Task<List<SaleRow>> Sales(AppDb db, int branch, DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.Orders.AsNoTracking()
            .Where(o => o.BranchId == branch && o.Status == OrderStatus.Completed && o.PaidAt >= start && o.PaidAt < end)
            .OrderBy(o => o.PaidAt)
            .Select(o => new
            {
                o.InvoiceNo, o.ReceiptNumber, o.Number, PaidAt = o.PaidAt!.Value, SoldBy = o.Associate!.Name,
                Customer = o.Customer != null ? o.Customer.Name : "", o.Subtotal, o.Discount, o.Tax, o.Total,
                Exempt = o.Lines.Where(l => l.TaxRate == 0m && !l.ZeroRated).Sum(l => (decimal?)(l.Quantity * l.UnitPrice - l.PromoDiscount)) ?? 0m,
                o.PromoDiscount, o.SpecialCode, o.SpecialDiscount, o.SpecialVatExempt, o.VatAdjustment,
                Zero = o.Lines.Where(l => l.TaxRate == 0m && l.ZeroRated).Sum(l => (decimal?)(l.Quantity * l.UnitPrice - l.PromoDiscount)) ?? 0m,
            })
            .ToListAsync(ct);
        return rows.Select(o => new SaleRow(o.InvoiceNo is { } n ? InvoiceNumber.Format(n) : o.ReceiptNumber ?? o.Number, o.Number, o.PaidAt, o.SoldBy,
            o.Customer, o.Subtotal, o.Discount, o.Tax, o.Total, o.Exempt, o.PromoDiscount, o.SpecialCode, o.SpecialDiscount,
            o.SpecialVatExempt, o.VatAdjustment, o.Zero)).ToList();
    }

    // A void is a ticket cancelled after it reached the counter; a draft thrown away on the floor is not one.
    internal static Task<List<VoidRowDto>> Voids(AppDb db, int branch, DateTime start, DateTime end, CancellationToken ct) =>
        db.Orders.AsNoTracking()
            .Where(o => o.BranchId == branch && o.Status == OrderStatus.Cancelled && !o.StockTaken && (o.SentAt != null || o.InvoiceNo != null) && o.UpdatedAt >= start && o.UpdatedAt < end)
            .OrderBy(o => o.UpdatedAt)
            .Select(o => new { o.Number, o.SentAt, o.UpdatedAt, By = o.Associate!.Name, Customer = o.Customer != null ? o.Customer.Name : "",
                Items = o.Lines.Sum(l => l.Quantity), o.Total, o.VoidNo, o.VoidReset, o.InvoiceNo, o.VoidReason, o.VoidApprovedBy,
                Pay = o.Payments.Select(p => new { p.Method, p.MethodName, p.Amount }).ToList() })
            .ToListAsync(ct)
            .ContinueWith(t => t.Result.Select(o => new VoidRowDto(o.Number, o.SentAt, o.UpdatedAt, o.By, o.Customer, o.Items, o.Total,
                o.VoidNo is { } n ? InvoiceNumber.Format(n) : "", o.VoidReset is { } r ? InvoiceNumber.FormatReset(r) : "",
                o.InvoiceNo is { } inv ? InvoiceNumber.Format(inv) : "", o.VoidReason ?? "", o.VoidApprovedBy ?? "", o.InvoiceNo != null ? o.Number : "",
                o.Pay.Sum(p => p.Amount), string.Join(", ", o.Pay.Select(p => Payment.Label(p.Method, p.MethodName) + " " + p.Amount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture))),
                o.Pay.Where(p => p.Method == TenderMethod.Cash).Sum(p => p.Amount))).ToList(), ct);

    internal static VoidDetailDto VoidDetail(IReadOnlyCollection<VoidRowDto> v)
    {
        var paid = v.Where(x => x.Invoice != "").ToList();
        var unpaid = v.Where(x => x.Invoice == "").ToList();
        return new VoidDetailDto(paid.Count, paid.Sum(x => x.Total), paid.Sum(x => x.RefundedCash), paid.Sum(x => x.Refunded - x.RefundedCash),
            unpaid.Count, unpaid.Sum(x => x.Total), v.FirstOrDefault()?.VoidNo, v.LastOrDefault()?.VoidNo);
    }

    /// <summary>A draft, held order or quote cancelled before it reached the counter. Only those that took a cancel number (since the numbering began).</summary>
    internal static Task<List<CancelRowDto>> Cancels(AppDb db, int branch, DateTime start, DateTime end, CancellationToken ct) =>
        db.Orders.AsNoTracking()
            .Where(o => o.BranchId == branch && o.Status == OrderStatus.Cancelled && o.CancelNo != null && o.UpdatedAt >= start && o.UpdatedAt < end)
            .OrderBy(o => o.UpdatedAt)
            .Select(o => new { o.Number, o.UpdatedAt, By = o.Associate!.Name, Customer = o.Customer != null ? o.Customer.Name : "",
                Items = o.Lines.Sum(l => l.Quantity), o.Total, o.CancelNo, o.CancelReset })
            .ToListAsync(ct)
            .ContinueWith(t => t.Result.Select(o => new CancelRowDto(o.Number, o.UpdatedAt, o.By, o.Customer, o.Items, o.Total,
                InvoiceNumber.Format(o.CancelNo!.Value), InvoiceNumber.FormatReset(o.CancelReset ?? 0))).ToList(), ct);

    internal static Task<List<ReturnRowDto>> Returns(AppDb db, int branch, DateTime start, DateTime end, CancellationToken ct) =>
        db.ReturnRequests.AsNoTracking()
            .Where(r => r.Order!.BranchId == branch && r.Status == ReturnStatus.Approved && r.ApprovedAt >= start && r.ApprovedAt < end)
            .OrderBy(r => r.ApprovedAt)
            .Select(r => new ReturnRowDto(r.Number, r.Order!.ReceiptNumber, r.ApprovedAt, r.Associate!.Name,
                r.ApprovedBy != null ? r.ApprovedBy.Name : null, r.Resolution, r.Lines.Sum(l => (decimal?)l.LineRefund) ?? 0m))
            .ToListAsync(ct);

    internal static async Task<List<TenderDto>> Tenders(IQueryable<Payment> payments, CancellationToken ct) =>
        (await payments.AsNoTracking().Where(p => p.Order!.Status != OrderStatus.Cancelled).GroupBy(p => new { p.Method, p.MethodName })
            .Select(g => new { g.Key.Method, g.Key.MethodName, Count = g.Count(), Amount = g.Sum(p => p.Amount) }).ToListAsync(ct))
        .Select(t => new TenderDto(Payment.Label(t.Method, t.MethodName), t.Count, t.Amount)).OrderByDescending(t => t.Amount).ToList();

    internal static async Task<ReadingDto> Reading(AppDb db, Shift shift, CancellationToken ct)
    {
        var settings = await BusinessSettings.Load(db, ct);
        var end = shift.ClosedAt ?? DateTime.UtcNow;
        var sales = await Sales(db, shift.BranchId, shift.OpenedAt, end, ct);
        var returns = (await Returns(db, shift.BranchId, shift.OpenedAt, end, ct)).Sum(r => r.Refund);
        var voidRows = await Voids(db, shift.BranchId, shift.OpenedAt, end, ct);
        var voids = voidRows.Select(v => v.Total).ToList();
        var cancels = (await Cancels(db, shift.BranchId, shift.OpenedAt, end, ct)).Select(c => c.Total).ToList();
        var cash = await TillEndpoints.BuildReadingAsync(db, shift, ct);

        var paid = db.Orders.Where(o => o.BranchId == shift.BranchId && o.Status == OrderStatus.Completed);
        var previous = await paid.Where(o => o.PaidAt < shift.OpenedAt).SumAsync(o => (decimal?)o.Total, ct) ?? 0m;
        // A shift, open or closed, reads as an X-reading; the Z-reading is the end-of-day one (ReadingForDay).
        return new ReadingDto(shift.Id, "X", null, shift.Branch?.Name ?? "", shift.Branch?.TerminalCode ?? "",
            shift.Associate?.Name ?? "", shift.OpenedAt, shift.ClosedAt, DateTime.UtcNow,
            sales.FirstOrDefault()?.Receipt, sales.LastOrDefault()?.Receipt,
            SalesMath.Summarise(sales, returns, voids, settings.PricesIncludeTax, cancels),
            await Tenders(db.Payments.Where(p => p.ShiftId == shift.Id), ct),
            cash.OpeningCash, cash.CashIn, cash.CashOut, cash.CashRefunds, cash.ExpectedCash, shift.ActualCash, shift.Variance,
            previous, previous + sales.Sum(s => s.Total), Deposits: cash.Deposits, Header: await HeaderFor(db, settings, shift.Branch, ct),
            VoidDetail: VoidDetail(voidRows));
    }

    /// <summary>The invoice header (registered name, TIN with branch code, MIN, serial number, PTU) the reading slips print too.</summary>
    static async Task<InvoiceSnapshot?> HeaderFor(AppDb db, BusinessSettings settings, Branch? branch, CancellationToken ct) =>
        branch is null ? null : Invoices.Snapshot(settings, await db.InvoiceTemplates.AsNoTracking().SingleAsync(t => t.Id == 1, ct), branch);

    /// <summary>
    /// The end-of-day Z-reading: every till that closed into it, with the accumulated total and counters frozen on the record.
    /// Cash is the first till's opening float plus what moved in each till; short/over adds up across the tills.
    /// </summary>
    internal static async Task<ReadingDto?> ReadingForDay(AppDb db, ZReading z, CancellationToken ct)
    {
        var settings = await BusinessSettings.Load(db, ct);
        var shifts = await db.Shifts.AsNoTracking().Where(s => s.ZReadingId == z.Id).OrderBy(s => s.OpenedAt).ToListAsync(ct);
        if (shifts.Count == 0) return null;
        var branch = await db.Branches.AsNoTracking().SingleAsync(b => b.Id == z.BranchId, ct);
        var start = shifts.Min(s => s.OpenedAt);
        var end = shifts.Max(s => s.ClosedAt!.Value).AddTicks(1);
        var ids = shifts.Select(s => (int?)s.Id).ToList();

        var sales = await Sales(db, z.BranchId, start, end, ct);
        var returns = (await Returns(db, z.BranchId, start, end, ct)).Sum(r => r.Refund);
        var voidRows = await Voids(db, z.BranchId, start, end, ct);
        var voids = voidRows.Select(v => v.Total).ToList();
        var cancels = (await Cancels(db, z.BranchId, start, end, ct)).Select(c => c.Total).ToList();
        var cash = new List<TillEndpoints.ShiftReadingDto>();
        foreach (var shift in shifts) cash.Add(await TillEndpoints.BuildReadingAsync(db, shift, ct));

        var opening = shifts[0].OpeningCash;
        var expected = opening + shifts.Sum(s => s.ExpectedCash - s.OpeningCash);
        var variance = shifts.Sum(s => s.Variance ?? 0m);
        var cashier = await db.Associates.AsNoTracking().Where(a => a.Id == z.ClosedById).Select(a => a.Name).FirstOrDefaultAsync(ct) ?? "";

        return new ReadingDto(shifts[0].Id, "Z", z.ZCounter, branch.Name, branch.TerminalCode, cashier, start, end.AddTicks(-1), DateTime.UtcNow,
            sales.FirstOrDefault()?.Receipt, sales.LastOrDefault()?.Receipt,
            SalesMath.Summarise(sales, returns, voids, settings.PricesIncludeTax, cancels),
            await Tenders(db.Payments.Where(p => ids.Contains(p.ShiftId)), ct),
            opening, cash.Sum(c => c.CashIn), cash.Sum(c => c.CashOut), cash.Sum(c => c.CashRefunds), expected, expected + variance, variance,
            z.PrevAccum, z.PresAccum, z.ResetCounter, cash.Sum(c => c.Deposits),
            z.Id, z.BusinessDate, z.Prints > 1, z.LastPrintedAt, z.ManualInvoiceFrom, z.ManualInvoiceTo, z.Remarks,
            await HeaderFor(db, settings, branch, ct), VoidDetail(voidRows));
    }

    /// <summary>Manual stock counts at this branch, from the audit rows the stock endpoint writes.</summary>
    static async Task<List<VarianceDto>> Adjustments(AppDb db, int branch, DateTime start, DateTime end, CancellationToken ct)
    {
        var events = await (
            from e in db.AuditEvents.AsNoTracking()
            join a in db.Associates on e.ActorAssociateId equals (int?)a.Id
            where e.Action == "StockAdjusted" && a.BranchId == branch && e.CreatedAt >= start && e.CreatedAt < end
            orderby e.CreatedAt descending
            select new { e.CreatedAt, e.EntityId, e.OldValuesJson, e.NewValuesJson, e.Reason, a.Name }
        ).ToListAsync(ct);

        var ids = events.Select(e => int.TryParse(e.EntityId, out var id) ? id : 0).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id.ToString(), p => new { p.Sku, p.Name, p.Cost }, ct);

        return events.Select(e =>
        {
            var (variant, before) = Count(e.OldValuesJson);
            var after = Count(e.NewValuesJson).Quantity ?? 0;
            var product = products.GetValueOrDefault(e.EntityId ?? "");
            var variance = after - (before ?? 0);
            return new VarianceDto(e.CreatedAt, product?.Sku ?? "", product?.Name ?? $"Product {e.EntityId}",
                ProductEndpoints.VariantLabel(variant), before, after, variance,
                product?.Cost ?? 0m, variance * (product?.Cost ?? 0m), e.Reason ?? "", e.Name);
        }).ToList();
    }

    static (string Variant, int? Quantity) Count(string? json)
    {
        if (json is null) return ("", null);
        var root = JsonDocument.Parse(json).RootElement;
        var variant = root.TryGetProperty("variant", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        int? quantity = root.TryGetProperty("quantity", out var q) && q.ValueKind == JsonValueKind.Number ? q.GetInt32() : null;
        return (variant, quantity);
    }
}

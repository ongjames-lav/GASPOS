using System.Text.Json;
using IlawAtbp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

/// <summary>The BIR sales invoice number: nine digits with leading zeros (RMO 24-2023), running per branch.</summary>
public static class InvoiceNumber
{
    public const int Max = 999_999_999;

    public static string Format(int number) => number.ToString("D9");

    public static string FormatReset(int reset) => reset.ToString("D4");

    /// <summary>
    /// What a counter value means as an invoice number: past the ninth digit the series starts again at 1, and the
    /// terminal's reset counter goes up by one (the order's "reset counter" that advances when the digits run out).
    /// </summary>
    public static (int Number, bool Wrapped) Resolve(int taken) => taken > Max ? (1, true) : (taken, false);
}

/// <summary>
/// How the invoice read when it was issued. Kept on the order so a reprint never shows a later edit
/// (a new address, another PTU) on an old invoice.
/// </summary>
public sealed record InvoiceSnapshot(
    string Title, string BusinessName, string OperatedBy, string Branch, string Address, string Phone,
    string TaxIdLabel, string TaxId, string TaxLabel, string Terminal, string MachineId, string SerialNumber,
    string PtuNumber, DateOnly? PtuDateIssued, int ResetCounter, string FooterText, string LogoUrl, bool PricesIncludeTax,
    bool ShowLogo, bool ShowCashier, bool ShowTerminal, bool ShowSoldTo, bool ShowVatBreakdown, bool ShowWithholding,
    bool? VatRegistered = null, string BirBranchCode = "",
    string BusinessStyle = "", string SupplierName = "", string SupplierAddress = "", string SupplierTin = "",
    string AccreditationNo = "", DateOnly? AccreditationIssued = null, DateOnly? AccreditationValidUntil = null, bool ShowSupplier = true);

public sealed record InvoiceLine(string Name, string Details, decimal Quantity, decimal UnitPrice, decimal Amount, string Unit = "PC");

/// <summary>Who the sale is to. Blank fields print as lines to write on, as on the parking invoice.</summary>
public sealed record InvoiceSoldTo(string Name, string Tin, string Address, string DiscountId);

/// <summary>
/// Everything an invoice prints, worked out here so the web only draws it. The "Less VAT" and "Net of VAT" lines are the
/// tax inside what was charged; <see cref="DiscountFirst"/> puts the discount ahead of them on an ordinary discounted sale
/// so the lines read top to bottom, while a VAT-exempt claim (SC, PWD ...) keeps the order of the parking invoice.
/// </summary>
public sealed record InvoiceDto(
    InvoiceSnapshot Header, string Number, bool Legacy, bool Valid, string OrderNumber, string ResetCounter, string Cashier,
    DateTime PaidAt, IReadOnlyList<InvoiceLine> Lines,
    decimal TotalSales, decimal LessVat, decimal NetOfVat, string DiscountLabel, decimal DiscountValue, decimal AddVat,
    decimal Withholding, decimal AmountDue, decimal AmountReceived, decimal Change, string PaymentMethod, bool DiscountFirst,
    decimal VatableSales, decimal VatAmount, decimal ZeroRatedSales, decimal VatExemptSales,
    InvoiceSoldTo SoldTo, int PointsEarned, bool Reprint, DateTime? PrintedAt, string? Card = null, int? PointsBalance = null,
    bool Voided = false, string? VoidReason = null, IReadOnlyList<InvoiceTender>? Tenders = null);

/// <summary>One tender of a sale and the amount of the bill it paid (the cash change is not in it).</summary>
public sealed record InvoiceTender(string Label, decimal Amount, decimal Tendered = 0m, decimal Change = 0m);

public static class Invoices
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static InvoiceSnapshot Snapshot(BusinessSettings s, InvoiceTemplate t, Branch b) => new(
        t.Title, s.BusinessName, t.OperatedBy, b.Name, string.IsNullOrWhiteSpace(b.Address) ? s.Address : b.Address, s.Phone,
        string.IsNullOrWhiteSpace(s.TaxIdLabel) ? "TAX ID" : s.TaxIdLabel, s.TaxId, string.IsNullOrWhiteSpace(s.TaxLabel) ? "VAT" : s.TaxLabel,
        b.TerminalCode, b.MachineId, b.SerialNumber, b.PtuNumber, b.PtuDateIssued, b.InvoiceReset, string.IsNullOrWhiteSpace(b.FooterText) ? t.FooterText : b.FooterText, s.LogoUrl,
        s.PricesIncludeTax, t.ShowLogo, t.ShowCashier, t.ShowTerminal, t.ShowSoldTo, t.ShowVatBreakdown, t.ShowWithholding,
        s.VatRegistered, b.BirBranchCode, t.BusinessStyle, t.SupplierName, t.SupplierAddress, t.SupplierTin,
        t.AccreditationNo, t.AccreditationIssued, t.AccreditationValidUntil, t.ShowSupplier);

    /// <summary>
    /// Takes the branch's next invoice number and freezes how the invoice reads. Called as the order settles, so a number
    /// goes to a paid sale and nothing else. Saved by the caller's SaveChanges.
    /// </summary>
    public static async Task IssueAsync(AppDb db, Order order, BusinessSettings settings, CancellationToken ct)
    {
        var branch = await db.Branches.SingleAsync(b => b.Id == order.BranchId, ct);
        var key = $"invoice:{branch.Id}";
        // The counter row first, so taking a number never has to save the order half-way (AppDb.NextValueAsync would).
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"IF NOT EXISTS (SELECT 1 FROM Counters WHERE [Key] = {key}) INSERT INTO Counters ([Key], [Value]) VALUES ({key}, 0)", ct);

        var (number, wrapped) = InvoiceNumber.Resolve(await db.NextValueAsync(key, ct));
        if (wrapped)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Counters SET [Value] = 1 WHERE [Key] = {key}", ct);
            branch.InvoiceReset++;
        }

        var template = await db.InvoiceTemplates.AsNoTracking().SingleAsync(t => t.Id == 1, ct);
        order.InvoiceNo = number;
        order.InvoiceJson = JsonSerializer.Serialize(Snapshot(settings, template, branch), Json);
    }

    /// <summary>
    /// The invoice for a paid order. <paramref name="current"/> stands in for the snapshot on a sale made before invoices
    /// existed. The order needs its lines (with products), payments (with who took them), customer and associate loaded.
    /// </summary>
    public static InvoiceDto Build(Order o, InvoiceSnapshot current, bool reprint, DateTime? printedAt)
    {
        var legacy = o.InvoiceNo is null;
        var h = o.InvoiceJson is { } json ? JsonSerializer.Deserialize<InvoiceSnapshot>(json, Json)! : current;
        var inclusive = h.PricesIncludeTax;
        var exemptClaim = o.SpecialDiscount > 0m && o.SpecialVatExempt;
        var lines = o.Lines.OrderBy(l => l.Id).ToList();

        // The same split the BIR reports use, so an invoice and the Z-reading can't disagree.
        var split = SalesMath.Summarise(
            [new SaleRow(o.ReceiptNumber ?? o.Number, o.Number, o.PaidAt ?? DateTime.UtcNow, "", "", o.Subtotal, o.Discount, o.Tax, o.Total,
                lines.Where(l => l.TaxRate == 0m && !l.ZeroRated).Sum(l => l.Quantity * l.UnitPrice - l.PromoDiscount), o.PromoDiscount,
                o.SpecialCode, o.SpecialDiscount, o.SpecialVatExempt, o.VatAdjustment,
                lines.Where(l => l.TaxRate == 0m && l.ZeroRated).Sum(l => l.Quantity * l.UnitPrice - l.PromoDiscount))],
            0m, [], inclusive);

        var label = o.SpecialDiscount > 0m
            ? $"{o.SpecialCode} {o.SpecialPercent:0.##}%"
            : string.Join(", ", o.Promotions.Select(p => p.Name).Concat(o.TradeDiscountPercent > 0m ? [$"{o.TradeDiscountPercent:0.##}% discount"] : []));

        var cash = o.Payments.Where(p => p.Method == TenderMethod.Cash);
        var holder = o.SpecialCode is null ? null : o.HolderName;
        var number = legacy ? o.ReceiptNumber ?? o.Number : InvoiceNumber.Format(o.InvoiceNo!.Value);

        return new InvoiceDto(
            h, number, legacy, h.TaxId != "" && h.PtuNumber != "" && h.MachineId != "", o.Number, InvoiceNumber.FormatReset(h.ResetCounter),
            o.Payments.OrderBy(p => p.Id).LastOrDefault()?.ReceivedBy?.Name ?? o.Associate?.Name ?? "", o.PaidAt ?? DateTime.UtcNow,
            lines.Select(l => new InvoiceLine(l.FuelName ?? l.Product?.Name ?? "", Mappers.OrderLineDetails(l),
                l.FuelLiters ?? l.Quantity, l.FuelPricePerLiter ?? l.UnitPrice, l.Quantity * l.UnitPrice, l.UnitCode)).ToList(),
            o.Subtotal,
            exemptClaim ? o.VatAdjustment : inclusive ? o.Tax : 0m,
            exemptClaim ? o.Subtotal - o.VatAdjustment : inclusive ? o.Total - o.Tax : o.Subtotal - o.Discount,
            label, o.Discount, inclusive ? 0m : o.Tax, 0m,
            o.Total,
            cash.Sum(p => p.Tendered) + o.Payments.Where(p => p.Method != TenderMethod.Cash).Sum(p => p.Amount),
            o.Payments.Sum(p => p.ChangeGiven),
            string.Join(", ", o.Payments.Select(p => Payment.Label(p.Method, p.MethodName).ToUpperInvariant()).Distinct()),
            !exemptClaim && o.Discount > 0m,
            split.Vatable, split.Tax, split.ZeroRated, split.Exempt,
            new InvoiceSoldTo(holder ?? o.Customer?.Name ?? "", (o.HolderTin ?? o.Customer?.Tin) ?? "", o.Customer?.Address ?? "", o.HolderIdNumber ?? ""),
            o.PointsEarned, reprint, printedAt, o.CardLast4, o.PointsBalance,
            o.Status == OrderStatus.Cancelled && o.InvoiceNo is not null, o.VoidReason,
            o.Payments.OrderBy(p => p.Id).Select(p => new InvoiceTender(Payment.Label(p.Method, p.MethodName).ToUpperInvariant(), p.Amount,
                p.Method == TenderMethod.Cash ? p.Tendered : 0m, p.Method == TenderMethod.Cash ? p.ChangeGiven : 0m)).ToList());
    }
}

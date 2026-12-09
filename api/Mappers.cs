using Microsoft.EntityFrameworkCore;
using IlawAtbp.Api.Data;

namespace IlawAtbp.Api;

/// <summary>Entity to DTO projection. Kept in one place so the wire shape stays consistent.</summary>
public static class Mappers
{
    public static BranchDto Branch(Branch b) =>
        new(b.Id, b.Code, b.Name, b.City, b.TerminalCode, b.PickupPoint);

    public static AssociateDto Associate(Associate a, string mode, IReadOnlyList<string>? permissions = null) =>
        new(a.Id, a.EmployeeCode, a.Name, a.RoleDef?.Name ?? a.Role.ToString(), a.RoleId, a.BranchId, a.Branch?.Name ?? "", mode, a.IsActive,
            a.Username, Passwords.NeedsPassword(a), permissions ?? []);

    /// <summary>The signed-in view: the role's name and everything it allows, which the web uses to show the right pages.</summary>
    public static async Task<AssociateDto> AssociateAsync(AppDb db, Associate a, string mode, CancellationToken ct)
    {
        a.RoleDef ??= await db.Roles.AsNoTracking().SingleAsync(r => r.Id == a.RoleId, ct);
        return Associate(a, mode, await Authz.OfRoleAsync(db, a.RoleId, ct));
    }

    /// <summary>An admin-listed staff record has no session "mode" of its own.</summary>
    public static AssociateDto Staff(Associate a) => Associate(a, mode: "");

    // ------------------------------------------------------------ products

    public static ProductSummaryDto ProductSummary(Product p) =>
        new(p.Id, p.Sku, p.Name, p.Category, p.Price, p.ImageUrl, p.RoomList().ToList());

    public static ProductDetailDto ProductDetail(Product p, int branchId, bool clientMode) => new(
        p.Id, p.Sku, p.Name, p.Category, p.Price, p.ImageUrl,
        p.Barcode, p.Unit,
        p.Attributes.OrderBy(a => a.Sort).Select(a => new ProductAttributeDto(a.Name, a.Value, a.InCompare)).ToList(),
        p.Options.OrderBy(o => o.Sort).Select(o => new ProductOptionDto(o.Name, o.ValueList().ToList())).ToList(),
        p.RoomList().ToList(),
        p.Inventory.Any(i => i.BranchId == branchId && i.Quantity > 0),
        // Staff see every branch, theirs first. Clients get only their own branch's shelf location, with count and name hidden.
        // Clients get one row (the shelf to walk to), never a per-variant breakdown.
        (clientMode ? p.Inventory.Where(i => i.BranchId == branchId).OrderBy(i => i.Variant).Take(1) : p.Inventory)
            .OrderBy(i => i.BranchId == branchId ? 0 : 1).ThenBy(i => i.BranchId).ThenBy(i => i.Variant)
            .Select(i => clientMode
                ? new StockDto(i.BranchId, "", 0, i.Aisle, i.ZoneId, i.PinX, i.PinY, "")
                : new StockDto(i.BranchId, i.Branch?.Name ?? "", i.Quantity, i.Aisle, i.ZoneId, i.PinX, i.PinY,
                    string.Join(" • ", Catalogue.Decode(i.Variant).Select(c => c.Value))))
            .ToList(),
        p.Description);

    // ------------------------------------------------------------ orders

    public static OrderMoneyDto Money(Order o) =>
        // The VAT figure is disclosed from the total, so net merchandise is total less VAT.
        new(o.Subtotal, o.Discount, o.Total - o.Tax, o.Tax, o.Total, o.Total == o.Subtotal - o.Discount, o.PromoDiscount);

    public static OrderCustomerDto OrderCustomer(Order o) =>
        o.Customer is null
            ? new OrderCustomerDto(null, "Walk-in customer", "", 0m)
            : new OrderCustomerDto(o.Customer.Id, o.Customer.Name, o.Customer.Group?.Name ?? "", o.Customer.TradeDiscountPercent);

    public static OrderSummaryDto OrderSummary(Order o) => new(
        o.Number,
        o.Status,
        OrderCustomer(o),
        Money(o),
        o.Lines.Count,
        o.Lines.Sum(l => l.Quantity),
        o.Fulfillment,
        o.Associate?.Name ?? "",
        o.CreatedAt,
        o.SentAt,
        o.ValidUntil,
        o.ReceiptNumber,
        Pick(o),
        o.DrNumber,
        o.CardLast4);

    public static OrderLineDto OrderLine(OrderLine l) => new(
        l.Id,
        l.ProductId,
        l.Product?.Sku ?? "",
        l.FuelName ?? l.Product?.Name ?? "",
        l.Product?.ImageUrl ?? "",
        l.Quantity,
        l.UnitPrice,
        Math.Round(l.UnitPrice * l.Quantity, 2, MidpointRounding.AwayFromZero),
        Choices(l.Options),
        OrderLineDetails(l),
        l.PromoDiscount,
        l.BackorderQty,
        l.PickedQty, l.UnitCode, l.FuelDeliveryId, l.FuelLiters, l.FuelPricePerLiter);

    static List<OptionChoiceDto> Choices(string encoded) =>
        Catalogue.Decode(encoded).Select(c => new OptionChoiceDto(c.Name, c.Value)).ToList();

    /// <summary>The stock room's progress on an order (its lines must be loaded); null when the order is not for it.</summary>
    public static PickDto? Pick(Order o) => o.ForPicking
        ? new PickDto(o.Lines.Sum(l => l.PickedQty), o.Lines.Sum(l => l.Quantity - l.BackorderQty), o.Lines.Sum(l => l.BackorderQty))
        : null;

    /// <summary>Money taken against the order so far.</summary>
    public static decimal Paid(Order o) => Settlement.Paid(o.Payments.Select(p => p.Amount));

    public static PaymentDto Payment(Payment p) => new(
        p.Id, p.Method, p.MethodName, p.Amount, p.Tendered, p.ChangeGiven,
        p.ReceivedAt, p.ReceivedBy?.Name ?? "", p.Reference, p.Bank, p.PaidOn);

    public static OrderDetailDto OrderDetail(Order o)
    {
        var paid = Paid(o);

        return new OrderDetailDto(
            OrderSummary(o),
            o.Branch?.Name ?? "",
            o.Branch?.PickupPoint ?? "",
            o.Lines.OrderBy(l => l.Id).Select(OrderLine).ToList(),
            paid,
            Settlement.Balance(o.Total, paid),
            o.Payments.OrderBy(p => p.Id).Select(Payment).ToList(),
            o.CouponCode,
            o.Promotions.OrderBy(p => p.Id).Select(p => new OrderPromotionDto(p.Name, p.Saving)).ToList(),
            o.SpecialCode is null ? null : new SpecialClaimDto(o.SpecialCode, o.SpecialName ?? "", o.SpecialPercent, o.SpecialVatExempt,
                o.HolderName ?? "", o.HolderIdNumber ?? "", o.HolderTin, o.SpecialDiscount, o.VatAdjustment),
            o.PointsEarned,
            Pick(o),
            o.Advance);
    }

    /// <summary>One row of the cashier queue: what is still owed and how long it has waited.</summary>
    public static QueueItemDto QueueItem(Order o, DateTime nowUtc)
    {
        var paid = Paid(o);
        var waiting = nowUtc - (o.SentAt ?? o.CreatedAt);

        return new QueueItemDto(
            OrderSummary(o),
            paid,
            Settlement.Balance(o.Total, paid),
            (int)Math.Max(0, Math.Round(waiting.TotalMinutes)),
            Pick(o));
    }

    /// <summary>"Natural Rattan • 40cm • 3000K" — the chosen option values, printed under the product name.</summary>
    public static string OrderLineDetails(OrderLine l) =>
        l.FuelPositionLabel ?? string.Join(" • ", Catalogue.Decode(l.Options).Select(c => c.Value));

    // ------------------------------------------------------------ customers

    public static CustomerSummaryDto CustomerSummary(Customer c)
    {
        var settled = c.Orders.Where(o => o.Status is OrderStatus.Completed or OrderStatus.SentToCashier).ToList();

        return new CustomerSummaryDto(
            c.Id,
            c.Name,
            c.GroupId,
            c.Group?.Name ?? "",
            c.Company,
            c.Mobile,
            c.Email,
            c.TradeDiscountPercent,
            c.Orders.Count(o => o.Status == OrderStatus.Completed),
            c.Orders.Count(o => o.Status == OrderStatus.Quote),
            settled.Sum(o => o.Total),
            settled.Count == 0 ? null : settled.Max(o => o.CreatedAt),
            c.ConsentAt,
            c.CustomerCode);
    }

    public static CustomerDetailDto CustomerDetail(Customer c, IReadOnlyList<WishlistDto> wishlists) => new(
        CustomerSummary(c),
        c.Address,
        c.Tin,
        c.Notes,
        c.Orders
            .Where(o => o.Status is OrderStatus.Completed or OrderStatus.SentToCashier)
            .OrderByDescending(o => o.CreatedAt)
            .Take(10)
            .Select(OrderSummary)
            .ToList(),
        c.Orders
            .Where(o => o.Status == OrderStatus.Quote)
            .OrderByDescending(o => o.CreatedAt)
            .Select(OrderSummary)
            .ToList(),
        wishlists,
        c.CardUid);

    public static WishlistDto Wishlist(Wishlist w) => new(
        w.Id, w.CreatedAt, w.Mobile, w.Lines.Sum(l => l.Quantity),
        w.Lines.Select(l => new WishlistLineDto(
            l.ProductId, l.Product?.Sku ?? "", l.Product?.Name ?? "", l.Product?.ImageUrl ?? "",
            l.Quantity, Choices(l.Options))).ToList(),
        w.Order?.Number);

    // ------------------------------------------------------------ returns

    public static ReturnLineDto ReturnLine(ReturnLine l) => new(
        l.OrderLineId,
        l.OrderLine?.Product?.Name ?? "",
        LineDetailsOrEmpty(l.OrderLine),
        l.Quantity,
        l.Reason,
        l.LineRefund);

    public static ReturnDto Return(ReturnRequest r) => new(
        r.Number,
        r.Order?.Number ?? "",
        r.Status,
        r.Resolution,
        r.InspectionNotes,
        r.GrossValue,
        r.TradeReversal,
        r.RefundTotal,
        r.CreatedAt,
        r.ApprovedAt,
        r.Associate?.Name ?? "",
        r.Lines.OrderBy(l => l.Id).Select(ReturnLine).ToList(),
        r.ApprovedBy?.Name);

    static string LineDetailsOrEmpty(OrderLine? l) => l is null ? "" : OrderLineDetails(l);
}

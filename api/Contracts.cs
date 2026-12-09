namespace IlawAtbp.Api;

// ---------------------------------------------------------------- auth

/// <summary>The device's position is sent only when the branch has a sign-in area and asks for it (code location_required).</summary>
public record LoginRequest(string? Username, string? Password, double? Latitude = null, double? Longitude = null, double? AccuracyM = null);

public record BranchDto(int Id, string Code, string Name, string City, string TerminalCode, string PickupPoint);

public record AssociateDto(
    int Id, string EmployeeCode, string Name, string Role, int RoleId, int BranchId, string BranchName, string Mode, bool IsActive,
    string Username, bool NeedsPassword, IReadOnlyList<string> Permissions, LicenseView? License = null);
public record StaffModeRequest(string Pin);

// ---------------------------------------------------------------- catalogue

/// <summary><c>Variant</c> is the row's option values ("M • Red"), "" for the product as a whole.</summary>
public record StockDto(int BranchId, string BranchName, int Quantity, string Aisle, int? ZoneId, int? PinX, int? PinY, string Variant);

/// <summary><c>Used</c>: stock rows on the zone, shown to staff only (0 in client mode).</summary>
public record FloorZoneDto(int Id, string Name, int X, int Y, int Width, int Height, string Kind, int Rise, int Used);

public record FloorPlanDto(int Width, int Height, IReadOnlyList<FloorZoneDto> Zones);

public record FloorZoneWrite(int? Id, string? Name, string? Kind, int X, int Y, int Width, int Height, int Rise);

public record FloorPlanWrite(int Width, int Height, IReadOnlyList<FloorZoneWrite>? Zones);

public record ProductSummaryDto(
    int Id, string Sku, string Name, string Category, decimal Price, string ImageUrl, IReadOnlyList<string> Rooms,
    decimal? PromoPrice = null, string? PromoName = null);

public record ProductDetailDto(
    int Id, string Sku, string Name, string Category, decimal Price, string ImageUrl,
    string Barcode, string Unit,
    IReadOnlyList<ProductAttributeDto> Attributes, IReadOnlyList<ProductOptionDto> Options,
    IReadOnlyList<string> Rooms, bool AvailableHere, IReadOnlyList<StockDto> Stock,
    string Description, decimal? PromoPrice = null, string? PromoName = null);

public record ProductAttributeDto(string Name, string Value, bool InCompare);

public record ProductOptionDto(string Name, IReadOnlyList<string> Values);

/// <summary>One chosen option on an order or wishlist line ("Size", "Large").</summary>
public record OptionChoiceDto(string Name, string Value);

public record CompareRequest(IReadOnlyList<string> Skus);

// ---------------------------------------------------------------- orders

public record OrderMoneyDto(
    decimal Subtotal, decimal Discount, decimal NetMerchandise, decimal Tax, decimal Total, bool TaxIncluded,
    decimal PromoDiscount);

public record OrderCustomerDto(int? Id, string Name, string Group, decimal TradeDiscountPercent);

public record OrderLineDto(
    int Id, int ProductId, string Sku, string Name, string ImageUrl,
    int Quantity, decimal UnitPrice, decimal LineTotal,
    IReadOnlyList<OptionChoiceDto> Options, string Details, decimal PromoDiscount, int Backorder = 0, int Picked = 0,
    string Unit = "PC", int? FuelDeliveryId = null, decimal? FuelLiters = null, decimal? FuelPricePerLiter = null);

/// <summary>A promotion applied to an order, as the receipt prints it.</summary>
public record OrderPromotionDto(string Name, decimal Saving);

public record OrderSummaryDto(
    string Number, OrderStatus Status, OrderCustomerDto Customer, OrderMoneyDto Money,
    int LineCount, int ItemCount, Fulfillment Fulfillment, string AssociateName,
    DateTime CreatedAt, DateTime? SentAt, DateTime? ValidUntil, string? ReceiptNumber, PickDto? Pick = null, string? DrNumber = null, string? CardLast4 = null);

public record OrderDetailDto(
    OrderSummaryDto Summary, string BranchName, string PickupPoint, IReadOnlyList<OrderLineDto> Lines,
    decimal Paid, decimal Balance, IReadOnlyList<PaymentDto> Payments,
    string? CouponCode, IReadOnlyList<OrderPromotionDto> Promotions, SpecialClaimDto? Special, int PointsEarned, PickDto? Pick = null, bool Advance = false);

/// <summary>A statutory discount claimed on an order. <c>Discount</c> is 0 when another deal was worth more.</summary>
public record SpecialClaimDto(string Code, string Name, decimal Percent, bool VatExempt,
    string HolderName, string HolderIdNumber, string? HolderTin, decimal Discount, decimal VatAdjustment);

/// <summary>A cart line as the client sends it. Price is never accepted from the client.</summary>
/// <summary>Finish/ColorTemp/Size are the old shape, still accepted from an offline outbox queued before the upgrade.</summary>
public record CartLineInput(
    int ProductId, int Quantity, IReadOnlyDictionary<string, string>? Options = null,
    string? Finish = null, string? ColorTemp = null, string? Size = null, int? FuelDeliveryId = null);

public record CreateOrderRequest(
    Guid? ClientRef, int? CustomerId, Fulfillment? Fulfillment, IReadOnlyList<CartLineInput>? Lines, string? CardUid = null);

public record UpdateCartRequest(
    int? CustomerId, Fulfillment? Fulfillment, IReadOnlyList<CartLineInput>? Lines, string? CouponCode = null, string? CardUid = null);

public record QuoteRequest(int? ValidDays);

/// <summary>A null or empty code removes the discount.</summary>
public record SpecialDiscountRequest(string? Code, string? HolderName, string? HolderIdNumber, string? HolderTin);

// ---------------------------------------------------------------- settlement

public record PaymentDto(
    int Id, TenderMethod Method, string? MethodName, decimal Amount, decimal Tendered, decimal ChangeGiven,
    DateTime ReceivedAt, string ReceivedBy, string? Reference, string? Bank, DateOnly? PaidOn);

/// <summary>A tender as the till sends it. The amount applied is never inferred from cash handed over.</summary>
public record PayRequest(TenderMethod Method, decimal Amount, decimal? Tendered, Guid? ClientRef,
    string? Reference = null, string? Bank = null, DateOnly? PaidOn = null, string? MethodName = null);

public record PaymentResultDto(
    OrderDetailDto Order, PaymentDto? Payment, decimal Paid, decimal Balance, decimal Change,
    IReadOnlyList<string> StockWarnings);

public record QueueItemDto(OrderSummaryDto Summary, decimal Paid, decimal Balance, int WaitingMinutes, PickDto? Pick = null);

/// <summary>Where the stock room is with an order: units picked, units to pick in all, units still waiting for stock. Null when the order is not for the stock room.</summary>
public record PickDto(int Picked, int Total, int Waiting);

// ---------------------------------------------------------------- customers

public record CustomerSummaryDto(
    int Id, string Name, int? GroupId, string Group, string Company, string Mobile, string Email,
    decimal TradeDiscountPercent, int OrderCount, int OpenQuoteCount, decimal TotalSpend,
    DateTime? LastPurchaseAt, DateTime? ConsentAt, string? CustomerCode = null);

public record CustomerDetailDto(
    CustomerSummaryDto Summary, string Address, string Tin, string Notes,
    IReadOnlyList<OrderSummaryDto> RecentOrders, IReadOnlyList<OrderSummaryDto> Quotes,
    IReadOnlyList<WishlistDto> Wishlists, string? CardUid);

/// <summary>Null or blank removes the card.</summary>
public record CustomerCardRequest(string? CardUid);

public record CreateCustomerRequest(
    string Name, int GroupId, string? Company, string? Mobile, string? Email,
    string? Address, string? Tin, decimal? TradeDiscountPercent, string? Notes, bool? Consent);

public record UpdateCustomerRequest(
    string Name, int GroupId, string? Company, string? Mobile, string? Email,
    string? Address, string? Tin, decimal? TradeDiscountPercent, string? Notes, bool? Consent);

// ---------------------------------------------------------------- returns

public record ReturnSourceLineDto(
    int OrderLineId, string Sku, string Name, string Details,
    int PurchasedQuantity, int AlreadyReturnedQuantity, decimal UnitPrice, decimal LineTotal);

public record ReturnSourceDto(
    string OrderNumber, string ReceiptNumber, DateTime IssuedAt, string CustomerName,
    decimal TradeDiscountPercent, string BranchName, int DaysRemaining, bool Eligible,
    IReadOnlyList<ReturnSourceLineDto> Lines);

public record ReturnLineInput(int OrderLineId, int Quantity, string Reason);

public record CreateReturnRequest(
    string OrderNumber, IReadOnlyList<ReturnLineInput>? Lines,
    ResolutionChannel Resolution, string? InspectionNotes);

public record ApproveReturnRequest(string ManagerPin);

public record ReturnLineDto(
    int OrderLineId, string Name, string Details, int Quantity, string Reason, decimal LineRefund);

public record ReturnDto(
    string Number, string OrderNumber, ReturnStatus Status, ResolutionChannel Resolution,
    string InspectionNotes, decimal GrossValue, decimal TradeReversal, decimal RefundTotal,
    DateTime CreatedAt, DateTime? ApprovedAt, string AssociateName,
    IReadOnlyList<ReturnLineDto> Lines, string? ApprovedByName = null);

// ---------------------------------------------------------------- wishlists

public record SaveWishlistRequest(Guid ClientRef, IReadOnlyList<CartLineInput>? Lines, string? Mobile, bool Consent);

public record WishlistLineDto(
    int ProductId, string Sku, string Name, string ImageUrl, int Quantity, IReadOnlyList<OptionChoiceDto> Options);

public record WishlistDto(
    int Id, DateTime CreatedAt, string? Mobile, int ItemCount, IReadOnlyList<WishlistLineDto> Lines, string? OrderNumber);

public record ClaimWishlistRequest(int? CustomerId);

public record ClaimResultDto(OrderDetailDto Order, IReadOnlyList<string> Skipped);

public record MoneyCountDto(decimal Amount, int Count);

public record MyDayDto(
    MoneyCountDto PaidToday, MoneyCountDto MonthToDate,
    IReadOnlyList<OrderSummaryDto> AtCounter, IReadOnlyList<OrderSummaryDto> OpenQuotes,
    int UnclaimedWishlists);

// ---------------------------------------------------------------- import

public record ImportSkipDto(int Row, string Reason);

public record ImportResultDto(string Kind, int Inserted, int Updated, IReadOnlyList<ImportSkipDto> Skipped, bool Preview = false);

public record CustomerGroupDto(int Id, string Name, decimal DefaultDiscountPercent, int Sort);
public record CustomerGroupRequest(string Name, decimal DefaultDiscountPercent, int Sort);

// ---------------------------------------------------------------- catalogue management

public record ProductRowDto(
    int Id, string Sku, string Name, string Category, decimal Price, decimal Cost, string Barcode, string Unit, bool Active, int? OnHand, string ImageUrl,
    int? TaxClassId, int? MinStock, int? MaxStock);

public record ProductListDto(int Total, IReadOnlyList<ProductRowDto> Rows, int Low, int Out);

/// <summary>Another branch's count of a product, all variants together.</summary>
public record BranchStockDto(string Branch, int Quantity);

/// <summary><c>Variant</c> is the stored combination ("Size: M"), <c>Label</c> its values for display.</summary>
public record StockRowDto(string Variant, string Label, int Quantity, string Aisle = "", int? ZoneId = null, int? PinX = null, int? PinY = null);

/// <summary>Where one stock row sits: a zone on the branch's plan, the bay in words, and a pin on the map (both pin values or neither).</summary>
public record ProductLocationRequest(string? Variant, int? ZoneId, string? Aisle, int? PinX, int? PinY);

public record ProductAdminDto(
    int Id, string Sku, string Name, string Category, decimal Price, decimal Cost, string Barcode, string Unit,
    int? TaxClassId, bool Active, string Description, string Attributes, string Options, IReadOnlyList<StockRowDto> Stock,
    string ImageUrl, IReadOnlyList<BranchStockDto> OtherBranches, int? MinStock, int? MaxStock);

public record ProductWriteRequest(
    string? Sku, string? Name, string? Category, decimal Price, decimal Cost, string? Barcode, string? Unit,
    int? TaxClassId, bool Active, string? Description, string? Attributes, string? Options, int? MinStock = null, int? MaxStock = null);

public record StockAdjustRequest(string? Variant, int Quantity, string? Reason);

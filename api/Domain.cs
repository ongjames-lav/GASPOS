using Microsoft.EntityFrameworkCore;

namespace IlawAtbp.Api;

public enum AssociateRole { Associate = 0, Manager = 1, Cashier = 2, Admin = 3, SuperAdmin = 4 }

public enum OrderStatus
{
    /// <summary>Being edited on the floor; not yet sent anywhere.</summary>
    Draft = 0,
    /// <summary>Held on the floor; parked but still owned by the associate.</summary>
    Held = 1,
    /// <summary>Dispatched to the cashier counter for settlement.</summary>
    SentToCashier = 2,
    /// <summary>Quoted to a client, not yet accepted.</summary>
    Quote = 3,
    /// <summary>Settled and paid.</summary>
    Completed = 4,
    /// <summary>Voided before settlement.</summary>
    Cancelled = 5,
}

public enum Fulfillment { TakeHome = 0, Delivery = 1 }

public enum CustomerType { Retail = 0, Contractor = 1, Architect = 2 }

public enum ReturnStatus { Draft = 0, PendingApproval = 1, Approved = 2, Rejected = 3 }

public enum ResolutionChannel { StoreCredit = 0, CashRefund = 1, OriginalMethod = 2 }

/// <summary>A showroom location. The tablet is bound to one branch for the session.</summary>
public class Branch
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public string TerminalCode { get; set; } = "";

    /// <summary>Where a dispatched order is collected, printed on the confirmation ticket.</summary>
    public string PickupPoint { get; set; } = "";

    /// <summary>What the BIR registered for this terminal. Printed on every invoice; blank address falls back to the business address.</summary>
    public string Address { get; set; } = "";
    public string PtuNumber { get; set; } = "";
    public DateOnly? PtuDateIssued { get; set; }
    /// <summary>Machine identification number (MIN) and serial number of the POS.</summary>
    public string MachineId { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    /// <summary>Times this terminal's 9-digit invoice number ran out and started again at 1.</summary>
    public int InvoiceReset { get; set; }
    /// <summary>Times this terminal's void and cancel numbers ran out and started again at 1.</summary>
    public int VoidReset { get; set; }
    public int CancelReset { get; set; }

    /// <summary>Floor-plan canvas size in plan units; 0 means no plan drawn.</summary>
    public int PlanWidth { get; set; }
    public int PlanHeight { get; set; }

    /// <summary>Off = closed: no sign-in or sales for its staff. Kept for old orders and reports.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>This branch's own invoice footer; null = the business-wide footer.</summary>
    public string? FooterText { get; set; }

    /// <summary>The 5-digit BIR branch code printed after the TIN (00000 = head office / the registered business address).</summary>
    public string BirBranchCode { get; set; } = "00000";

    /// <summary>On = staff whose role lacks <c>login.anywhere</c> can only sign in within <see cref="GeoRadiusM"/> metres of this point.</summary>
    public bool GeoEnabled { get; set; }
    public double? GeoLat { get; set; }
    public double? GeoLng { get; set; }
    public int GeoRadiusM { get; set; } = 150;
}

/// <summary>HQ's price for one product at one branch. Used only while <c>BusinessSettings.BranchPricing</c> is on; no row = the product's own price.</summary>
public class BranchPrice
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Price { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Min/max stock for one product at one branch; a null side falls back to the product's own value.</summary>
public class BranchStockLevel
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int? MinStock { get; set; }
    public int? MaxStock { get; set; }
}

/// <summary>A named rectangle on a branch's floor plan (e.g. "Pendants").</summary>
public class FloorZone
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public Branch? Branch { get; set; }
    public string Name { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int SortOrder { get; set; }

    /// <summary>What the piece is on the plan: area, shelf, rack, table, counter or wall (the allowed ones are in FloorPlanEndpoints.Kinds).</summary>
    public string Kind { get; set; } = "area";

    /// <summary>How tall the piece is in the 3D view, in plan units; 0 = the kind's own default.</summary>
    public int Rise { get; set; }
}

/// <summary>A signed-in user. The PIN is never stored in the clear.</summary>
public class Associate
{
    public int Id { get; set; }
    public string EmployeeCode { get; set; } = "";

    /// <summary>What the person types to sign in: unique, stored lower case.</summary>
    public string Username { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>The 4-digit PIN: the quick re-check for settings, client hand-back and return approval.</summary>
    public string PinHash { get; set; } = "";
    public string PinSalt { get; set; } = "";

    /// <summary>The sign-in password; "" for an account from before passwords existed (see <see cref="Passwords"/>).</summary>
    public string PasswordHash { get; set; } = "";
    public string PasswordSalt { get; set; } = "";
    /// <summary>Legacy: the built-in role this account started with. What an account may do now comes from <see cref="RoleDef"/>.</summary>
    public AssociateRole Role { get; set; }

    public int RoleId { get; set; }
    public RoleDef? RoleDef { get; set; }
    public int BranchId { get; set; }
    public Branch? Branch { get; set; }
    /// <summary>False once deactivated by an Admin — blocks login immediately, changes nothing else.</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// A catalogue product. What describes it lives in <see cref="Attributes"/> (name/value pairs, some
/// shown on the compare sheet) and what the customer chooses in <see cref="Options"/> (price-neutral
/// labels). The lighting-specific columns below are legacy: kept in the table, read only by the
/// one-time migration and the old CSV import.
/// </summary>
public class Product
{
    public bool FuelOnly { get; set; }
    public int Id { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal Price { get; set; }
    public string ImageUrl { get; set; } = "";

    /// <summary>Null = the business's default tax class.</summary>
    public int? TaxClassId { get; set; }

    /// <summary>What the business pays per unit, before tax; for margin only, never on a customer's screen.</summary>
    public decimal Cost { get; set; }

    /// <summary>Off = no longer sold: hidden from the catalogue and the scanner, refused on new orders, kept for old ones.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>What a scanner reads; looked up exactly, like the SKU.</summary>
    public string Barcode { get; set; } = "";

    /// <summary>Selling unit shown next to the price ("pc", "kg", "m", "box").</summary>
    public string Unit { get; set; } = "pc";

    /// <summary>Running low when the count at a branch is below this. Null = the business default (<c>ProductEndpoints.LowStock</c>).</summary>
    public int? MinStock { get; set; }

    /// <summary>Overstocked when the count at a branch is above this. Null = no limit.</summary>
    public int? MaxStock { get; set; }

    public ICollection<BranchStockLevel> BranchLevels { get; set; } = new List<BranchStockLevel>();
    public ICollection<ProductAttribute> Attributes { get; set; } = new List<ProductAttribute>();
    public ICollection<ProductOption> Options { get; set; } = new List<ProductOption>();

    // Compare-sheet spec matrix
    public string Typology { get; set; } = "";
    public string Materials { get; set; } = "";
    public string Dimensions { get; set; } = "";
    public string Wattage { get; set; } = "";
    public string Lumens { get; set; } = "";
    public string CctLabel { get; set; } = "";
    public string Cri { get; set; } = "";
    public string Dimming { get; set; } = "";
    public string Voltage { get; set; } = "";
    public string IpRating { get; set; } = "";
    public string LeadTime { get; set; } = "";

    /// <summary>Free-text product description, shown under the name on the fixture sheet.</summary>
    public string Description { get; set; } = "";

    /// <summary>"|" delimited "Name: value" specs that have no column of their own (Weight, Beam Angle, Light Source...).</summary>
    public string ExtraSpecs { get; set; } = "";

    public string Finishes { get; set; } = "";
    public string ColorTemps { get; set; } = "";
    public string Sizes { get; set; } = "";

    /// <summary>"|" delimited room tags: Living, Dining, Bedroom, Outdoor, Kitchen.</summary>
    public string Rooms { get; set; } = "";

    public ICollection<Inventory> Inventory { get; set; } = new List<Inventory>();

    public IEnumerable<string> FinishList() => Split(Finishes);
    public IEnumerable<string> ColorTempList() => Split(ColorTemps);
    public IEnumerable<string> SizeList() => Split(Sizes);
    public IEnumerable<string> ExtraSpecList() => Split(ExtraSpecs);
    public IEnumerable<string> RoomList() => Split(Rooms);

    static IEnumerable<string> Split(string raw) =>
        string.IsNullOrWhiteSpace(raw) ? [] : raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>Per-branch stock level for a fixture, with a physical bin location.</summary>
public class Inventory
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int Quantity { get; set; }
    public string Aisle { get; set; } = "";

    /// <summary>
    /// The option combination this row counts ("Size: M|Colour: Red", as line Options encode it);
    /// "" counts the product as a whole. See <see cref="Catalogue.StockRow"/>.
    /// </summary>
    public string Variant { get; set; } = "";

    public int? ZoneId { get; set; }
    public FloorZone? Zone { get; set; }
    public int? PinX { get; set; }
    public int? PinY { get; set; }
}

/// <summary>A client. Trade accounts carry a discount percentage applied to every order they are attached to.</summary>
public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public CustomerType Type { get; set; }
    public string Company { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public string Tin { get; set; } = "";

    /// <summary>Replaces <see cref="Type"/>, which stays in the table but is no longer read.</summary>
    public int? GroupId { get; set; }
    public CustomerGroup? Group { get; set; }

    public decimal TradeDiscountPercent { get; set; }
    public string Notes { get; set; } = "";

    /// <summary>The number the customer's NFC/RFID card gives the reader, upper case; null = no card. Unique.</summary>
    public string? CardUid { get; set; }

    /// <summary>Business-wide identity, <c>&lt;branch code&gt;-&lt;sequence&gt;</c>, given once at creation and never reused.</summary>
    public string? CustomerCode { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>When the client agreed to be contacted / have their details kept.</summary>
    public DateTime? ConsentAt { get; set; }

    public ICollection<Order> Orders { get; set; } = new List<Order>();
}

/// <summary>
/// A draft, held order, quote or settled order. "Quote" is a status here rather than a
/// separate entity because the mockups present quotes as a tab over the same records.
/// </summary>
public class Order
{
    public int Id { get; set; }

    /// <summary>Human-facing reference printed on tickets, e.g. PH-1042.</summary>
    public string Number { get; set; } = "";

    public OrderStatus Status { get; set; }

    /// <summary>
    /// Client-generated idempotency key. The offline outbox replays sends keyed on this,
    /// so a duplicate POST must not create a second order.
    /// </summary>
    public Guid ClientRef { get; set; }

    public int AssociateId { get; set; }
    public Associate? Associate { get; set; }

    public int BranchId { get; set; }
    public Branch? Branch { get; set; }

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public Fulfillment Fulfillment { get; set; }

    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
    /// <summary>Tax on this order (column "VatIncluded" from when it was always Philippine VAT).</summary>
    public decimal Tax { get; set; }

    /// <summary>Snapshot of the customer's trade tier at the time of pricing.</summary>
    public decimal TradeDiscountPercent { get; set; }

    /// <summary>The promotions' share of <see cref="Discount"/>; the rest is the trade tier.</summary>
    public decimal PromoDiscount { get; set; }

    /// <summary>Coupon the customer gave, upper case; re-checked every time the order is priced.</summary>
    public string? CouponCode { get; set; }

    /// <summary>A statutory discount claimed on this order (SC, PWD ...), snapshotted from <see cref="SpecialDiscount"/>; null = none.</summary>
    public string? SpecialCode { get; set; }
    public string? SpecialName { get; set; }
    public decimal SpecialPercent { get; set; }
    public bool SpecialVatExempt { get; set; }
    /// <summary>Whose ID it is, as the BIR asks for it on the invoice and in the discount book.</summary>
    public string? HolderName { get; set; }
    public string? HolderIdNumber { get; set; }
    public string? HolderTin { get; set; }
    /// <summary>The statutory discount actually given; 0 when another deal was worth more (the two never stack).</summary>
    public decimal SpecialDiscount { get; set; }
    /// <summary>The VAT taken off a VAT-exempt statutory sale before its discount.</summary>
    public decimal VatAdjustment { get; set; }

    /// <summary>Loyalty points the customer earned when this sale was paid; the receipt prints it.</summary>
    public int PointsEarned { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? ValidUntil { get; set; }

    /// <summary>
    /// While this is in the future, this order's lines count against stock availability for
    /// every other order at the branch. Refreshed on every action that shows active intent to
    /// buy; null or past means the order holds nothing.
    /// </summary>
    public DateTime? ReservationExpiresAt { get; set; }

    /// <summary>Set when the balance at the counter reached zero.</summary>
    public DateTime? PaidAt { get; set; }

    /// <summary>Printed receipt reference, assigned when the order is settled or dispatched.</summary>
    public string? ReceiptNumber { get; set; }

    /// <summary>The stock room has to prepare this order. Set only while the stock-room switch is on, so older orders never reach it.</summary>
    public bool ForPicking { get; set; }

    /// <summary>At least one line was ordered beyond what the shelf had (<see cref="OrderLine.BackorderQty"/>), so deposits get a slip and the order waits on the back-office list.</summary>
    public bool Advance { get; set; }

    /// <summary>The stock already left the shelf (a delivery receipt was issued), so settlement must not take it off again and no hold is kept for it.</summary>
    public bool StockTaken { get; set; }

    /// <summary>The delivery receipt's number ("DR-000012") when the stock left on one; null otherwise.</summary>
    public string? DrNumber { get; set; }

    /// <summary>The last 4 characters of the customer card that put the customer on this sale; null when the customer was picked by hand.</summary>
    public string? CardLast4 { get; set; }

    /// <summary>The customer's loyalty points after this sale (or, on a delivery receipt, when it was issued); null without a customer or with points off.</summary>
    public int? PointsBalance { get; set; }

    /// <summary>The BIR sales invoice number, running per branch (printed zero-padded). Null before it is paid and on sales made before invoices.</summary>
    public int? InvoiceNo { get; set; }

    /// <summary>The invoice's header and footer as issued (<see cref="InvoiceSnapshot"/>), so a reprint never shows later edits.</summary>
    public string? InvoiceJson { get; set; }

    /// <summary>Times the invoice was opened for printing; the first is the original, every later one a REPRINT.</summary>
    public int InvoicePrints { get; set; }
    public DateTime? InvoiceLastPrintedAt { get; set; }

    /// <summary>Running void number (a ticket cancelled at the counter after it was sent) and the terminal's reset counter at that time. Per branch.</summary>
    public int? VoidNo { get; set; }
    public int? VoidReset { get; set; }

    /// <summary>Running cancel number (a draft, held order or quote cancelled before it reached the counter) and the reset counter at that time. Per branch.</summary>
    public int? CancelNo { get; set; }
    public int? CancelReset { get; set; }

    /// <summary>Why the order was voided and the supervisor who approved it (RMO 24-2023: a void is approved and explained).</summary>
    public string? VoidReason { get; set; }
    public string? VoidApprovedBy { get; set; }

    public ICollection<OrderLine> Lines { get; set; } = new List<OrderLine>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<OrderPromotion> Promotions { get; set; } = new List<OrderPromotion>();
}

public class OrderLine
{
    public string UnitCode { get; set; } = "PC";
    public int? FuelDeliveryId { get; set; }
    public string? FuelName { get; set; }
    public string? FuelPositionLabel { get; set; }
    public decimal? FuelLiters { get; set; }
    public decimal? FuelPricePerLiter { get; set; }
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public int Quantity { get; set; }

    /// <summary>Price at the moment the line was written; survives a later catalogue price change.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>The line's tax rate when it was written, so later rate changes leave the order alone.</summary>
    public decimal TaxRate { get; set; }

    /// <summary>The line's tax class was zero-rated when it was written (a 0% line that is not zero-rated is VAT-exempt).</summary>
    public bool ZeroRated { get; set; }

    /// <summary>This line's share of the promotion savings; the line is charged UnitPrice × Quantity less this.</summary>
    public decimal PromoDiscount { get; set; }

    /// <summary>Chosen options, "Name: Value|Name: Value". Finish/ColorTemp/Size below are legacy.</summary>
    public string Options { get; set; } = "";

    /// <summary>Units the stock room has picked so far.</summary>
    public int PickedQty { get; set; }
    public DateTime? PickedAt { get; set; }
    public int? PickedById { get; set; }

    /// <summary>Units ordered beyond what the shelf could cover, still waiting for stock. Zero for an ordinary order.</summary>
    public int BackorderQty { get; set; }

    public string Finish { get; set; } = "";
    public string ColorTemp { get; set; } = "";
    public string Size { get; set; } = "";
}

/// <summary>A return claim raised against a settled order, awaiting manager approval.</summary>
public class ReturnRequest
{
    public int Id { get; set; }
    public string Number { get; set; } = "";

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    public int AssociateId { get; set; }
    public Associate? Associate { get; set; }

    public ReturnStatus Status { get; set; }
    public ResolutionChannel Resolution { get; set; }
    public string InspectionNotes { get; set; } = "";

    public decimal GrossValue { get; set; }
    public decimal TradeReversal { get; set; }
    public decimal RefundTotal { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public int? ApprovedById { get; set; }
    public Associate? ApprovedBy { get; set; }

    /// <summary>The till this was resolved against — set only for a CashRefund approval.</summary>
    public int? ShiftId { get; set; }

    public ICollection<ReturnLine> Lines { get; set; } = new List<ReturnLine>();
}

public class ReturnLine
{
    public int Id { get; set; }
    public int ReturnRequestId { get; set; }
    public ReturnRequest? ReturnRequest { get; set; }

    public int OrderLineId { get; set; }
    public OrderLine? OrderLine { get; set; }

    public int Quantity { get; set; }
    public string Reason { get; set; } = "";
    public decimal LineRefund { get; set; }
}

/// <summary>Monotonic counters so public reference numbers stay unique across seeds and restarts.</summary>
public class Counter
{
    public string Key { get; set; } = "";
    public int Value { get; set; }
}

/// <summary>How money arrived at the counter. Recorded, not processed: no card terminal is wired in.</summary>
/// <summary>Other is a way to pay added in Maintenance (<see cref="OtherTender"/>); the payment keeps its name in <see cref="Payment.MethodName"/>.</summary>
public enum TenderMethod { Cash = 0, Card = 1, GCash = 2, Maya = 3, Points = 4, Other = 5 }

/// <summary>
/// One tender against an order. The order settles when its tenders cover the total;
/// the client reference makes a retried tap return the original payment, not a second one.
/// </summary>
public class Payment
{
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    public TenderMethod Method { get; set; }

    /// <summary>The name of the added way to pay when <see cref="Method"/> is Other. Copied here, so renaming or removing that way never changes a past payment.</summary>
    public string? MethodName { get; set; }

    /// <summary>What the receipts and reports call this tender.</summary>
    public static string Label(TenderMethod method, string? name) => method == TenderMethod.Other && !string.IsNullOrWhiteSpace(name) ? name : method.ToString();

    /// <summary>Portion of this tender applied to the outstanding balance.</summary>
    public decimal Amount { get; set; }

    /// <summary>Cash physically handed over; equal to <see cref="Amount"/> for card or e-wallet.</summary>
    public decimal Tendered { get; set; }

    public decimal ChangeGiven { get; set; }

    /// <summary>Client-generated idempotency key for this tender.</summary>
    /// <summary>The deposit slip number (per branch) when this payment was a deposit on an advance order, not the payment that settled it.</summary>
    public int? DepositNo { get; set; }

    public Guid ClientRef { get; set; }

    public int ReceivedById { get; set; }
    public Associate? ReceivedBy { get; set; }

    public DateTime ReceivedAt { get; set; }

    /// <summary>The till this tender was taken against. Set on every new payment.</summary>
    public int? ShiftId { get; set; }

    /// <summary>The card terminal's or e-wallet's transaction reference, when the method asks for it (<see cref="TenderSetup"/>).</summary>
    public string? Reference { get; set; }

    /// <summary>The issuing bank or card, when asked.</summary>
    public string? Bank { get; set; }

    /// <summary>The date on the slip or e-wallet confirmation, when asked.</summary>
    public DateOnly? PaidOn { get; set; }
}

/// <summary>
/// How a non-cash way to pay is taken: whether the till offers it and which details it must record. A method with no
/// row uses <see cref="Default"/>. Cash and points are not set up here.
/// </summary>
public class TenderSetup
{
    public TenderMethod Method { get; set; }
    public bool Enabled { get; set; } = true;
    public bool AskReference { get; set; }
    public bool AskBank { get; set; }
    public bool AskDate { get; set; }

    /// <summary>The methods set up here.</summary>
    public static readonly TenderMethod[] Methods = [TenderMethod.Card, TenderMethod.GCash, TenderMethod.Maya];

    public static TenderSetup Default(TenderMethod method) => new()
    {
        Method = method,
        AskReference = method != TenderMethod.Cash && method != TenderMethod.Points,
        AskBank = method == TenderMethod.Card,
        AskDate = method != TenderMethod.Cash && method != TenderMethod.Points,
    };
}

/// <summary>A way to pay the business added itself (cheque, bank transfer, GrabPay, ...), with the same detail rules as <see cref="TenderSetup"/>.</summary>
public class OtherTender
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool AskReference { get; set; } = true;
    public bool AskBank { get; set; }
    public bool AskDate { get; set; } = true;
}

public enum DrStatus { Open = 0, Billed = 1, Cancelled = 2 }

/// <summary>
/// A delivery receipt: goods handed over before they are invoiced. It is issued for a cart (<see cref="OrderId"/>), takes
/// the stock off the shelf, and ends Billed (the cart was paid and got its sales invoice) or Cancelled (the stock went back).
/// It is not a sale and not an invoice, so no BIR reading counts it.
/// </summary>
public class DeliveryReceipt
{
    public int Id { get; set; }

    public int BranchId { get; set; }
    public Branch? Branch { get; set; }

    /// <summary>The branch's running DR number.</summary>
    public int No { get; set; }

    /// <summary>The prefix when it was issued, so a later change of prefix never renames an old DR.</summary>
    public string Prefix { get; set; } = "DR";

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public int IssuedById { get; set; }
    public Associate? IssuedBy { get; set; }
    public DateTime IssuedAt { get; set; }

    public string? Reference { get; set; }
    public string? Notes { get; set; }

    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }

    public DrStatus Status { get; set; }
    public DateTime? BilledAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public int? CancelledById { get; set; }
    public Associate? CancelledBy { get; set; }
    public string? CancelReason { get; set; }

    public ICollection<DeliveryReceiptItem> Items { get; set; } = new List<DeliveryReceiptItem>();

    public string Number => $"{Prefix}-{No:D6}";
}

public class DeliveryReceiptItem
{
    public int Id { get; set; }
    public int ReceiptId { get; set; }
    public DeliveryReceipt? Receipt { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public string Name { get; set; } = "";
    public string Options { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public enum TransferStatus { Draft = 0, Sent = 1, OutForDelivery = 2, Received = 3, Cancelled = 4 }

/// <summary>
/// Stock moving from one branch to another. Sent takes the stock off the sender's shelf; Received puts what arrived on the receiver's.
/// An internal document: not an invoice and not a BIR receipt.
/// </summary>
public class StockTransfer
{
    public int Id { get; set; }

    /// <summary>The sending branch's running number.</summary>
    public int No { get; set; }

    /// <summary>"TR-BGC-00012": the sender's branch code and number, as printed and as the QR carries it.</summary>
    public string Number { get; set; } = "";

    /// <summary>Null on an incoming transfer from another business: the sender's branch is not one of this database's.</summary>
    public int? FromBranchId { get; set; }
    public Branch? From { get; set; }

    /// <summary>Null on an outgoing transfer to another business.</summary>
    public int? ToBranchId { get; set; }
    public Branch? To { get; set; }

    /// <summary>Transfer between businesses (separate databases): the other business's code, name, branch, branch id there, and the id of its copy of this transfer.</summary>
    public string? Counterparty { get; set; }
    public string? CounterpartyName { get; set; }
    public string? CounterpartyBranch { get; set; }
    public int? CounterpartyBranchId { get; set; }
    public int? RemoteId { get; set; }

    /// <summary>The person at the other business: the sender on an incoming copy, the receiver on a received outgoing one.</summary>
    public string? CounterpartyUser { get; set; }

    public TransferStatus Status { get; set; }

    public int? CreatedById { get; set; }
    public Associate? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }

    public DateTime? SentAt { get; set; }
    public int? SentById { get; set; }
    public Associate? SentBy { get; set; }

    public DateTime? DispatchedAt { get; set; }
    public int? DispatchedById { get; set; }
    public Associate? DispatchedBy { get; set; }

    public DateTime? ReceivedAt { get; set; }
    public int? ReceivedById { get; set; }
    public Associate? ReceivedBy { get; set; }

    public DateTime? CancelledAt { get; set; }
    public int? CancelledById { get; set; }
    public string? CancelReason { get; set; }

    public string? Reference { get; set; }
    public string? Notes { get; set; }

    public ICollection<StockTransferLine> Lines { get; set; } = new List<StockTransferLine>();
}

public class StockTransferLine
{
    public int Id { get; set; }
    public int TransferId { get; set; }
    public StockTransfer? Transfer { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }

    /// <summary>The product's name with its variant as it was sent.</summary>
    public string Name { get; set; } = "";

    /// <summary>The variant ("Size: M|Colour: Red", as stock rows encode it); "" for the product as a whole.</summary>
    public string Options { get; set; } = "";

    public int SentQty { get; set; }
    public int? ReceivedQty { get; set; }

    /// <summary>Why fewer arrived than were sent.</summary>
    public string? Reason { get; set; }
}

public enum ShiftStatus { Open = 0, Closed = 1 }
public enum CashMovementType { CashIn = 0, CashOut = 1 }

/// <summary>A till session: opened with a starting cash count, closed by a Z-reading.</summary>
public class Shift
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    /// <summary>The station-wide fuel/accountability shift that contains this till session.</summary>
    public int? StationShiftId { get; set; }
    /// <summary>Cash drawer number within the station, 1 through 4. Legacy sessions retain drawer 1.</summary>
    public int? TillNumber { get; set; }
    public string? TillLabel { get; set; }
    public Branch? Branch { get; set; }
    public int AssociateId { get; set; }
    public Associate? Associate { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public decimal OpeningCash { get; set; }
    public decimal ExpectedCash { get; set; }
    public decimal? ActualCash { get; set; }
    public decimal? Variance { get; set; }
    public ShiftStatus Status { get; set; }
    public string? ClosingReason { get; set; }

    /// <summary>The end-of-day Z-reading that took this shift in; null while the day is still open. A closed shift on its own is an X-reading.</summary>
    public int? ZReadingId { get; set; }
}

/// <summary>
/// The BIR end-of-day reading of one branch's terminal: one per business date, never edited. It carries the Z counter, the
/// accumulated grand total (previous and present) with its reset counter, and the figures as they were when it closed.
/// </summary>
public class ZReading
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public Branch? Branch { get; set; }
    public DateOnly BusinessDate { get; set; }
    /// <summary>Running Z counter for the branch.</summary>
    public int ZCounter { get; set; }
    /// <summary>Times the accumulated grand total filled its 12 digits and started again from zero.</summary>
    public int ResetCounter { get; set; }
    public decimal PrevAccum { get; set; }
    public decimal PresAccum { get; set; }
    public DateTime ClosedAt { get; set; }
    public int? ClosedById { get; set; }
    public Associate? ClosedBy { get; set; }
    /// <summary>First and last manual sales invoice numbers issued in place of system invoices that day (RR 16-2018); blank when none.</summary>
    public string? ManualInvoiceFrom { get; set; }
    public string? ManualInvoiceTo { get; set; }
    public string? Remarks { get; set; }
    /// <summary>Times the Z-reading was printed; the first is the original, every later one a REPRINT.</summary>
    public int Prints { get; set; }
    public DateTime? LastPrintedAt { get; set; }
}

/// <summary>Cash dropped or picked up mid-shift — not a sale.</summary>
public class CashMovement
{
    public int Id { get; set; }
    public int ShiftId { get; set; }
    public Shift? Shift { get; set; }
    public int AssociateId { get; set; }
    public Associate? Associate { get; set; }
    public CashMovementType Type { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// An append-only record of a sensitive write. Never updated after insert; a Z-reading's
/// own permanent record is one of these rows, not a separate table.
/// </summary>
public class AuditEvent
{
    public long Id { get; set; }
    public int? ActorAssociateId { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string? EntityId { get; set; }
    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }
    public string? Reason { get; set; }
}

/// <summary>Order money as a till sees it: what was owed, what has been taken.</summary>
public static class Settlement
{
    public static decimal Paid(IEnumerable<decimal> amounts) => amounts.Sum();

    public static decimal Balance(decimal total, decimal paid) => Math.Max(0m, total - paid);

    /// <summary>Change owed back to the client. Never negative.</summary>
    public static decimal Change(decimal applied, decimal tendered) => Math.Max(0m, tendered - applied);

    /// <summary>True when this tender clears what is still owed.</summary>
    public static bool Settles(decimal total, decimal alreadyPaid, decimal paying) =>
        alreadyPaid + paying >= total;
}

/// <summary>A client-built shortlist, claimed by staff into an order. Stores no prices.</summary>
public class Wishlist
{
    public int Id { get; set; }
    public Guid ClientRef { get; set; }
    public int BranchId { get; set; }
    public Branch? Branch { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public string? Mobile { get; set; }
    public DateTime? ConsentAt { get; set; }

    public int? ClaimedByCustomerId { get; set; }
    public Customer? ClaimedByCustomer { get; set; }
    public int? ClaimedById { get; set; }
    public Associate? ClaimedBy { get; set; }
    public DateTime? ClaimedAt { get; set; }
    public int? OrderId { get; set; }
    public Order? Order { get; set; }

    public ICollection<WishlistLine> Lines { get; set; } = new List<WishlistLine>();
}

public class WishlistLine
{
    public int Id { get; set; }
    public int WishlistId { get; set; }
    public Wishlist? Wishlist { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }

    /// <summary>Chosen options, "Name: Value|Name: Value". Finish/ColorTemp/Size are legacy.</summary>
    public string Options { get; set; } = "";
    public string Finish { get; set; } = "";
    public string ColorTemp { get; set; } = "";
    public string Size { get; set; } = "";
    public int Quantity { get; set; }
}

/// <summary>
/// The one business this install serves (one row, Id 1). Everything that used to be hard-coded for
/// ilaw atbp. and the Philippines (name, currency, time zone, tax mode, wording, modules) lives here.
/// </summary>
public class BusinessSettings
{
    public int Id { get; set; } = 1;
    public string BusinessName { get; set; } = "";
    public string TaxIdLabel { get; set; } = "";
    public string TaxId { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string CurrencyCode { get; set; } = "";
    public string CurrencySymbol { get; set; } = "";
    public string Locale { get; set; } = "";
    public string TimeZone { get; set; } = "";
    public bool PricesIncludeTax { get; set; } = true;
    public string TaxLabel { get; set; } = "";
    public string ReceiptHeader { get; set; } = "";
    public string ReceiptFooter { get; set; } = "";
    public string ConsentText { get; set; } = "";
    public string BrandColor { get; set; } = "";
    public string LogoUrl { get; set; } = "";
    public bool ShowroomEnabled { get; set; } = true;
    public bool QuotesEnabled { get; set; } = true;

    /// <summary>Optional: a stock room that sees every order's items with their shelf locations and marks them picked.</summary>
    public bool StockroomEnabled { get; set; }

    /// <summary>Optional: orders for items the branch doesn't have, with deposits and a back-office list of what is still owed.</summary>
    public bool AdvanceOrdersEnabled { get; set; }

    /// <summary>Off (default) = one price for every branch. On = a branch's own price (<see cref="BranchPrice"/>) wins where HQ set one.</summary>
    public bool BranchPricing { get; set; }

    /// <summary>On: the invoice says "VAT REG TIN"; off: "NON VAT REG TIN" (RMO 24-2023).</summary>
    public bool VatRegistered { get; set; } = true;

    /// <summary>Multi mode: head office lets this business edit its own catalogue. Set only by head office, never through <c>SettingsDto</c>.</summary>
    public bool BranchEditsCatalogue { get; set; }

    /// <summary>Minutes without any use before a signed-in screen locks itself; 0 = never. Not applied on the Register or the counter.</summary>
    public int IdleTimeoutMinutes { get; set; } = 5;
    public bool MerchandiseEnabled { get; set; } = true;
    public string HeadingFont { get; set; } = "playfair";
    public string InterfaceFont { get; set; } = "inter";

    /// <summary>Optional: delivery receipts (DR), a delivery document that is billed later as a sales invoice.</summary>
    public bool DrEnabled { get; set; }

    /// <summary>Printed before a DR's number ("DR-000012").</summary>
    public string DrPrefix { get; set; } = "DR";

    /// <summary>A line printed at the foot of every DR.</summary>
    public string DrFooter { get; set; } = "";

    /// <summary>Loyalty points: earned per <see cref="SpendPerPoint"/> paid, spent at <see cref="PointValue"/> each.</summary>
    public bool PointsEnabled { get; set; }
    public decimal SpendPerPoint { get; set; } = 100m;
    public decimal PointValue { get; set; } = 1m;
    public int? DefaultTaxClassId { get; set; }

    public static Task<BusinessSettings> Load(Data.AppDb db, CancellationToken ct) =>
        db.Settings.AsNoTracking().SingleAsync(s => s.Id == 1, ct);
}

/// <summary>A tax rate products can carry ("VAT 12%", "Zero-rated" ...). Rate is a fraction: 0.12 = 12%.</summary>
public class TaxClass
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Rate { get; set; }

    /// <summary>Only meaningful at a 0 rate: true = zero-rated sales, false = VAT-exempt sales.</summary>
    public bool ZeroRated { get; set; }
}

/// <summary>A kind of customer ("Retail", "Contractor", "Wholesale" ...) with the discount it normally gets.</summary>
public class CustomerGroup
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal DefaultDiscountPercent { get; set; }
    public int Sort { get; set; }
}

/// <summary>One fact about a product ("Material: Brass"). <see cref="InCompare"/> puts it on the compare sheet.</summary>
public class ProductAttribute
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public int Sort { get; set; }
    public bool InCompare { get; set; }
}

/// <summary>A choice the customer makes ("Colour: Red|Blue|Black"); values are "|" delimited, price-neutral.</summary>
public class ProductOption
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string Name { get; set; } = "";
    public string Values { get; set; } = "";
    public int Sort { get; set; }

    public IEnumerable<string> ValueList() =>
        Values.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>
/// A discount the law gives a card holder (senior citizen, PWD ...): a percent, and whether the sale is VAT-exempt.
/// Claimed per order with the holder's name and ID.
/// </summary>
public class SpecialDiscount
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Percent { get; set; }
    public bool VatExempt { get; set; }
    public bool IsActive { get; set; } = true;
    public int Sort { get; set; }
}

public enum PriceRuleKind { FixedPrice = 0, PercentOff = 1 }

/// <summary>
/// A special price for a customer group or one customer (exactly one is set), on one product or a whole category
/// (exactly one is set). See <see cref="PriceRules"/> for which rule wins.
/// </summary>
public class PriceRule
{
    public int Id { get; set; }
    public int? CustomerGroupId { get; set; }
    public int? CustomerId { get; set; }
    public int? ProductId { get; set; }

    /// <summary>The managed category's id, so a category rename keeps the rule.</summary>
    public int? CategoryId { get; set; }

    public PriceRuleKind Kind { get; set; }

    /// <summary>The price (FixedPrice) or the percent off (PercentOff).</summary>
    public decimal Value { get; set; }
}

/// <summary>
/// What an invoice says besides the sale itself (one row, Id 1). Business name, address and tax ID come from
/// <see cref="BusinessSettings"/>; PTU, MIN and serial number are per terminal on <see cref="Branch"/>.
/// </summary>
public class InvoiceTemplate
{
    public int Id { get; set; } = 1;
    public string Title { get; set; } = "SALES INVOICE";
    /// <summary>"Own operated by" line; blank hides it.</summary>
    public string OperatedBy { get; set; } = "";
    public string FooterText { get; set; } = "THIS SERVES AS YOUR SALES INVOICE";
    public bool ShowLogo { get; set; } = true;
    public bool ShowCashier { get; set; } = true;
    public bool ShowTerminal { get; set; } = true;
    public bool ShowSoldTo { get; set; } = true;
    public bool ShowVatBreakdown { get; set; } = true;
    public bool ShowWithholding { get; set; }
    /// <summary>Open the invoice for printing as soon as a sale is paid at the Register.</summary>
    public bool AutoPrint { get; set; } = true;

    /// <summary>Business name or style, if different from the registered name (RMC 55-2019); blank hides it.</summary>
    public string BusinessStyle { get; set; } = "";

    /// <summary>The accredited supplier of the POS, printed at the foot of every invoice (RMO 24-2023 7.o).</summary>
    /// <summary>Print the supplier and accreditation lines at the foot of the invoice (they stay saved when off).</summary>
    public bool ShowSupplier { get; set; } = true;
    public string SupplierName { get; set; } = "";
    public string SupplierAddress { get; set; } = "";
    public string SupplierTin { get; set; } = "";
    public string AccreditationNo { get; set; } = "";
    public DateOnly? AccreditationIssued { get; set; }
    public DateOnly? AccreditationValidUntil { get; set; }
}

/// <summary>A product category in the managed list; products carry the name as text.</summary>
public class ProductCategory
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

/// <summary>The uploaded logo, one row (Id 1). Apart from settings so loading them never reads the image.</summary>
public class BusinessLogo
{
    public int Id { get; set; }
    public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = [];
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A product's uploaded photo, one per product, apart from <see cref="Product"/> so catalogue queries never read it.</summary>
public class ProductImage
{
    public int ProductId { get; set; }
    public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = [];
    public DateTime UpdatedAt { get; set; }
}

public enum PointsKind { Earn = 0, Redeem = 1, Return = 2, Adjust = 3 }

/// <summary>
/// One movement of a customer's loyalty points (+ earned, - spent). The balance is the sum; nothing stores it, so it
/// can never drift from its history.
/// </summary>
public class PointsEntry
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public int? OrderId { get; set; }
    public PointsKind Kind { get; set; }
    public int Points { get; set; }
    public string Note { get; set; } = "";

    /// <summary>A manual adjustment's client reference, so a double tap records it once.</summary>
    public Guid? ClientRef { get; set; }

    public int? AssociateId { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>A role: a name and a set of permissions (<see cref="Perm"/>). <c>SystemKey</c> is set for the built-in ones.</summary>
public class RoleDef
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? SystemKey { get; set; }
    public int Sort { get; set; }
    public ICollection<RolePermission> Permissions { get; set; } = new List<RolePermission>();
}

public class RolePermission
{
    public int RoleId { get; set; }
    public string Permission { get; set; } = "";
}

/// <summary><c>SpendGoal</c>: percent off the whole order once its total after line promotions reaches <c>MinimumSpend</c>.</summary>
public enum PromotionKind { PriceOverride = 0, PercentOff = 1, BuyXGetY = 2, Bundle = 3, SpendGoal = 4 }

/// <summary>Which side of the deal a <see cref="PromotionItem"/> is on.</summary>
public enum PromotionItemRole { Target = 0, Buy = 1, Get = 2, BundlePart = 3 }

/// <summary>
/// A deal the till applies by itself while it runs: dates (business-local, both included), optional
/// weekdays and hours, one branch or all, an optional limit and an optional coupon code.
/// </summary>
public class Promotion
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public PromotionKind Kind { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }

    /// <summary>A bit per weekday, Monday = 1 … Sunday = 64; 0 = every day.</summary>
    public int Days { get; set; }

    /// <summary>Both null = all day. From later than To runs past midnight.</summary>
    public TimeOnly? FromTime { get; set; }
    public TimeOnly? ToTime { get; set; }

    /// <summary>Null = every branch.</summary>
    public int? BranchId { get; set; }

    /// <summary>Coupon code, upper case; null = applied without one.</summary>
    public string? Code { get; set; }

    /// <summary>Units (price override, percent off) or times applied (buy X get Y, bundle, spend goal); null = no limit.</summary>
    public int? Limit { get; set; }

    /// <summary>Percent off (PercentOff), or off each "get" unit (BuyXGetY; 100 = free).</summary>
    public decimal Percent { get; set; }
    public int BuyQty { get; set; }
    public int GetQty { get; set; }
    public decimal BundlePrice { get; set; }

    /// <summary>SpendGoal: the order total, after line promotions, that unlocks <see cref="Percent"/> off.</summary>
    public decimal MinimumSpend { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<PromotionItem> Items { get; set; } = new List<PromotionItem>();
}

/// <summary>A product, or a whole category, that a promotion is about.</summary>
public class PromotionItem
{
    public int Id { get; set; }
    public int PromotionId { get; set; }
    public PromotionItemRole Role { get; set; }
    public int? ProductId { get; set; }
    public string? Category { get; set; }

    /// <summary>Promo price (PriceOverride), on the same tax basis as the product's price.</summary>
    public decimal? Price { get; set; }

    /// <summary>Units of this product in one bundle.</summary>
    public int Quantity { get; set; } = 1;
}

/// <summary>A promotion applied to an order: what the receipt prints and what counts against the limit.</summary>
public class OrderPromotion
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int PromotionId { get; set; }

    /// <summary>The promotion's name when applied; survives a rename.</summary>
    public string Name { get; set; } = "";
    public decimal Saving { get; set; }
    public int Units { get; set; }
}

/// <summary>One sign-in: who, where, when, and the last time the tablet was heard from. Active = not signed out and seen in the last few minutes.</summary>
public class UserSession
{
    public Guid Id { get; set; }
    public int AssociateId { get; set; }
    public int BranchId { get; set; }
    public string Name { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public DateTime SignedInAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime? SignedOutAt { get; set; }
}

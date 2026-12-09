/** Wire shapes returned by the API. Enums serialise as their string names. */

/** A role's name; roles are defined in Maintenance, so this is any text. */
export type AssociateRole = string;

export interface PermissionDef {
  key: string;
  section: string;
  label: string;
  /** Shows or hides a page; the data behind it is not otherwise guarded. */
  pageOnly: boolean;
}

export interface RoleInfo {
  id: number;
  name: string;
  isSystem: boolean;
  /** Permissions this built-in role can never lose. */
  locked: string[];
  permissions: string[];
  staffCount: number;
}

export interface RolesData {
  permissions: PermissionDef[];
  roles: RoleInfo[];
}

export interface Category {
  id: number;
  name: string;
  productCount: number;
}

export type OrderStatus = 'Draft' | 'Held' | 'SentToCashier' | 'Quote' | 'Completed' | 'Cancelled';

export type Fulfillment = 'TakeHome' | 'Delivery';

export interface CustomerGroup {
  id: number;
  name: string;
  defaultDiscountPercent: number;
  sort: number;
}

export type PriceRuleKind = 'FixedPrice' | 'PercentOff';

/** What a group or customer pays: on a product (with its catalogue price) or a whole category. */
export interface PriceRuleInput {
  customerGroupId?: number | null;
  customerId?: number | null;
  productId?: number | null;
  categoryId?: number | null;
  kind: PriceRuleKind;
  /** The price (FixedPrice) or the percent off (PercentOff). */
  value: number;
}

export interface PriceRule extends PriceRuleInput {
  id: number;
  sku: string | null;
  productName: string | null;
  cataloguePrice: number | null;
  categoryName: string | null;
}

export type ReturnStatus = 'Draft' | 'PendingApproval' | 'Approved' | 'Rejected';

export type ResolutionChannel = 'StoreCredit' | 'CashRefund' | 'OriginalMethod';

/** Other is a way to pay the business added itself; its name travels with the payment. */
export type TenderMethod = 'Cash' | 'Card' | 'GCash' | 'Maya' | 'Points' | 'Other';

export interface Branch {
  id: number;
  code: string;
  name: string;
  city: string;
  terminalCode: string;
  pickupPoint: string;
}

export interface Associate {
  id: number;
  employeeCode: string;
  name: string;
  role: AssociateRole;
  roleId: number;
  /** Everything this person's role allows (permission keys). */
  permissions: string[];
  branchId: number;
  branchName: string;
  mode: SessionMode;
  username: string;
  /** Signed in with its PIN because it has no password yet; it must choose one. */
  needsPassword: boolean;
}

export type SessionMode = 'staff' | 'client';

export interface TaxClass {
  id: number;
  name: string;
  rate: number;
  /** At a 0 rate: zero-rated sales (true) or VAT-exempt sales (false). */
  zeroRated: boolean;
}

export interface Settings {
  businessName: string;
  taxIdLabel: string;
  taxId: string;
  address: string;
  phone: string;
  currencyCode: string;
  currencySymbol: string;
  locale: string;
  timeZone: string;
  pricesIncludeTax: boolean;
  taxLabel: string;
  receiptHeader: string;
  receiptFooter: string;
  consentText: string;
  brandColor: string;
  logoUrl: string;
  showroomEnabled: boolean;
  quotesEnabled: boolean;
  /** Optional modules, switched on in Maintenance → Business profile. */
  stockroomEnabled: boolean;
  advanceOrdersEnabled: boolean;
  /** Optional: delivery receipts (DR), billed later as a sales invoice. */
  drEnabled: boolean;
  merchandiseEnabled: boolean;
  headingFont: string;
  interfaceFont: string;
  drPrefix: string;
  drFooter: string;
  /** Optional: each branch can have its own price, set by head office. */
  branchPricing: boolean;
  /** On: invoices say VAT REG TIN; off: NON VAT REG TIN. */
  vatRegistered: boolean;
  /** Minutes idle before a screen locks itself; 0 = never. Never applied on the Register or the counter. */
  idleTimeoutMinutes: number;
}

export interface ActiveSession {
  id: string;
  name: string;
  branchId: number;
  branchName: string;
  device: string;
  signedInAt: string;
  lastSeenAt: string;
}

export interface Staff {
  id: number;
  employeeCode: string;
  username: string;
  name: string;
  role: AssociateRole;
  roleId: number;
  branchId: number;
  branchName: string;
  isActive: boolean;
  license?: StaffLicense | null;
}

export interface StaffLicense {
  status: 'Pending' | 'Unassigned' | 'Active' | 'Expired' | 'Unavailable';
  seatCode: string | null;
  expiresAt: string | null;
  pending: boolean;
  assignmentRejected: boolean;
}

export interface LicenseSeat {
  seatId: string;
  seatCode: string;
  expiresAt: string;
}

export interface BusinessLicensing {
  clientId: string | null;
  enforce: boolean;
  firstAdmin: { username: string; license: StaffLicense } | null;
}

export interface ProductSummary {
  id: number;
  sku: string;
  name: string;
  category: string;
  price: number;
  imageUrl: string;
  rooms: string[];
  /** The promo price running now, if a sale lowers this product's price. */
  promoPrice?: number | null;
  /** The promotion this product is in (a sale, a bundle, buy X get Y). */
  promoName?: string | null;
}

export interface Stock {
  branchId: number;
  branchName: string;
  quantity: number;
  aisle: string;
  zoneId: number | null;
  pinX: number | null;
  pinY: number | null;
  /** The option values this row counts ("M • Red"); "" for the product as a whole. */
  variant: string;
}

export interface ProductRow {
  id: number;
  sku: string;
  name: string;
  category: string;
  price: number;
  cost: number;
  barcode: string;
  unit: string;
  active: boolean;
  /** The count at the signed-in branch; null when the branch keeps no record. */
  onHand: number | null;
  imageUrl: string;
  /** Null = the business default class. */
  taxClassId: number | null;
  /** Low below this many; null = the business default. */
  minStock: number | null;
  /** Overstocked above this many; null = no limit. */
  maxStock: number | null;
}

export interface StockRow {
  /** The stored combination ("Size: M"), "" for the product as a whole. */
  variant: string;
  label: string;
  quantity: number;
  /** The bay in words ("Aisle 4, Bay B-12"), and the zone and pin on the branch's floor plan. */
  aisle: string;
  zoneId: number | null;
  pinX: number | null;
  pinY: number | null;
}

export interface ProductAdmin {
  id: number;
  sku: string;
  name: string;
  category: string;
  price: number;
  cost: number;
  barcode: string;
  unit: string;
  taxClassId: number | null;
  active: boolean;
  description: string;
  /** One "Name: Value" per line. */
  attributes: string;
  /** One "Name: A|B|C" per line. */
  options: string;
  stock: StockRow[];
  imageUrl: string;
  /** Every other branch's count, all variants together. */
  otherBranches: { branch: string; quantity: number }[];
  minStock: number | null;
  maxStock: number | null;
}

export type StockFilter = 'all' | 'low' | 'out' | 'over';

export interface ProductList {
  total: number;
  rows: ProductRow[];
  /** How many of the same search are running low or out, whatever the stock filter. */
  low: number;
  out: number;
}

export type ZoneKind = 'area' | 'shelf' | 'rack' | 'table' | 'counter' | 'wall';

export interface FloorZone {
  id: number;
  name: string;
  x: number;
  y: number;
  /** Its extent on the plan (across and down), not how tall it is. */
  width: number;
  height: number;
  kind: ZoneKind;
  /** How tall it stands in the 3D view; 0 = the kind's own default. */
  rise: number;
  /** Stock rows sitting on it (staff only; 0 in client mode). */
  used: number;
}

export interface FloorPlan {
  width: number;
  height: number;
  zones: FloorZone[];
}

/** A zone as saved; a null id is a new piece. */
export interface FloorZoneWrite {
  id: number | null;
  name: string;
  kind: ZoneKind;
  x: number;
  y: number;
  width: number;
  height: number;
  rise: number;
}

export interface FloorPlanWrite {
  width: number;
  height: number;
  zones: FloorZoneWrite[];
}

export interface LocationInput {
  variant: string;
  zoneId: number | null;
  aisle: string;
  pinX: number | null;
  pinY: number | null;
}

export interface ProductAttribute {
  name: string;
  value: string;
  /** Shown as a row on the compare sheet. */
  inCompare: boolean;
}

/** A price-neutral choice; the first value is the default. */
export interface ProductOption {
  name: string;
  values: string[];
}

export interface OptionChoice {
  name: string;
  value: string;
}

export interface ProductDetail extends ProductSummary {
  barcode: string;
  unit: string;
  attributes: ProductAttribute[];
  options: ProductOption[];
  availableHere: boolean;
  /** Empty in client mode. */
  stock: Stock[];
  description: string;
}

export interface OrderMoney {
  subtotal: number;
  discount: number;
  netMerchandise: number;
  tax: number;
  taxIncluded: boolean;
  total: number;
  /** The promotions' part of the discount; the rest is the trade tier. */
  promoDiscount: number;
}

export interface OrderCustomer {
  id: number | null;
  name: string;
  group: string;
  tradeDiscountPercent: number;
}

export interface OrderLine {
  unit: string;
  fuelDeliveryId?: number | null;
  fuelLiters?: number | null;
  fuelPricePerLiter?: number | null;
  id: number;
  productId: number;
  sku: string;
  name: string;
  imageUrl: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
  options: OptionChoice[];
  details: string;
  /** This line's share of the promotion savings. */
  promoDiscount: number;
  /** Units ordered beyond what the shelf had, still waiting for stock (advance orders). */
  backorder: number;
  /** Units the stock room has picked. */
  picked: number;
}

export interface OrderSummary {
  number: string;
  status: OrderStatus;
  customer: OrderCustomer;
  money: OrderMoney;
  lineCount: number;
  itemCount: number;
  fulfillment: Fulfillment;
  associateName: string;
  createdAt: string;
  sentAt: string | null;
  validUntil: string | null;
  receiptNumber: string | null;
  /** The stock room's progress; null when the order is not for the stock room. */
  pick: PickProgress | null;
  /** The delivery receipt the stock left on ("DR-000012"); null when there is none. */
  drNumber: string | null;
  /** The last 4 characters of the customer card that identified the customer; null when they were picked by hand. */
  cardLast4: string | null;
}

export interface Payment {
  id: number;
  method: TenderMethod;
  methodName: string | null;
  amount: number;
  tendered: number;
  changeGiven: number;
  receivedAt: string;
  receivedBy: string;
  reference: string | null;
  bank: string | null;
  paidOn: string | null;
}

/** How card, GCash, Maya and the ways to pay the business added are taken: offered or not, and which details the cashier must enter. */
export interface TenderSetup {
  /** Set for an added way to pay (method Other), null for card, GCash and Maya. */
  id: number | null;
  method: 'Card' | 'GCash' | 'Maya' | 'Other';
  name: string | null;
  enabled: boolean;
  askReference: boolean;
  askBank: boolean;
  askDate: boolean;
}

/** What a card or e-wallet payment records; blank when its setup does not ask. */
export interface TenderDetails {
  /** The added way to pay's name, when the method is Other. */
  methodName?: string;
  reference?: string;
  bank?: string;
  /** yyyy-mm-dd */
  paidOn?: string;
}

export interface OrderDetail {
  summary: OrderSummary;
  branchName: string;
  pickupPoint: string;
  lines: OrderLine[];
  paid: number;
  balance: number;
  payments: Payment[];
  couponCode: string | null;
  promotions: { name: string; saving: number }[];
  special: SpecialClaim | null;
  /** Loyalty points the customer earned when this sale was paid. */
  pointsEarned: number;
  /** The stock room's progress; null when the order is not for it. */
  pick: PickProgress | null;
  /** Some of it was ordered beyond the shelf's stock: a part payment is a deposit, not the invoice. */
  advance: boolean;
}

/** Points earned per spendPerPoint paid; each worth pointValue when spent. */
export interface Loyalty {
  pointsEnabled: boolean;
  spendPerPoint: number;
  pointValue: number;
}

export type PointsKind = 'Earn' | 'Redeem' | 'Return' | 'Adjust';

export interface PointsEntry {
  id: number;
  kind: PointsKind;
  points: number;
  note: string;
  /** The receipt (or order) number it came from. */
  orderNumber: string | null;
  createdAt: string;
}

export interface CustomerPoints {
  balance: number;
  /** The latest 50, newest first. */
  entries: PointsEntry[];
}

/** A statutory discount (SC, PWD ...) claimed on an order; discount is 0 when another deal was worth more. */
export interface SpecialClaim {
  code: string;
  name: string;
  percent: number;
  vatExempt: boolean;
  holderName: string;
  holderIdNumber: string;
  holderTin: string | null;
  discount: number;
  vatAdjustment: number;
}

/** A statutory discount type, edited under Maintenance → Discounts. */
export interface SpecialDiscount {
  id: number;
  code: string;
  name: string;
  percent: number;
  vatExempt: boolean;
  isActive: boolean;
  sort: number;
}

export type PromotionKind = 'PriceOverride' | 'PercentOff' | 'BuyXGetY' | 'Bundle' | 'SpendGoal';
export type PromotionItemRole = 'Target' | 'Buy' | 'Get' | 'BundlePart';

export interface PromotionItem {
  role: PromotionItemRole;
  productId: number | null;
  productName?: string | null;
  productPrice?: number | null;
  category: string | null;
  price: number | null;
  quantity: number;
}

/** A promotion as it is set up. Dates are "yyyy-mm-dd", times "hh:mm:ss"; <code>days</code> is Monday = 1 … Sunday = 64, 0 = every day. */
export interface PromotionInput {
  name: string;
  kind: PromotionKind;
  startsOn: string;
  endsOn: string;
  days: number;
  fromTime: string | null;
  toTime: string | null;
  branchId: number | null;
  code: string | null;
  limit: number | null;
  percent: number;
  buyQty: number;
  getQty: number;
  bundlePrice: number;
  /** SpendGoal: the order total, after line promotions, that unlocks <code>percent</code> off. */
  minimumSpend: number;
  isActive: boolean;
  items: PromotionItem[];
}

export interface Promotion extends PromotionInput {
  id: number;
  /** Units (or times) used on paid orders. */
  used: number;
  saved: number;
  runningNow: boolean;
}

export interface QueueItem {
  summary: OrderSummary;
  paid: number;
  balance: number;
  waitingMinutes: number;
  pick: PickProgress | null;
}

/** Units picked, units to pick in all, units still waiting for stock. */
export interface PickProgress {
  picked: number;
  total: number;
  waiting: number;
}

export interface StockroomLine {
  id: number;
  name: string;
  details: string;
  quantity: number;
  picked: number;
  /** Units still waiting for stock, which cannot be picked yet. */
  waiting: number;
  /** Where it sits on the shelf, as the stock count keeps it ("Aisle 4, Bay B-12"). */
  location: string;
  zone: string;
  zoneId: number | null;
  pinX: number | null;
  pinY: number | null;
}

export interface StockroomOrder {
  number: string;
  customer: string;
  sentAt: string;
  paid: boolean;
  /** Something was paid (a deposit) but not all of it. */
  partPaid: boolean;
  lines: StockroomLine[];
}

export interface PayPayload extends TenderDetails {
  method: TenderMethod;
  amount: number;
  tendered?: number;
  clientRef: string;
}

export interface PaymentResult {
  order: OrderDetail;
  payment: Payment | null;
  paid: number;
  balance: number;
  change: number;
  stockWarnings: string[];
}

export interface Shift {
  id: number;
  branchId: number;
  associateId: number;
  associateName: string;
  openedAt: string;
  openingCash: number;
  status: 'Open' | 'Closed';
  tillNumber?: number | null;
  tillLabel?: string | null;
}

export interface ShiftReading {
  shiftId: number;
  transactionCount: number;
  salesTotal: number;
  cashSales: number;
  nonCashSales: number;
  cashRefunds: number;
  cashIn: number;
  cashOut: number;
  openingCash: number;
  expectedCash: number;
  /** Taken on advance orders and not yet sales: in the drawer, not on an invoice. */
  deposits: number;
  generatedAt: string;
}

export interface AuditEvent {
  id: number;
  actorAssociateId: number | null;
  actorName?: string | null;
  createdAt: string;
  action: string;
  entityType: string;
  entityId: string | null;
  oldValuesJson: string | null;
  newValuesJson: string | null;
  reason: string | null;
}

export interface CartLineInput {
  fuelDeliveryId?: number | null;
  productId: number;
  quantity: number;
  /** Option name to chosen value; a missing option takes its first value. */
  options?: Record<string, string>;
  /** Old shape, only in outbox entries queued before the upgrade; the API maps them. */
  finish?: string;
  colorTemp?: string;
  size?: string;
}

export interface CustomerSummary {
  id: number;
  name: string;
  groupId: number | null;
  group: string;
  company: string;
  mobile: string;
  email: string;
  tradeDiscountPercent: number;
  orderCount: number;
  openQuoteCount: number;
  totalSpend: number;
  lastPurchaseAt: string | null;
  consentAt: string | null;
  /** The business-wide client code, branch code and a running number. */
  customerCode: string | null;
}

export interface CustomerDetail {
  summary: CustomerSummary;
  address: string;
  tin: string;
  notes: string;
  recentOrders: OrderSummary[];
  quotes: OrderSummary[];
  wishlists: Wishlist[];
  /** The customer's NFC/RFID card number; null = no card. */
  cardUid: string | null;
}

export interface ReturnSourceLine {
  orderLineId: number;
  sku: string;
  name: string;
  details: string;
  purchasedQuantity: number;
  alreadyReturnedQuantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface ReturnSource {
  orderNumber: string;
  receiptNumber: string;
  issuedAt: string;
  customerName: string;
  tradeDiscountPercent: number;
  branchName: string;
  daysRemaining: number;
  eligible: boolean;
  lines: ReturnSourceLine[];
}

export interface ReturnLine {
  orderLineId: number;
  name: string;
  details: string;
  quantity: number;
  reason: string;
  lineRefund: number;
}

export interface ReturnClaim {
  number: string;
  orderNumber: string;
  status: ReturnStatus;
  resolution: ResolutionChannel;
  inspectionNotes: string;
  grossValue: number;
  tradeReversal: number;
  refundTotal: number;
  createdAt: string;
  approvedAt: string | null;
  associateName: string;
  lines: ReturnLine[];
  approvedByName: string | null;
}

export interface WishlistLine {
  productId: number;
  sku: string;
  name: string;
  imageUrl: string;
  quantity: number;
  options: OptionChoice[];
  /** Client-side only, for the spend goal bar; never sent (the server re-prices). */
  unitPrice?: number;
}

export interface SpendGoal {
  id: number;
  name: string;
  minimumSpend: number;
  percent: number;
}

export interface Wishlist {
  id: number;
  createdAt: string;
  mobile: string | null;
  itemCount: number;
  lines: WishlistLine[];
  orderNumber: string | null;
}

export interface ClaimResult {
  order: OrderDetail;
  skipped: string[];
}

export interface MoneyCount {
  amount: number;
  count: number;
}

export interface MyDay {
  paidToday: MoneyCount;
  monthToDate: MoneyCount;
  atCounter: OrderSummary[];
  openQuotes: OrderSummary[];
  unclaimedWishlists: number;
}

export interface ImportSkip {
  row: number;
  reason: string;
}

export interface ImportResult {
  kind: string;
  inserted: number;
  updated: number;
  skipped: ImportSkip[];
  /** True when the file was only checked: nothing was saved. */
  preview?: boolean;
}

/** Money in a set of sales, split the BIR way (api/Reports.cs). */
export interface SalesFigures {
  receipts: number;
  gross: number;
  discount: number;
  sales: number;
  returns: number;
  netSales: number;
  vatable: number;
  tax: number;
  exempt: number;
  voidCount: number;
  voids: number;
  /** Statutory discounts by code (SC, PWD ...). */
  special: Record<string, number>;
  vatAdjustment: number;
  /** Zero-rated sales, kept apart from the VAT-exempt ones in `exempt`. */
  zeroRated: number;
}

export interface TenderTotal {
  method: string;
  count: number;
  amount: number;
}

export interface SalesReport {
  figures: SalesFigures;
  days: { date: string; receipts: number; gross: number; discount: number; sales: number }[];
  tenders: TenderTotal[];
  categories: { category: string; quantity: number; amount: number }[];
  sellers: { name: string; receipts: number; sales: number }[];
}

/** An X-reading (open shift) or Z-reading (closed shift). */
export interface Reading {
  shiftId: number;
  kind: 'X' | 'Z';
  zCounter: number | null;
  /** Times the accumulated grand total filled its 12 digits and started again (the Z-reading's reset counter). */
  resetCounter: number;
  branch: string;
  terminal: string;
  cashier: string;
  openedAt: string;
  closedAt: string | null;
  generatedAt: string;
  beginReceipt: string | null;
  endReceipt: string | null;
  figures: SalesFigures;
  tenders: TenderTotal[];
  openingCash: number;
  cashIn: number;
  cashOut: number;
  cashRefunds: number;
  expectedCash: number;
  /** Taken on advance orders and not yet sales: in the drawer, not on an invoice. */
  deposits: number;
  actualCash: number | null;
  variance: number | null;
  previousAccumulated: number;
  presentAccumulated: number;
  /** Set on an end-of-day Z-reading. */
  zId: number | null;
  businessDate: string | null;
  /** True from the second print on: the slip says REPRINT with printedAt. */
  reprint: boolean;
  printedAt: string | null;
  /** What the voids were: paid invoices with what was handed back, and unpaid tickets. */
  voidDetail?: { paidCount: number; paidTotal: number; refundedCash: number; refundedOther: number; unpaidCount: number; unpaidTotal: number; firstVoidNo: string | null; lastVoidNo: string | null };
  manualInvoiceFrom: string | null;
  manualInvoiceTo: string | null;
  remarks: string | null;
  /** Registered name, TIN with branch code, MIN, serial number and PTU, as on the invoice. */
  header: InvoiceHeader | null;
}

/** One end-of-day Z-reading in the list. */
export interface ZRow {
  id: number;
  zCounter: number;
  resetCounter: number;
  businessDate: string;
  closedAt: string;
  closedBy: string;
  prevAccum: number;
  presAccum: number;
  prints: number;
}

/** Where the business day stands at the till (api/till/day). */
export interface TillDay {
  businessDate: string;
  /** Closed tills not yet read into a Z-reading. */
  waiting: number;
  open: boolean;
  zDone: boolean;
}

export interface ShiftRow {
  id: number;
  cashier: string;
  openedAt: string;
  closedAt: string | null;
  status: 'Open' | 'Closed';
}

/** How an invoice read when it was issued (api/Invoices.cs InvoiceSnapshot). */
export interface InvoiceHeader {
  title: string;
  businessName: string;
  operatedBy: string;
  branch: string;
  address: string;
  phone: string;
  taxIdLabel: string;
  taxId: string;
  taxLabel: string;
  terminal: string;
  machineId: string;
  serialNumber: string;
  ptuNumber: string;
  ptuDateIssued: string | null;
  resetCounter: number;
  footerText: string;
  logoUrl: string;
  pricesIncludeTax: boolean;
  showLogo: boolean;
  showCashier: boolean;
  showTerminal: boolean;
  showSoldTo: boolean;
  showVatBreakdown: boolean;
  showWithholding: boolean;
  /** Absent on invoices issued before the VAT wording existed: they keep the old tax ID line. */
  vatRegistered?: boolean | null;
  birBranchCode?: string;
  businessStyle?: string;
  supplierName?: string;
  supplierAddress?: string;
  supplierTin?: string;
  accreditationNo?: string;
  accreditationIssued?: string | null;
  accreditationValidUntil?: string | null;
  /** False hides the supplier and accreditation lines; they stay saved. */
  showSupplier?: boolean;
}

/** A BIR sales invoice, every figure worked out by the server. */
export interface Invoice {
  header: InvoiceHeader;
  number: string;
  legacy: boolean;
  /** False until the business tax ID and the terminal's PTU and machine number are set. */
  valid: boolean;
  orderNumber: string;
  resetCounter: string;
  cashier: string;
  paidAt: string;
  lines: { name: string; details: string; quantity: number; unitPrice: number; amount: number; unit?: string }[];
  totalSales: number;
  lessVat: number;
  netOfVat: number;
  discountLabel: string;
  discountValue: number;
  addVat: number;
  withholding: number;
  amountDue: number;
  amountReceived: number;
  change: number;
  paymentMethod: string;
  discountFirst: boolean;
  tenders?: { label: string; amount: number; tendered: number; change: number }[];
  vatableSales: number;
  vatAmount: number;
  zeroRatedSales: number;
  vatExemptSales: number;
  soldTo: { name: string; tin: string; address: string; discountId: string };
  pointsEarned: number;
  reprint: boolean;
  printedAt: string | null;
  /** Last 4 of the card that identified the customer. */
  card: string | null;
  /** The customer's points after this sale. */
  pointsBalance: number | null;
  /** The invoice was voided: it prints marked VOID with the reason. */
  voided?: boolean;
  voidReason?: string | null;
}

export interface InvoiceTemplate {
  title: string;
  operatedBy: string;
  footerText: string;
  showLogo: boolean;
  showCashier: boolean;
  showTerminal: boolean;
  showSoldTo: boolean;
  showVatBreakdown: boolean;
  showWithholding: boolean;
  /** Open the invoice for printing as soon as a sale is paid at the Register. */
  autoPrint: boolean;
  businessStyle: string;
  supplierName: string;
  supplierAddress: string;
  supplierTin: string;
  accreditationNo: string;
  accreditationIssued: string | null;
  accreditationValidUntil: string | null;
  showSupplier: boolean;
}

export interface InvoiceTerminal {
  branchId: number;
  name: string;
  terminalCode: string;
  address: string;
  ptuNumber: string;
  ptuDateIssued: string | null;
  machineId: string;
  serialNumber: string;
  nextInvoiceNo: number;
  /** True once the terminal has issued an invoice: its numbering can no longer be set. */
  locked: boolean;
  birBranchCode: string;
}

export interface InvoiceSetup {
  template: InvoiceTemplate;
  terminals: InvoiceTerminal[];
}

export interface AdvanceLine {
  name: string;
  details: string;
  quantity: number;
  /** Units still waiting for stock. */
  waiting: number;
}

/** An advance order that is not complete: owing a balance, or paid and short of stock. */
export interface AdvanceOrder {
  number: string;
  /** The sales invoice number; null until the order is paid in full. */
  invoice: string | null;
  customer: string;
  sentAt: string;
  total: number;
  paid: number;
  balance: number;
  status: 'Waiting for stock' | 'Ready: balance due' | 'Paid: waiting for stock';
  lines: AdvanceLine[];
}

export interface DepositSlip {
  businessName: string;
  branch: string;
  address: string;
  phone: string;
  taxIdLabel: string;
  taxId: string;
  order: string;
  customer: string;
  printedAt: string;
  lines: AdvanceLine[];
  total: number;
  paid: number;
  balance: number;
  payments: { no: number | null; at: string; method: string; amount: number }[];
}

/** Station activity on the current business date. */
export interface DashboardData {
  branch: string;
  at: string;
  sales: number;
  transactions: number;
  liters: number;
  fuelByGrade: { grade: string; liters: number; amount: number }[];
  tanks: { id: number; code: string; name: string; grade: string; capacityLiters: number; bookLiters: number; lastMeasurement: number | null }[];
  pendingCount: number;
  pendingAmount: number;
  activePumps: number;
  openTill: { cashier: string; openedAt: string } | null;
  lastShift: { id: number; closedAt: string | null; variance: number | null } | null;
  meterDifferences: number;
  zReadingDone: boolean;
}

/** Where an order is today: waiting for payment, part paid, waiting for stock, being prepared, complete or voided. */
export type TodayStage = 'unpaid' | 'part' | 'waiting' | 'preparing' | 'complete' | 'voided';

export interface TodayOrder {
  number: string;
  customer: string;
  associate: string;
  at: string;
  items: number;
  total: number;
  paid: number;
  balance: number;
  stage: TodayStage;
  pick: PickProgress | null;
  receipt: string | null;
  dr: string | null;
}

/** A delivery receipt as it prints. */
export interface DrReceipt {
  number: string;
  businessName: string;
  branch: string;
  address: string;
  phone: string;
  taxIdLabel: string;
  taxId: string;
  issuedAt: string;
  customer: string;
  customerAddress: string;
  issuedBy: string;
  reference: string | null;
  notes: string | null;
  items: { name: string; options: string; quantity: number; unitPrice: number; lineTotal: number }[];
  subtotal: number;
  discount: number;
  total: number;
  status: 'Open' | 'Billed' | 'Cancelled';
  order: string;
  invoice: string | null;
  footer: string;
  card: string | null;
  pointsBalance: number | null;
}

/** One row of the Deliveries list. */
export interface DrRow {
  number: string;
  order: string;
  issuedAt: string;
  customer: string;
  issuedBy: string;
  units: number;
  total: number;
  status: 'Open' | 'Billed' | 'Cancelled';
  invoice: string | null;
  ageDays: number;
  overdue: boolean;
  cancelReason: string | null;
}

/** One sales invoice or delivery receipt in the internal register. */
export interface DocumentRow {
  type: 'SI' | 'DR';
  number: string;
  at: string;
  customer: string;
  cashier: string;
  lines: number;
  quantity: number;
  amount: number;
  payment: string;
  status: string;
  related: string | null;
}

/** The delivery receipts of one till session. Outstanding counts every open DR at the branch. */
export interface DrReadingBlock {
  issuedCount: number;
  issuedValue: number;
  firstNumber: string | null;
  lastNumber: string | null;
  billedCount: number;
  billedValue: number;
  openCount: number;
  openValue: number;
  cancelledCount: number;
  cancelledValue: number;
  outstandingCount: number;
  outstandingValue: number;
  outstandingOldestDays: number;
}

/** An internal X (open till) or Z (closed till): the till's own reading plus its delivery receipts. */
export interface InternalShiftReading {
  si: Reading;
  dr: DrReadingBlock;
  docs: 'both' | 'si' | 'dr';
  combinedValue: number;
}

export type TransferStatus = 'Draft' | 'Sent' | 'OutForDelivery' | 'Received' | 'Cancelled';

export interface TransferRow {
  id: number;
  number: string;
  from: string;
  to: string;
  /** Null on the side of a transfer between businesses that is not this business's own branch. */
  fromBranchId: number | null;
  toBranchId: number | null;
  status: TransferStatus;
  lines: number;
  units: number;
  createdAt: string;
  sentAt: string | null;
  dispatchedAt: string | null;
  receivedAt: string | null;
  /** The other business's name, code and branch id when this is a transfer between businesses. */
  business?: string | null;
  businessCode?: string | null;
  businessBranchId?: number | null;
  /** "out" when this branch sent it, "in" when it is coming here. */
  direction: 'out' | 'in';
  ageDays: number;
}

export interface TransferBusiness {
  code: string;
  name: string;
  branches: { id: number; name: string }[];
}

export interface TransferLine {
  id: number;
  productId: number;
  sku: string;
  name: string;
  options: string;
  label: string;
  sent: number;
  received: number | null;
  reason: string | null;
}

export interface TransferDetail {
  row: TransferRow;
  reference: string | null;
  notes: string | null;
  createdBy: string;
  sentBy: string | null;
  dispatchedBy: string | null;
  receivedBy: string | null;
  cancelReason: string | null;
  lines: TransferLine[];
  canEdit: boolean;
  canSend: boolean;
  canDispatch: boolean;
  canReceive: boolean;
  canCancel: boolean;
}

/** A product with this branch's stock rows, for building a transfer. */
export interface TransferProduct {
  id: number;
  sku: string;
  name: string;
  category: string;
  stock: { variant: string; label: string; quantity: number }[];
}

export interface TransferInput {
  toBranchId: number;
  /** Another business's code (separate-businesses mode); toBranchId is then a branch of that business. */
  toBusiness?: string;
  reference?: string;
  notes?: string;
  lines: { productId: number; options: string; quantity: number }[];
}

export interface AdminBranch {
  id: number;
  code: string;
  name: string;
  city: string;
  terminalCode: string;
  pickupPoint: string;
  address: string;
  planWidth: number;
  planHeight: number;
  isActive: boolean;
  footerText: string | null;
  staff: number;
  ptuNumber: string;
  machineId: string;
  serialNumber: string;
  birBranchCode: string;
  /** Staff without the "sign in from anywhere" permission can only sign in within geoRadiusM metres of the pin. */
  geoEnabled: boolean;
  geoLat: number | null;
  geoLng: number | null;
  geoRadiusM: number;
}

export type AdminBranchInput = Omit<AdminBranch, 'id' | 'staff' | 'ptuNumber' | 'machineId' | 'serialNumber'>;

export interface BranchStockRow {
  branchId: number;
  code: string;
  name: string;
  outOfStock: number;
  low: number;
  over: number;
  units: number;
}

export interface TopProductRow {
  sku: string;
  name: string;
  category: string;
  quantity: number;
  amount: number;
}

export interface CatalogItem {
  productId: number;
  sku: string;
  name: string;
  category: string;
  imageUrl: string;
  basePrice: number;
  /** Units at the chosen branch, or across all branches when none is chosen. */
  quantity: number;
  branchesStocked: number;
  branchPrice: number | null;
  productMin: number | null;
  productMax: number | null;
  branchMin: number | null;
  branchMax: number | null;
}

export interface CatalogPage {
  total: number;
  items: CatalogItem[];
  categories: string[];
}

export interface ProductBranchRow {
  branchId: number;
  code: string;
  name: string;
  quantity: number;
  branchPrice: number | null;
  branchMin: number | null;
  branchMax: number | null;
}

export interface ProductBranches {
  product: CatalogItem;
  branches: ProductBranchRow[];
}

export interface OverviewBranch {
  branchId: number;
  code: string;
  name: string;
  receipts: number;
  gross: number;
  discount: number;
  sales: number;
  returns: number;
  netSales: number;
  voids: number;
  average: number;
}

export interface Overview {
  /** Businesses whose database could not be read just now (head office, multi mode). */
  unavailable: string[];
  totals: OverviewBranch;
  branches: OverviewBranch[];
  days: { date: string; receipts: number; sales: number }[];
  tenders: { method: string; count: number; amount: number }[];
  categories: { category: string; quantity: number; amount: number }[];
}

export interface TenantRow {
  code: string;
  name: string;
  host: string;
  isActive: boolean;
  isHq: boolean;
  businessName: string | null;
  taxId: string | null;
  vatRegistered: boolean | null;
  /** False when the business's database could not be reached just now. */
  available: boolean;
}

export interface TenantInput {
  code: string;
  name: string;
  host: string;
  businessName: string;
  taxId: string;
  vatRegistered: boolean;
  birBranchCode: string;
  adminUsername: string;
  adminPassword: string;
}

export interface BranchProfile {
  name: string;
  city: string;
  address: string;
  terminalCode: string;
  pickupPoint: string;
  ptuNumber: string;
  ptuDateIssued: string | null;
  machineId: string;
  serialNumber: string;
  birBranchCode: string;
  geoEnabled: boolean;
  geoLat: number | null;
  geoLng: number | null;
  geoRadiusM: number;
}

export interface TenantProfile {
  settings: Settings;
  branch: BranchProfile;
  branchEditsCatalogue: boolean;
}

export interface PublishDetail {
  newProducts: number;
  changedProducts: number;
  unchangedProducts: number;
  newSamples: string[];
  changedSamples: string[];
  categoriesAdded: string[];
  taxClassesAdded: string[];
  taxClassesChanged: number;
  groupsAdded: string[];
  groupsChanged: number;
}

export interface PublishResult {
  code: string;
  name: string;
  ok: boolean;
  created: number;
  updated: number;
  error: string | null;
  detail: PublishDetail | null;
}

export interface ProductPresence {
  businesses: { code: string; name: string }[];
  /** By SKU: the businesses that carry it, with their own price, retired state and count on hand. */
  presence: Record<string, { code: string; price: number; active: boolean; onHand: number }[]>;
  unavailable: string[];
}

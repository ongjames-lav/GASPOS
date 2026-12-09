import { apiUrl, deviceId } from './paths';
import type {
  SpendGoal,
  Associate,
  BusinessLicensing,
  LicenseSeat,
  StaffLicense,
  Category,
  Promotion,
  PromotionInput,
  ProductAdmin,
  ProductList,
  StockFilter,
  DashboardData,
  AdminBranch,
  TenantRow,
  PublishResult,
  TransferBusiness,
  ActiveSession,
  ProductPresence,
  TenantInput,
  TenantProfile,
  AdminBranchInput,
  CatalogPage,
  ProductBranches,
  Overview,
  BranchStockRow,
  TopProductRow,
  TransferRow,
  TransferDetail,
  TransferProduct,
  TransferInput,
  TodayOrder,
  DrReceipt,
  DrRow,
  DocumentRow,
  InternalShiftReading,
  ShiftRow,
  RoleInfo,
  RolesData,
  StockRow,
  StockroomOrder,
  AdvanceOrder,
  DepositSlip,
  AuditEvent,
  Branch,
  CartLineInput,
  ClaimResult,
  CustomerDetail,
  CustomerSummary,
  CustomerGroup,
  CustomerPoints,
  Loyalty,
  TenderSetup,
  PriceRule,
  PriceRuleInput,
  PriceRuleKind,
  FloorPlan,
  FloorPlanWrite,
  LocationInput,
  Fulfillment,
  ImportResult,
  MyDay,
  OrderDetail,
  OrderStatus,
  OrderSummary,
  PayPayload,
  PaymentResult,
  QueueItem,
  ProductDetail,
  ProductSummary,
  ReturnClaim,
  ReturnSource,
  Settings,
  TaxClass,
  Staff,
  ResolutionChannel,
  Shift,
  SpecialDiscount,
  Invoice,
  InvoiceSetup,
  InvoiceTemplate,
  InvoiceTerminal,
  ShiftReading,
  TillDay,
  Reading,
  Wishlist,
} from './types';
import { getBusiness } from './screens/admin/business';

/** Fired on every 403 so App can send a client-mode tablet back to its own screens. */
export const FORBIDDEN_EVENT = 'ilaw:forbidden';

/** Carries the status and the parsed body so callers can read error details. */
export class ApiError extends Error {
  status: number;
  payload: unknown;

  constructor(status: number, message: string, payload?: unknown) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.payload = payload;
  }
}

/**
 * "mode:branch" of the signed-in session. The service worker keeps catalogue copies per scope, so a
 * client-mode tablet is never handed a staff copy (with stock counts) of the same product.
 */
let cacheScope: string | null = null;
export const setCacheScope = (scope: string | null) => {
  cacheScope = scope;
  reads.clear();
};

/** Identical GETs share one request; the catalogue and category lists are also reused for a minute. Any write drops them. */
const reads = new Map<string, { at: number; promise: Promise<unknown> }>();
const REUSE_MS = 60_000;
const reusable = (path: string) => /^api\/(products(\?|$)|categories$)/.test(path);

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  if (init.method && init.method !== 'GET') reads.clear();
  const headers: Record<string, string> = {
    ...(init.headers as Record<string, string> | undefined),
    'X-Device-Id': deviceId(),
  };
  if (cacheScope) headers['X-Cache-Scope'] = cacheScope;
  // FormData sets its own multipart boundary.
  if (init.body !== undefined && !(init.body instanceof FormData)) headers['Content-Type'] = 'application/json';

  const response = await fetch(apiUrl(path), { credentials: 'include', ...init, headers });

  if (response.status === 204) return undefined as T;

  const text = await response.text();
  let body: unknown = null;
  if (text) {
    try {
      body = JSON.parse(text);
    } catch {
      body = null;
    }
  }

  if (!response.ok) {
    if (response.status === 403) window.dispatchEvent(new Event(FORBIDDEN_EVENT));

    const record = (body ?? {}) as Record<string, unknown>;

    // Results.Problem puts the useful sentence in detail and a generic reason phrase in
    // title ("Forbidden"); hand-written JSON bodies only carry title. Prefer the specific one.
    const message = String(record.detail ?? record.title ?? `Request failed (${response.status})`);
    throw new ApiError(response.status, message, body);
  }

  return body as T;
}

const get = <T>(path: string): Promise<T> => {
  const hit = reads.get(path);
  if (hit && Date.now() - hit.at < (reusable(path) ? REUSE_MS : 1500)) return hit.promise as Promise<T>;
  const promise = request<T>(path);
  reads.set(path, { at: Date.now(), promise });
  promise.catch(() => reads.delete(path));
  return promise;
};

const post = <T>(path: string, body?: unknown) =>
  request<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });

const put = <T>(path: string, body: unknown) =>
  request<T>(path, { method: 'PUT', body: JSON.stringify(body) });

function query(params: Record<string, string | number | boolean | undefined | null>): string {
  const search = new URLSearchParams();
  for (const [name, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '' && value !== 'All') {
      search.set(name, String(value));
    }
  }
  const encoded = search.toString();
  return encoded ? `?${encoded}` : '';
}

export interface CartPayload {
  customerId?: number | null;
  fulfillment?: Fulfillment;
  lines?: CartLineInput[];
  /** Absent or null removes the coupon: the cart is replaced whole. */
  couponCode?: string | null;
  /** The card just tapped, so the server records that it identified the customer. */
  cardUid?: string;
}

export interface CreateOrderPayload extends CartPayload {
  clientRef?: string;
}

export interface CreateCustomerPayload {
  name: string;
  groupId: number;
  company?: string;
  mobile?: string;
  email?: string;
  address?: string;
  tin?: string;
  tradeDiscountPercent?: number;
  notes?: string;
  consent?: boolean;
}

export interface SaveWishlistPayload {
  clientRef: string;
  lines: CartLineInput[];
  mobile?: string;
  consent: boolean;
}

export interface CreateReturnPayload {
  orderNumber: string;
  lines: { orderLineId: number; quantity: number; reason: string }[];
  resolution: ResolutionChannel;
  inspectionNotes?: string;
}

export const api = {
  fuelSetup: () => get<{ grades: FuelGrade[]; positions: FuelPosition[]; tanks: { id: number; code: string; name: string; gradeId: number; capacityLiters: number; active: boolean }[] }>('api/fuel/setup'),
  units: () => get<FuelUnit[]>('api/fuel/units'),
  saveUnit: (unit: FuelUnit) => put<FuelUnit>('api/fuel/units', unit),
  saveFuelGrade: (grade: Omit<FuelGrade, 'id'> & { id?: number }) => put<{ id: number }>('api/fuel/grades', grade),
  saveFuelPosition: (position: Pick<FuelPosition, 'label' | 'gradeId' | 'active' | 'tankId'> & { id?: number }) =>
    put<{ id: number }>('api/fuel/positions', position),
  fuelRegister: () => get<FuelStation>('api/fuel/register'),
  recordFuel: (delivery: { clientRef: string; positionId: number; stationShiftId: number; liters: number }) =>
    post<{ id: number }>('api/fuel/deliveries', delivery),
  fuelReconciliation: (shiftId?: number) => get<FuelReconciliation>(`api/fuel/reconciliation${shiftId ? `?shiftId=${shiftId}` : ''}`),
  fuelOperations: () => get<FuelOperationsData>('api/fuel/operations'),
  saveFuelTank: (tank: { id?: number; code: string; name: string; gradeId: number; capacityLiters: number; varianceToleranceLiters: number; active: boolean }) => put<{ id: number }>('api/fuel/tanks', tank),
  saveFuelSupplier: (supplier: Omit<FuelSupplier, 'id'> & { id?: number }) => put<{ id: number }>('api/fuel/suppliers', supplier),
  openingFuelBalance: (tankId: number, payload: { clientRef: string; measuredLiters: number; rawLevel?: number; rawUnit?: string; resolutionLiters: number; reason: string }) =>
    post<{ movementId: number; duplicate?: boolean }>(`api/fuel/tanks/${tankId}/opening-balance`, payload),
  measureFuelTank: (tankId: number, payload: { clientRef: string; observedLiters: number; rawLevel?: number; rawUnit?: string; resolutionLiters: number; notes?: string }) =>
    post<{ id: number }>(`api/fuel/tanks/${tankId}/measurements`, payload),
  createFuelReceipt: (payload: { clientRef: string; supplierId: number; tankId: number; reference: string; invoicedLiters: number; verifiedLiters: number; notes?: string }) =>
    post<{ id: number; differenceLiters: number }>('api/fuel/receipts', payload),
  approveFuelReceipt: (id: number, reason?: string) => post<{ id: number; movementId: number }>(`api/fuel/receipts/${id}/approve`, { reason }),
  createFuelMovement: (tankId: number, payload: { clientRef: string; kind: 'TestDraw' | 'ReturnToTank' | 'Adjustment' | 'Reversal'; liters: number; reason: string; positionId?: number; relatedMovementId?: number }) =>
    post<{ id: number; quantityLiters: number }>(`api/fuel/tanks/${tankId}/movements`, payload),
  reportFuelException: (payload: { clientRef: string; kind: string; description: string; reason: string; stationShiftId?: number; positionId?: number; tankId?: number; fuelDeliveryId?: number }) =>
    post<{ id: number; status: number; duplicate?: boolean }>('api/fuel/exceptions', payload),
  reviewFuelException: (id: number, approve: boolean, reason: string) => post<{ id: number }>(`api/fuel/exceptions/${id}/review`, { approve, reason }),
  currentStationShift: () => get<StationShiftState | undefined>('api/till/station-shift/current'),
  recentStationShifts: () => get<StationShiftHistory[]>('api/till/station-shift/recent'),
  openStationShift: (meters: MeterInput[], meterResetReasons?: Record<number, string>) =>
    post<{ id: number }>('api/till/station-shift/open', { meters, meterResetReasons }),
  closeStationShift: (id: number, meters: MeterInput[], reason: string, transferOutstanding: boolean) =>
    post<unknown>(`api/till/station-shift/${id}/close`, { meters, reason, transferOutstanding }),
  ptsControllers: () => get<{ controllers: PtsController[]; events: PtsControllerEvent[] }>('api/fuel/controllers'),
  createPtsController: (controllerCode: string) => post<{ id: number; controllerCode: string; adapterVersion: string; secret: string }>('api/fuel/controllers', { controllerCode }),
  savePtsMapping: (controllerId: number, mapping: { id?: number; equipmentKey: string; equipmentType: string; positionId?: number; tankId?: number; active: boolean }) =>
    post<{ id: number }>(`api/fuel/controllers/${controllerId}/mappings`, mapping),
  reviewPtsEvent: (id: number, payload: { decision: string; reason: string; fuelDeliveryId?: number; receiptId?: number; stationShiftId?: number }) =>
    post<{ id: number; processingStatus: string }>(`api/fuel/controller-events/${id}/review`, payload),
  manualFallbacks: () => get<{ stationShiftId: number | null; positions: { positionId: number; label: string; gradeName: string; enabled: boolean; reason: string | null }[] }>('api/fuel/manual-fallbacks'),
  enableManualFallback: (positionId: number, reason: string) => post<{ id: number }>(`api/fuel/positions/${positionId}/manual-fallback`, { reason }),
  disableManualFallback: (positionId: number, reason: string) => post<{ id: number }>(`api/fuel/positions/${positionId}/manual-fallback/disable`, { reason }),
  stationLicensing: () => get<{ clientId: string | null; enforce: boolean; connectorConfigured: boolean }>('api/staff/licensing/settings'),
  saveStationLicensing: (clientId: string, enforce: boolean) => put<void>('api/staff/licensing/settings', { clientId, enforce }),
  branches: () => get<Branch[]>('api/branches'),
  settings: () => get<Settings>('api/settings'),
  updateSettings: (payload: Settings) => put<Settings>('api/settings', payload),
  updateTypography: (headingFont: string, interfaceFont: string) =>
    put<Settings>('api/settings/typography', { headingFont, interfaceFont }),
  roles: () => get<RolesData>('api/roles'),
  createRole: (name: string, copyFromRoleId?: number) => post<RoleInfo>('api/roles', { name, copyFromRoleId }),
  updateRole: (id: number, payload: { name?: string; permissions?: string[] }) => put<RoleInfo>(`api/roles/${id}`, payload),
  deleteRole: (id: number) => request<void>(`api/roles/${id}`, { method: 'DELETE' }),
  categories: () => get<Category[]>('api/categories'),
  createCategory: (name: string) => post<Category>('api/categories', { name }),
  renameCategory: (id: number, name: string) => put<Category>(`api/categories/${id}`, { name }),
  deleteCategory: (id: number) => request<void>(`api/categories/${id}`, { method: 'DELETE' }),
  promotions: () => get<Promotion[]>('api/promotions'),
  spendGoals: () => get<SpendGoal[]>('api/promotions/goals'),
  createPromotion: (input: PromotionInput) => post<Promotion>('api/promotions', input),
  updatePromotion: (id: number, input: PromotionInput) => put<Promotion>(`api/promotions/${id}`, input),
  deletePromotion: (id: number) => request<void>(`api/promotions/${id}`, { method: 'DELETE' }),
  manageProducts: (filter: { q: string; includeInactive: boolean; category: string; stock: StockFilter; page: number; size: number }, business?: string, branch?: number) =>
    get<ProductList>(
      `api/manage/products${query({ ...filter, business, branch, includeInactive: filter.includeInactive || undefined, stock: filter.stock === 'all' ? undefined : filter.stock })}`,
    ),
  manageProduct: (id: number) => get<ProductAdmin>(`api/manage/products/${id}`),
  createProduct: (product: ProductAdmin) => post<ProductAdmin>('api/manage/products', product),
  updateProduct: (id: number, product: ProductAdmin) => put<ProductAdmin>(`api/manage/products/${id}`, product),
  adjustStock: (id: number, variant: string, quantity: number, reason: string, business?: string, branch?: number) =>
    post<StockRow>(`api/manage/products/${id}/stock${query({ business, branch })}`, { variant, quantity, reason }),
  uploadProductImage: (id: number, photo: Blob) => {
    const form = new FormData();
    form.append('file', photo, 'photo');
    return request<ProductAdmin>(`api/manage/products/${id}/image`, { method: 'POST', body: form });
  },
  removeProductImage: (id: number) => request<ProductAdmin>(`api/manage/products/${id}/image`, { method: 'DELETE' }),
  /** The file name (SKU or barcode) picks the product. */
  matchProductImage: (photo: Blob, fileName: string) => {
    const form = new FormData();
    form.append('file', photo, fileName);
    return request<{ id: number; sku: string; name: string; imageUrl: string }>('api/manage/products/images', { method: 'POST', body: form });
  },
  uploadLogo: (file: File) => {
    const form = new FormData();
    form.append('file', file);
    return request<Settings>('api/settings/logo', { method: 'POST', body: form });
  },
  removeLogo: () => request<Settings>('api/settings/logo', { method: 'DELETE' }),
  taxClasses: () => get<TaxClass[]>('api/tax-classes'),
  updateTaxClass: (id: number, name: string, rate: number, zeroRated = false) => put<TaxClass>(`api/tax-classes/${id}`, { name, rate, zeroRated }),

  login: (username: string, password: string, where?: { latitude: number; longitude: number; accuracyM: number }) =>
    post<Associate>('api/auth/login', { username, password, ...where }),
  /** Address search for the branch map (OpenStreetMap), through our own API. */
  geocode: (q: string) => get<{ label: string; lat: number; lng: number }[]>(`api/admin/geocode${query({ q })}`),
  logout: (reason?: 'idle') => post<void>(`api/auth/logout${query({ reason })}`),
  ping: () => post<void>('api/auth/ping'),
  activeSessions: (business?: string) => get<ActiveSession[]>(`api/sessions/active${query({ business })}`),
  verifyPin: (pin: string) => post<void>('api/auth/verify-pin', { pin }),
  changePin: (currentPin: string, newPin: string) => post<void>('api/auth/change-pin', { currentPin, newPin }),
  changePassword: (currentPassword: string, newPassword: string) =>
    post<void>('api/auth/change-password', { currentPassword, newPassword }),
  me: () => get<Associate>('api/auth/me'),
  clientMode: () => post<void>('api/session/client-mode'),
  staffMode: (pin: string) => post<Associate>('api/session/staff-mode', { pin }),
  myDay: () => get<MyDay>('api/me/day'),

  products: (category?: string, q?: string, room?: string) =>
    get<ProductSummary[]>(`api/products${query({ category, q, room })}`),
  /** Exact SKU or barcode, for a scanner. */
  productByCode: (code: string) => get<ProductSummary[]>(`api/products${query({ code })}`),
  product: (sku: string) => get<ProductDetail>(`api/products/${encodeURIComponent(sku)}`),
  compare: (skus: string[]) => post<ProductDetail[]>('api/products/compare', { skus }),
  floorPlan: () => get<FloorPlan>('api/floorplan'),
  savePlan: (plan: FloorPlanWrite) => put<FloorPlan>('api/floorplan', plan),
  setLocation: (id: number, location: LocationInput) => put<StockRow>(`api/manage/products/${id}/location`, location),

  saveWishlist: (payload: SaveWishlistPayload) => post<Wishlist>('api/wishlists', payload),
  unclaimedWishlists: () => get<Wishlist[]>('api/wishlists?unclaimed=true'),
  claimWishlist: (id: number, customerId?: number | null) =>
    post<ClaimResult>(`api/wishlists/${id}/claim`, { customerId: customerId ?? null }),

  orders: (status?: OrderStatus) => get<OrderSummary[]>(`api/orders${query({ status })}`),
  order: (number: string) => get<OrderDetail>(`api/orders/${encodeURIComponent(number)}`),
  createOrder: (payload: CreateOrderPayload) => post<OrderDetail>('api/orders', payload),
  updateCart: (number: string, payload: CartPayload) =>
    put<OrderDetail>(`api/orders/${encodeURIComponent(number)}`, payload),
  sendOrder: (number: string) => post<OrderDetail>(`api/orders/${encodeURIComponent(number)}/send`),
  holdOrder: (number: string) => post<OrderDetail>(`api/orders/${encodeURIComponent(number)}/hold`),
  quoteOrder: (number: string, validDays = 14) =>
    post<OrderDetail>(`api/orders/${encodeURIComponent(number)}/quote`, { validDays }),
  cancelOrder: (number: string) => post<OrderDetail>(`api/orders/${encodeURIComponent(number)}/cancel`),
  duplicateOrder: (number: string) =>
    post<OrderDetail>(`api/orders/${encodeURIComponent(number)}/duplicate`),

  // The counter: a branch-wide queue and the tender that settles an order.
  posQueue: () => get<QueueItem[]>('api/pos/queue'),
  payOrder: (number: string, payload: PayPayload) =>
    post<PaymentResult>(`api/pos/${encodeURIComponent(number)}/payments`, payload),
  /** Voids an unpaid ticket, or an invoice paid in this till session; a supervisor's PIN and a reason are needed. */
  voidOrder: (number: string, managerPin: string, reason: string) =>
    post<OrderDetail>(`api/pos/${encodeURIComponent(number)}/void`, { managerPin, reason }),
  selectTicket: (number: string) => post<void>(`api/pos/${encodeURIComponent(number)}/select`),
  deselectTicket: () => post<void>('api/pos/deselect'),

  // The till: the shift a cashier opens with a starting cash count, and its readings.
  currentShift: () => get<Shift | undefined>('api/till/shift/current'),
  openShift: (openingCash: number, meters?: MeterInput[]) => post<Shift>('api/till/shift/open', { openingCash, meters }),
  cashMovement: (shiftId: number, type: 'CashIn' | 'CashOut', amount: number, reason: string) =>
    post<unknown>(`api/till/shift/${shiftId}/cash-movement`, { type, amount, reason }),
  xReading: (shiftId: number) => get<ShiftReading>(`api/till/shift/${shiftId}/x-reading`),
  /** Closing a till at the end of a shift is the X-reading; the day's Z-reading is endOfDay. */
  closeShift: (shiftId: number, actualCash: number, closingReason?: string, meters?: MeterInput[]) =>
    post<unknown>(`api/till/shift/${shiftId}/close`, { actualCash, closingReason, meters }),
  tillDay: () => get<TillDay>('api/till/day'),
  endOfDay: (payload: { manualInvoiceFrom?: string; manualInvoiceTo?: string; remarks?: string }) =>
    post<{ id: number }>('api/till/z-reading', payload),
  /** Opening the Z-reading slip counts as a print: the first is the original, every later one is a REPRINT. */
  printZReading: (id: number) => post<Reading>(`api/reports/zreadings/${id}/print`),

  listStaff: (params: { branchId?: number; role?: string; active?: boolean }) =>
    get<Staff[]>(`api/staff${query(params)}`),
  createStaff: (payload: { name: string; roleId: number; branchId: number; pin: string; username: string; password: string }) =>
    post<Staff>('api/staff', payload),
  updateStaff: (id: number, payload: { name: string; roleId: number; branchId: number; username: string }) =>
    put<Staff>(`api/staff/${id}`, payload),
  resetStaffPin: (id: number, pin: string) => post<void>(`api/staff/${id}/reset-pin`, { pin }),
  resetStaffPassword: (id: number, password: string) => post<void>(`api/staff/${id}/reset-password`, { password }),
  deactivateStaff: (id: number) => post<void>(`api/staff/${id}/deactivate`),
  reactivateStaff: (id: number) => post<void>(`api/staff/${id}/reactivate`),
  staffLicenseSeats: () => get<LicenseSeat[]>('api/staff/licensing/seats'),
  assignStaffLicense: (id: number, roleId: number, seatId: string) =>
    put<StaffLicense>(`api/staff/licensing/${id}`, { roleId, seatId }),

  /** Opens an invoice for printing: the first time is the original, later times come back marked reprint. */
  printInvoice: (number: string) => post<Invoice>(`api/invoices/${encodeURIComponent(number)}/print`),
  /** The stock room: orders to prepare, how many wait, and "this line is picked". */
  stockroomOrders: () => get<StockroomOrder[]>('api/stockroom/orders'),
  dashboard: () => get<DashboardData>('api/dashboard'),
  hqTenants: () => get<TenantRow[]>('api/hq/tenants'),
  hqLicensing: (code: string) => get<BusinessLicensing>(`api/hq/tenants/${code}/licensing`),
  hqSaveLicensing: (code: string, clientId: string, enforce: boolean) =>
    put<void>(`api/hq/tenants/${code}/licensing`, { clientId, enforce }),
  hqLicenseSeats: (code: string) => get<LicenseSeat[]>(`api/hq/tenants/${code}/licensing/seats`),
  hqAssignFirstAdmin: (code: string, seatId: string) =>
    put<StaffLicense>(`api/hq/tenants/${code}/licensing/first-admin`, { seatId }),
  hqCreateTenant: (input: TenantInput) => post<{ code: string; host: string; adminUsername: string; adminPin: string }>('api/hq/tenants', input),
  hqProfile: (code: string) => get<TenantProfile>(`api/hq/tenants/${code}/profile`),
  hqSaveProfile: (code: string, profile: TenantProfile) => put<void>(`api/hq/tenants/${code}/profile`, profile),
  hqProductPresence: (skus: string[]) => post<ProductPresence>('api/hq/product-presence', { skus }),
  hqPublish: (tenants?: string[], preview = false) => post<PublishResult[]>('api/hq/publish', { tenants, preview }),
  hqSetActive: (code: string, isActive: boolean) => put<void>(`api/hq/tenants/${code}/active`, { isActive }),
  // Head-office editors: the business picked in the Head office area (none = head office's own database).
  adminBranches: () => get<AdminBranch[]>(`api/admin/branches${query({ business: getBusiness() })}`),
  createBranch: (input: AdminBranchInput) => post<number>(`api/admin/branches${query({ business: getBusiness() })}`, input),
  updateBranch: (id: number, input: AdminBranchInput) => put<void>(`api/admin/branches/${id}${query({ business: getBusiness() })}`, input),
  saveBranchPrices: (branchId: number, items: { productId: number; price: number | null }[]) => put<void>(`api/admin/prices${query({ business: getBusiness() })}`, { branchId, items }),
  setBasePrice: (productId: number, price: number) => put<void>(`api/admin/products/${productId}/base-price${query({ business: getBusiness() })}`, { price }),
  copyBranchPrices: (fromBranchId: number, toBranchId: number) => post<{ copied: number }>(`api/admin/prices/copy${query({ business: getBusiness() })}`, { fromBranchId, toBranchId }),
  saveStockLevels: (branchId: number, items: { productId: number; min: number | null; max: number | null }[]) => put<void>(`api/admin/stock-levels${query({ business: getBusiness() })}`, { branchId, items }),
  adminCatalog: (params: { branchId?: number; q?: string; category?: string; stockedOnly?: boolean; page?: number; pageSize?: number }) =>
    get<CatalogPage>(`api/admin/catalog${query({ ...params, business: getBusiness() })}`),
  productBranches: (productId: number) => get<ProductBranches>(`api/admin/product-branches/${productId}${query({ business: getBusiness() })}`),
  adminOverview: (from: string, to: string, branchId?: number, business?: string) => get<Overview>(`api/admin/reports/overview${query({ from, to, branchId, business })}`),
  adminStock: () => get<BranchStockRow[]>('api/admin/reports/stock'),
  adminTopProducts: (from: string, to: string, branchId?: number, business?: string) => get<TopProductRow[]>(`api/admin/reports/top-products${query({ from, to, branchId, business })}`),
  transfers: (box: string) => get<TransferRow[]>(`api/transfers${query({ box: box === 'all' ? undefined : box })}`),
  transfer: (id: number) => get<TransferDetail>(`api/transfers/${id}`),
  transferCount: () => get<{ incoming: number; outgoing: number }>('api/transfers/count'),
  transferBranches: () => get<{ id: number; name: string }[]>('api/transfers/branches'),
  transferBusinesses: () => get<TransferBusiness[]>('api/transfers/businesses'),
  transferStock: (q: string) => get<TransferProduct[]>(`api/transfers/stock${query({ q })}`),
  findTransfer: (number: string) => get<{ id: number; number: string }>(`api/transfers/find${query({ number })}`),
  createTransfer: (input: TransferInput) => post<{ id: number; number: string }>('api/transfers', input),
  saveTransfer: (id: number, input: TransferInput) => put<void>(`api/transfers/${id}`, input),
  sendTransfer: (id: number) => post<void>(`api/transfers/${id}/send`, {}),
  dispatchTransfer: (id: number) => post<void>(`api/transfers/${id}/dispatch`, {}),
  receiveTransfer: (id: number, lines: { lineId: number; received: number; reason: string }[]) => post<void>(`api/transfers/${id}/receive`, { lines }),
  cancelTransfer: (id: number, reason: string) => post<void>(`api/transfers/${id}/cancel`, { reason }),
  todayOrders: () => get<TodayOrder[]>('api/orders/today'),
  issueDr: (orderNumber: string, input: { reference?: string; notes?: string } = {}) =>
    post<DrReceipt>(`api/dr/${encodeURIComponent(orderNumber)}/issue`, input),
  dr: (number: string) => get<DrReceipt>(`api/dr/${encodeURIComponent(number)}`),
  drList: (status: string) => get<DrRow[]>(`api/dr${query({ status: status === 'all' ? undefined : status })}`),
  documents: (filter: { from: string; to: string; type: string }) => get<DocumentRow[]>(`api/reports/documents${query(filter)}`),
  internalShifts: (range: { from: string; to: string }) => get<ShiftRow[]>(`api/reports/internal-readings${query(range)}`),
  internalShiftReading: (id: number, docs: string) => get<InternalShiftReading>(`api/reports/internal-readings/${id}${query({ docs })}`),
  cancelDr: (number: string, reason: string) => post<void>(`api/dr/${encodeURIComponent(number)}/cancel`, { reason }),
  stockroomCount: () => get<{ orders: number }>('api/stockroom/count'),
  pickLine: (number: string, lineId: number) =>
    post<void>(`api/stockroom/orders/${encodeURIComponent(number)}/lines/${lineId}/picked`),

  /** Advance orders: the back-office list, "check stock", and a deposit slip's data. */
  advanceOrders: () => get<AdvanceOrder[]>('api/advance-orders'),
  checkStock: () => post<{ filled: number }>('api/advance-orders/check-stock'),
  depositSlip: (number: string) => get<DepositSlip>(`api/advance-orders/${encodeURIComponent(number)}/slip`),

  invoiceSetup: () => get<InvoiceSetup>('api/invoice-setup'),
  saveInvoiceTemplate: (template: InvoiceTemplate) => put<InvoiceTemplate>('api/invoice-setup/template', template),
  saveInvoiceTerminal: (
    branchId: number,
    t: Pick<InvoiceTerminal, 'address' | 'ptuNumber' | 'ptuDateIssued' | 'machineId' | 'serialNumber'> & { nextInvoiceNo: number },
  ) => put<void>(`api/invoice-setup/terminals/${branchId}`, t),

  specialDiscounts: () => get<SpecialDiscount[]>('api/special-discounts'),
  saveSpecialDiscount: (row: Omit<SpecialDiscount, 'id'> & { id?: number }) =>
    row.id ? put<SpecialDiscount>(`api/special-discounts/${row.id}`, row) : post<SpecialDiscount>('api/special-discounts', row),
  /** Claims a statutory discount on an order, or removes it with a null code. */
  setSpecial: (number: string, claim: { code: string | null; holderName?: string; holderIdNumber?: string; holderTin?: string }) =>
    put<OrderDetail>(`api/orders/${encodeURIComponent(number)}/special`, claim),

  /** The Excel workbook (.xlsx) of the rows a report shows, made by the server. */
  reportXlsx: async (payload: { title: string; headers: string[]; rows: (string | number | null)[][] }): Promise<Blob> => {
    const response = await fetch(apiUrl('api/reports/xlsx'), {
      method: 'POST',
      credentials: 'include',
      headers: { 'Content-Type': 'application/json', 'X-Device-Id': deviceId() },
      body: JSON.stringify(payload),
    });
    if (!response.ok) throw new ApiError(response.status, `The Excel file could not be made (${response.status}).`);
    return response.blob();
  },

  /** A read-only report under api/reports (sales, bir, journal, stock/low ...), for the session's branch. */
  report: <T>(path: string, params: Record<string, string | number | undefined> = {}) =>
    get<T>(`api/reports/${path}${query(params)}`),

  audit: (params: { entityType?: string; action?: string; page?: number; pageSize?: number }) =>
    get<{ items: AuditEvent[]; page: number; pageSize: number; total: number }>(`api/audit${query(params)}`),

  customerGroups: () => get<CustomerGroup[]>('api/customer-groups'),
  createCustomerGroup: (name: string, defaultDiscountPercent: number, sort: number) =>
    post<CustomerGroup>('api/customer-groups', { name, defaultDiscountPercent, sort }),
  updateCustomerGroup: (id: number, name: string, defaultDiscountPercent: number, sort: number) =>
    put<CustomerGroup>(`api/customer-groups/${id}`, { name, defaultDiscountPercent, sort }),
  priceRules: (who: { groupId: number } | { customerId: number }) => get<PriceRule[]>(`api/price-rules${query(who)}`),
  createPriceRule: (input: PriceRuleInput) => post<PriceRule>('api/price-rules', input),
  updatePriceRule: (id: number, kind: PriceRuleKind, value: number) => put<PriceRule>(`api/price-rules/${id}`, { kind, value }),
  deletePriceRule: (id: number) => request<void>(`api/price-rules/${id}`, { method: 'DELETE' }),
  customers: (groupId?: number, q?: string) =>
    get<CustomerSummary[]>(`api/customers${query({ groupId, q })}`),
  customer: (id: number) => get<CustomerDetail>(`api/customers/${id}`),
  loyalty: () => get<Loyalty>('api/loyalty'),
  saveLoyalty: (loyalty: Loyalty) => put<Loyalty>('api/loyalty', loyalty),
  tenders: () => get<TenderSetup[]>('api/tenders'),
  saveTenders: (tenders: TenderSetup[]) => put<TenderSetup[]>('api/tenders', tenders),
  customerPoints: (id: number) => get<CustomerPoints>(`api/customers/${id}/points`),
  adjustPoints: (id: number, points: number, note: string, clientRef: string) =>
    post<{ balance: number }>(`api/customers/${id}/points`, { points, note, clientRef }),
  customerByCard: (uid: string) => get<{ id: number; name: string }>(`api/customers/by-card/${encodeURIComponent(uid)}`),
  /** Null removes the card. */
  setCustomerCard: (id: number, cardUid: string | null) => put<{ id: number; cardUid: string | null }>(`api/customers/${id}/card`, { cardUid }),
  createCustomer: (payload: CreateCustomerPayload) => post<CustomerSummary>('api/customers', payload),
  updateCustomer: (id: number, payload: CreateCustomerPayload) =>
    put<CustomerSummary>(`api/customers/${id}`, payload),

  receipt: (receipt: string) => get<ReturnSource>(`api/returns/${encodeURIComponent(receipt)}`),
  createReturn: (payload: CreateReturnPayload) => post<ReturnClaim>('api/returns', payload),
  approveReturn: (number: string, managerPin: string) =>
    post<ReturnClaim>(`api/returns/${encodeURIComponent(number)}/approve`, { managerPin }),

  importCsv: (file: File, preview = false) => {
    const form = new FormData();
    form.append('file', file);
    return request<ImportResult>(`api/import/products${preview ? '?preview=true' : ''}`, { method: 'POST', body: form });
  },
};

/** Best-effort message for a thrown value shown in a banner. */
export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof Error) return error.message;
  return 'Something went wrong.';
}

/** Saves a CSV the API builds (the browser cannot send the session cookie to a plain link on a separate API site). */
export async function downloadCsv(path: string, fileName: string): Promise<void> {
  const response = await fetch(apiUrl(path), { credentials: 'include', headers: { 'X-Device-Id': deviceId() } });
  if (!response.ok) throw new ApiError(response.status, `The export failed (${response.status}).`, null);
  const link = document.createElement('a');
  link.href = URL.createObjectURL(await response.blob());
  link.download = fileName;
  link.click();
  URL.revokeObjectURL(link.href);
}
import type {
  FuelGrade, FuelOperationsData, FuelPosition, FuelReconciliation, FuelStation, FuelSupplier,
  FuelUnit, MeterInput, PtsController, PtsControllerEvent, StationShiftHistory, StationShiftState,
} from './fuelTypes';

export type FuelUnit = { code: string; name: string };
export type FuelGrade = {
  id: number;
  code: string;
  name: string;
  pricePerLiter: number;
  taxClassId: number | null;
  active: boolean;
};
export type FuelPosition = {
  id: number;
  label: string;
  gradeId: number;
  gradeName: string;
  pricePerLiter: number;
  active: boolean;
  tankId: number | null;
};
export type FuelDelivery = {
  id: number;
  productId: number;
  gradeName: string;
  positionLabel: string;
  liters: number;
  total: number;
};
export type FuelOutstanding = {
  type: 'Unclaimed' | 'AssignedSale' | string;
  deliveryId: number | null;
  deliveryIds: number[];
  orderId: number | null;
  stationShiftId: number | null;
  orderNumber: string | null;
  positionLabel: string | null;
  gradeName: string | null;
  liters: number | null;
  total: number | null;
  balance: number;
  dispensedAt: string | null;
  requiresReview: boolean;
};
export type FuelStation = {
  stationShiftId: number | null;
  shiftId: number | null;
  tillOpen: boolean;
  positions: FuelPosition[];
  tanks?: { id: number; code: string; name: string; grade: string; capacityLiters: number; bookLiters: number }[];
  pending: FuelDelivery[];
  assigned: (FuelDelivery & { orderId: number; orderNumber: string; orderStatus: number; balance: number; requiresReview: boolean })[];
};
export type MeterInput = { positionId: number; reading: number };
export type StationShiftMeter = {
  stationShiftId: number;
  positionId: number;
  positionLabel: string;
  opening: number;
  closing: number | null;
  recordedLiters: number;
  varianceLiters: number;
  controllerOpening: number | null;
  controllerClosing: number | null;
};
export type StationShiftState = {
  shift: { id: number; openedAt: string; closedAt: string | null; status: number; closingReason: string | null };
  meters: StationShiftMeter[];
  activeTills: { id: number; tillNumber: number; tillLabel: string; associateId: number; cashier: string; openedAt: string }[];
  outstandingFuel: FuelOutstanding[];
  previousStationShiftId: number | null;
};
export type StationShiftHistory = {
  id: number; openedAt: string; closedAt: string | null; status: number; closingReason: string | null;
  previousStationShiftId: number | null; meters: StationShiftMeter[];
};
type FuelShift = { id: number; openedAt: string; closedAt: string | null; status: number; closingReason: string | null; closingSnapshotJson: string | null };
export type FuelTank = {
  id: number; code: string; name: string; gradeId: number; grade: string; capacityLiters: number;
  varianceToleranceLiters: number; active: boolean; bookLiters: number; lastMeasurement: number | null;
  hasOpeningBalance: boolean;
};
export type FuelSupplier = { id: number; name: string; tin: string | null; active: boolean };
export type FuelReceipt = {
  id: number; reference: string; supplierId: number; supplier: string; tankId: number; tank: string;
  invoicedLiters: number; verifiedLiters: number; differenceLiters: number; status: number | string; receivedAt: string;
  approvedAt: string | null; notes: string | null;
};
export type FuelMeasurement = {
  id: number; tankId: number; stationShiftId: number | null; source: number; observedLiters: number;
  rawLevel: number | null; rawUnit: string | null; resolutionLiters: number; measuredAt: string; notes: string | null;
};
export type FuelException = {
  id: number; stationShiftId: number | null; positionId: number | null; tankId: number | null;
  fuelDeliveryId: number | null; controllerEventId: number | null; kind: string; description: string; reason: string;
  status: number | string; createdAt: string; reviewedAt: string | null;
};
export type FuelPrice = { id: number; gradeId: number; pricePerLiter: number; effectiveAt: string; reason: string | null };
export type FuelOperationsData = {
  tanks: FuelTank[]; suppliers: FuelSupplier[]; receipts: FuelReceipt[]; measurements: FuelMeasurement[];
  exceptions: FuelException[]; prices: FuelPrice[];
  movements: { id: number; tankId: number; tank: string; stationShiftId: number | null; positionId: number | null;
    fuelDeliveryId: number | null; relatedMovementId: number | null; kind: number; quantityLiters: number; reason: string;
    sourceRef: string; occurredAt: string; approvedById: number | null }[];
};
export type PtsController = {
  id: number; controllerCode: string; adapterVersion: string; active: boolean; lastSeenAt: string | null;
  mappings: { id: number; equipmentKey: string; equipmentType: string; positionId: number | null; tankId: number | null; active: boolean }[];
};
export type PtsControllerEvent = {
  id: number; controllerId: number; eventKey: string; eventType: string; equipmentKey: string; deviceAt: string;
  receivedAt: string; liters: number | null; pricePerLiter: number | null; amount: number | null; cumulativeLiters: number | null;
  equipmentStatus: string | null; positionId: number | null; tankId: number | null; processingStatus: string;
  fuelDeliveryId: number | null; matchedReceiptId: number | null;
};
export type FuelReconciliation = {
  recent: FuelShift[];
  shift: FuelShift | null;
  rows: { positionId: number; positionLabel: string; opening: number; closing: number | null; recorded: number;
    unpaid: number; variance: number | null; controllerOpening: number | null; controllerClosing: number | null;
    controllerVariance: number | null }[];
  tanks: { id: number; code: string; name: string; capacityLiters: number; bookLiters: number; observedLiters: number | null;
    varianceLiters: number | null; toleranceLiters: number; hasVariance: boolean; requiresReview: boolean }[];
  tillSessions: { id: number; tillNumber: number; tillLabel: string; associateId: number; cashier: string; status: number | string;
    openedAt: string; closedAt: string | null; expectedCash: number; actualCash: number | null; variance: number | null;
    closingReason: string | null; cashPayments: number; nonCashPayments: number }[];
  outstandingFuel: FuelOutstanding[];
  exceptions: FuelException[];
  controllerEvents: PtsControllerEvent[];
};

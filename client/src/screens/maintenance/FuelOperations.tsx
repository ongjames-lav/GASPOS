import { useState } from 'react';
import { TankGauge } from '../../components/FuelVisuals';
import { api, errorMessage } from '../../api';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, Spinner } from '../../components/ui';
import { formatMoney } from '../../format';
import { useAsync } from '../../hooks';
import { randomId } from '../../paths';
import { useAuth } from '../../state/auth';

const input = 'w-full rounded-xl border border-outline-variant bg-white px-3 py-2 text-sm';
const panel = 'flex flex-col gap-5 rounded-[20px] bg-white p-5 shadow-tile sm:p-8';
const primary = 'rounded-xl bg-brand px-4 py-2.5 text-sm font-semibold text-white disabled:opacity-50';
const secondary = 'rounded-xl bg-brand-tint px-3 py-2 text-sm font-medium text-brand disabled:opacity-50';
const blankTank = (): { id?: number; code: string; name: string; gradeId: number; capacityLiters: number; varianceToleranceLiters: number; active: boolean } =>
  ({ code: '', name: '', gradeId: 0, capacityLiters: 0, varianceToleranceLiters: 0, active: true });

function useSave(reload: () => void) {
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const save = async (work: () => Promise<unknown>) => {
    setBusy(true); setError('');
    try { await work(); reload(); return true; }
    catch (caught) { setError(errorMessage(caught)); return false; }
    finally { setBusy(false); }
  };
  return { error, busy, save };
}

const movementLabel = (kind: number) => ['Opening balance', 'Supplier receipt', 'Fuel dispensed', 'Test draw', 'Return to tank', 'Adjustment', 'Reversal'][kind] ?? `Movement ${kind}`;
// The API sends enum names ("Draft"); the number form is kept for older payloads.
const receiptStatus = (status: number | string) => typeof status === 'string' ? status : ['Draft', 'Approved', 'Cancelled'][status] ?? 'Unknown';
const isDraftReceipt = (status: number | string) => status === 0 || status === 'Draft';

export function FuelOperations() {
  const { can } = useAuth();
  const data = useAsync(() => api.fuelOperations(), 'fuel-operations-maintenance');
  const setup = useAsync(() => api.fuelSetup(), 'fuel-operations-setup');
  const mutation = useSave(data.reload);
  const writable = can('fuel.inventory.manage');
  const reviewer = can('fuel.reconciliation.approve');
  const grades = setup.data?.grades ?? [];
  const positions = setup.data?.positions.filter((row) => row.active) ?? [];
  const tanks = data.data?.tanks ?? [];
  const activeTanks = tanks.filter((row) => row.active);
  const suppliers = data.data?.suppliers.filter((row) => row.active) ?? [];

  const [tank, setTank] = useState(blankTank);
  const [supplier, setSupplier] = useState({ name: '', tin: '', active: true });
  const [opening, setOpening] = useState({ tankId: 0, liters: '', reason: '' });
  const [dip, setDip] = useState({ tankId: 0, liters: '', rawLevel: '', rawUnit: 'cm', resolution: '0.001', notes: '' });
  const [receipt, setReceipt] = useState({ supplierId: 0, tankId: 0, reference: '', invoiced: '', received: '', notes: '' });
  const [movement, setMovement] = useState({ tankId: 0, kind: 'TestDraw' as 'TestDraw' | 'ReturnToTank' | 'Adjustment' | 'Reversal', liters: '', positionId: 0, relatedMovementId: '', reason: '' });
  const [reviewReasons, setReviewReasons] = useState<Record<number, string>>({});
  const [incident, setIncident] = useState({ kind: 'Other', description: '', reason: '', positionId: 0, tankId: 0, fuelDeliveryId: '' });

  const saveTank = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void mutation.save(async () => {
      await api.saveFuelTank(tank);
      setTank(blankTank());
    });
  };
  const addSupplier = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void mutation.save(async () => {
      await api.saveFuelSupplier({ ...supplier, tin: supplier.tin || null });
      setSupplier({ name: '', tin: '', active: true });
    });
  };
  const postOpening = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void mutation.save(async () => {
      await api.openingFuelBalance(opening.tankId, { clientRef: randomId(), measuredLiters: Number(opening.liters), resolutionLiters: 0.001, reason: opening.reason });
      setOpening({ tankId: 0, liters: '', reason: '' });
    });
  };
  const postDip = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void mutation.save(async () => {
      await api.measureFuelTank(dip.tankId, { clientRef: randomId(), observedLiters: Number(dip.liters), rawLevel: dip.rawLevel ? Number(dip.rawLevel) : undefined,
        rawUnit: dip.rawUnit || undefined, resolutionLiters: Number(dip.resolution), notes: dip.notes || undefined });
      setDip({ ...dip, liters: '', rawLevel: '', notes: '' });
    });
  };
  const draftReceipt = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void mutation.save(async () => {
      await api.createFuelReceipt({ clientRef: randomId(), supplierId: receipt.supplierId, tankId: receipt.tankId,
        reference: receipt.reference, invoicedLiters: Number(receipt.invoiced), verifiedLiters: Number(receipt.received), notes: receipt.notes || undefined });
      setReceipt({ ...receipt, reference: '', invoiced: '', received: '', notes: '' });
    });
  };
  const postMovement = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void mutation.save(async () => {
      await api.createFuelMovement(movement.tankId, { clientRef: randomId(), kind: movement.kind, liters: Number(movement.liters),
        positionId: movement.positionId || undefined, relatedMovementId: movement.relatedMovementId ? Number(movement.relatedMovementId) : undefined,
        reason: movement.reason });
      setMovement({ ...movement, liters: '', relatedMovementId: '', reason: '' });
    });
  };
  const reportIncident = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void mutation.save(async () => {
      await api.reportFuelException({ clientRef: randomId(), kind: incident.kind, description: incident.description, reason: incident.reason,
        positionId: incident.positionId || undefined, tankId: incident.tankId || undefined,
        fuelDeliveryId: incident.fuelDeliveryId ? Number(incident.fuelDeliveryId) : undefined });
      setIncident({ kind: 'Other', description: '', reason: '', positionId: 0, tankId: 0, fuelDeliveryId: '' });
    });
  };

  return <MaintenancePage title="Fuel inventory">
    {(mutation.error || data.error || (writable && setup.error)) && <Banner icon="error">{mutation.error || data.error || setup.error}</Banner>}
    {!writable && <Banner icon="info">Read-only fuel inventory view. A fuel inventory manager can receive fuel, measure tanks, and review stock movements.</Banner>}
    {(data.loading || (writable && setup.loading)) && <Spinner label="Loading fuel inventory" />}
    {writable && <>
      <section className={panel}>
        <div><h2 className="font-semibold">Fuel tanks</h2><p className="mt-1 text-sm text-outline">Set tank capacity, linked fuel grade and variance tolerance. A measured, approved opening balance starts each tank ledger.</p></div>
        {tanks.length > 0 && <div className="grid gap-3 md:grid-cols-2">
          {tanks.map((row) => <div key={row.id} className="rounded-2xl border border-outline-variant/60 p-4">
            <div className="flex items-start justify-between gap-3">
              <TankGauge code={row.code} name={row.name} grade={row.grade} capacity={row.capacityLiters} book={row.bookLiters} measured={row.lastMeasurement} />
              <button type="button" className={secondary} onClick={() => setTank({ id: row.id, code: row.code, name: row.name, gradeId: row.gradeId, capacityLiters: row.capacityLiters, varianceToleranceLiters: row.varianceToleranceLiters, active: row.active })}>Edit</button>
            </div>
            <p className="mt-3 text-sm text-outline">{row.name}{row.active ? '' : ' · Inactive'} · {row.hasOpeningBalance ? 'Opening balance recorded' : 'Opening balance required'}</p>
          </div>)}
        </div>}
        <h3 className="border-t border-surface-container pt-4 text-sm font-semibold text-on-surface-variant">{tank.id ? `Edit ${tank.code}` : 'Add a tank'}</h3>
        <form className="grid gap-3 md:grid-cols-2" onSubmit={saveTank}>
          <label>Tank code<input className={input} required maxLength={24} value={tank.code} onChange={(event) => setTank({ ...tank, code: event.target.value.toUpperCase() })} placeholder="TANK-01" /></label>
          <label>Tank name<input className={input} required maxLength={80} value={tank.name} onChange={(event) => setTank({ ...tank, name: event.target.value })} placeholder="Main unleaded tank" /></label>
          <label>Fuel grade<select className={input} required value={tank.gradeId || ''} onChange={(event) => setTank({ ...tank, gradeId: Number(event.target.value) })}>
            <option value="">Choose a grade</option>{grades.map((row) => <option key={row.id} value={row.id}>{row.name}</option>)}
          </select></label>
          <label>Capacity (L)<input className={input} type="number" required min="0.001" step="0.001" value={tank.capacityLiters || ''} onChange={(event) => setTank({ ...tank, capacityLiters: Number(event.target.value) })} /></label>
          <label>Variance tolerance (L)<input className={input} type="number" min="0" step="0.001" value={tank.varianceToleranceLiters} onChange={(event) => setTank({ ...tank, varianceToleranceLiters: Number(event.target.value) })} /></label>
          <label className="flex items-center gap-2"><input type="checkbox" checked={tank.active} onChange={(event) => setTank({ ...tank, active: event.target.checked })} />Active tank</label>
          <button className={`${primary} justify-self-end md:col-span-2`} disabled={mutation.busy}>Save tank</button>
        </form>
      </section>

      <div className="grid gap-4 xl:grid-cols-2">
        <section className={panel}>
          <div><h2 className="font-semibold">Measured opening balance</h2><p className="mt-1 text-sm text-outline">The approved dip is posted once as the tank's opening inventory.</p></div>
          <form className="grid gap-3 sm:grid-cols-2" onSubmit={postOpening}>
            <label className="sm:col-span-2">Tank<select className={input} required value={opening.tankId || ''} onChange={(event) => setOpening({ ...opening, tankId: Number(event.target.value) })}>
              <option value="">Choose tank</option>{activeTanks.filter((row) => !row.hasOpeningBalance).map((row) => <option key={row.id} value={row.id}>{row.code} · {row.name}</option>)}
            </select></label>
            <label>Measured liters<input className={input} required type="number" min="0" step="0.001" value={opening.liters} onChange={(event) => setOpening({ ...opening, liters: event.target.value })} /></label>
            <label>Measurement resolution<input className={input} type="number" disabled value="0.001" /></label>
            <label className="sm:col-span-2">Supervisor approval reason<input className={input} required maxLength={500} value={opening.reason} onChange={(event) => setOpening({ ...opening, reason: event.target.value })} /></label>
            <button className={`${primary} justify-self-end sm:col-span-2`} disabled={mutation.busy || !opening.tankId}>Post measured opening balance</button>
          </form>
        </section>
        <section className={panel}>
          <div><h2 className="font-semibold">Supplier receiving</h2><p className="mt-1 text-sm text-outline">Draft first; supervisor approval posts verified liters into the tank ledger.</p></div>
          <form className="grid gap-3 sm:grid-cols-[1fr_1fr_auto]" onSubmit={addSupplier}>
            <label>Fuel supplier name<input className={input} required maxLength={160} value={supplier.name} onChange={(event) => setSupplier({ ...supplier, name: event.target.value })} /></label>
            <label>Supplier TIN<input className={input} maxLength={32} value={supplier.tin} onChange={(event) => setSupplier({ ...supplier, tin: event.target.value })} /></label>
            <button className={`${secondary} self-end`} disabled={mutation.busy}>Save supplier</button>
          </form>
          <div className="flex flex-wrap gap-2">{data.data?.suppliers.map((row) => <span key={row.id} className="rounded-full bg-surface-container-low px-3 py-1.5 text-sm">{row.name}{row.tin ? ` · TIN ${row.tin}` : ''}{row.active ? '' : ' · Inactive'}</span>)}</div>
          <form className="grid gap-3 sm:grid-cols-2" onSubmit={draftReceipt}>
            <label>Supplier<select className={input} required value={receipt.supplierId || ''} onChange={(event) => setReceipt({ ...receipt, supplierId: Number(event.target.value) })}>
              <option value="">Choose supplier</option>{suppliers.map((row) => <option key={row.id} value={row.id}>{row.name}</option>)}
            </select></label>
            <label>Destination tank<select className={input} required value={receipt.tankId || ''} onChange={(event) => setReceipt({ ...receipt, tankId: Number(event.target.value) })}>
              <option value="">Choose tank</option>{activeTanks.map((row) => <option key={row.id} value={row.id}>{row.code} · {row.name}</option>)}
            </select></label>
            <label>Delivery reference<input className={input} required maxLength={80} value={receipt.reference} onChange={(event) => setReceipt({ ...receipt, reference: event.target.value })} /></label>
            <label>Supplier invoice liters<input className={input} type="number" required min="0.001" step="0.001" value={receipt.invoiced} onChange={(event) => setReceipt({ ...receipt, invoiced: event.target.value })} /></label>
            <label>Verified received liters<input className={input} type="number" required min="0.001" step="0.001" value={receipt.received} onChange={(event) => setReceipt({ ...receipt, received: event.target.value })} /></label>
            <label>Notes<input className={input} maxLength={500} value={receipt.notes} onChange={(event) => setReceipt({ ...receipt, notes: event.target.value })} /></label>
            <button className={`${primary} justify-self-end sm:col-span-2`} disabled={mutation.busy}>Save receipt draft</button>
          </form>
          <div className="divide-y divide-surface-container">
            {data.data?.receipts.map((row) => <div key={row.id} className="flex flex-wrap items-center justify-between gap-3 py-3 text-sm">
              <span><strong>{row.reference}</strong> · {row.supplier} → {row.tank} · invoice {row.invoicedLiters.toFixed(3)} L / received {row.verifiedLiters.toFixed(3)} L · diff {row.differenceLiters.toFixed(3)} L</span>
              <span className="flex items-center gap-2">{receiptStatus(row.status)}{isDraftReceipt(row.status) && can('fuel.reconciliation.approve') && <button type="button" className={secondary} disabled={mutation.busy}
                onClick={() => { const reason = window.prompt('Supervisor approval reason (required for a receiving difference):', row.differenceLiters === 0 ? 'Verified supplier delivery' : ''); if (reason == null) return; void mutation.save(() => api.approveFuelReceipt(row.id, reason)); }}>Approve receipt</button>}</span>
            </div>)}
          </div>
        </section>
      </div>

      <div className="grid gap-4 xl:grid-cols-2">
        <section className={panel}>
          <div><h2 className="font-semibold">Tank measurements</h2><p className="mt-1 text-sm text-outline">A dip or future gauge reading is evidence only; it never silently changes book inventory.</p></div>
          <form className="grid gap-3 sm:grid-cols-2" onSubmit={postDip}>
            <label>Tank<select className={input} required value={dip.tankId || ''} onChange={(event) => setDip({ ...dip, tankId: Number(event.target.value) })}>
              <option value="">Choose tank</option>{activeTanks.map((row) => <option key={row.id} value={row.id}>{row.code} · {row.name}</option>)}
            </select></label>
            <label>Observed liters<input className={input} type="number" required min="0" step="0.001" value={dip.liters} onChange={(event) => setDip({ ...dip, liters: event.target.value })} /></label>
            <label>Raw level<input className={input} type="number" min="0" step="0.001" value={dip.rawLevel} onChange={(event) => setDip({ ...dip, rawLevel: event.target.value })} /></label>
            <label>Raw unit<input className={input} maxLength={24} value={dip.rawUnit} onChange={(event) => setDip({ ...dip, rawUnit: event.target.value })} /></label>
            <label>Resolution (L)<input className={input} type="number" required min="0.001" step="0.001" value={dip.resolution} onChange={(event) => setDip({ ...dip, resolution: event.target.value })} /></label>
            <label>Notes<input className={input} maxLength={500} value={dip.notes} onChange={(event) => setDip({ ...dip, notes: event.target.value })} /></label>
            <button className={`${primary} justify-self-end sm:col-span-2`} disabled={mutation.busy || !dip.tankId}>Record measurement</button>
          </form>
          <div className="divide-y divide-surface-container">
            {data.data?.measurements.slice(0, 12).map((row) => <div key={row.id} className="flex justify-between gap-3 py-2 text-sm"><span>Tank {row.tankId} · {row.source === 0 ? 'Manual dip' : 'PTS-2 gauge'} · {new Date(row.measuredAt).toLocaleString()}</span><strong>{row.observedLiters.toFixed(3)} L</strong></div>)}
          </div>
        </section>
        <section className={panel}>
          <div><h2 className="font-semibold">Stock movements</h2><p className="mt-1 text-sm text-outline">Dispensing, receiving, test draws, returns, reversals and approved adjustments are immutable ledger entries.</p></div>
          {can('fuel.reconciliation.approve') && <form className="grid gap-3 sm:grid-cols-2" onSubmit={postMovement}>
            <label>Tank<select className={input} required value={movement.tankId || ''} onChange={(event) => setMovement({ ...movement, tankId: Number(event.target.value) })}>
              <option value="">Choose tank</option>{activeTanks.map((row) => <option key={row.id} value={row.id}>{row.code} · {row.name}</option>)}
            </select></label>
            <label>Movement<select className={input} value={movement.kind} onChange={(event) => setMovement({ ...movement, kind: event.target.value as typeof movement.kind })}>
              <option value="TestDraw">Calibration / test draw</option><option value="ReturnToTank">Documented return to tank</option>
              <option value="Adjustment">Approved stock adjustment</option><option value="Reversal">Reverse a prior movement</option>
            </select></label>
            {movement.kind === 'TestDraw' && <label>Nozzle used<select className={input} required value={movement.positionId || ''} onChange={(event) => setMovement({ ...movement, positionId: Number(event.target.value) })}>
              <option value="">Choose nozzle</option>{positions.filter((row) => row.tankId === movement.tankId).map((row) => <option key={row.id} value={row.id}>{row.label}</option>)}
            </select></label>}
            {movement.kind === 'Reversal' ? <label>Original movement ID<input className={input} type="number" required min="1" value={movement.relatedMovementId} onChange={(event) => setMovement({ ...movement, relatedMovementId: event.target.value })} /></label>
              : <label>Liters<input className={input} type="number" required min="0.001" step="0.001" value={movement.liters} onChange={(event) => setMovement({ ...movement, liters: event.target.value })} /></label>}
            <label className="sm:col-span-2">Reason<input className={input} required maxLength={500} value={movement.reason} onChange={(event) => setMovement({ ...movement, reason: event.target.value })} /></label>
            <button className={`${primary} justify-self-end sm:col-span-2`} disabled={mutation.busy || !movement.tankId}>Post stock movement</button>
          </form>}
          <div className="divide-y divide-surface-container">
            {data.data?.movements.slice(0, 30).map((row) => <div key={row.id} className="flex flex-wrap justify-between gap-2 py-2 text-sm">
              <span>{row.tank} · {movementLabel(row.kind)} · {row.reason}</span><strong className={row.quantityLiters < 0 ? 'text-error' : 'text-brand'}>{row.quantityLiters > 0 ? '+' : ''}{row.quantityLiters.toFixed(3)} L</strong>
            </div>)}
          </div>
        </section>
      </div>

      </>
    }

    {(writable || reviewer) && <section className={panel}>
        <div><h2 className="font-semibold">Fuel exceptions and price history</h2><p className="mt-1 text-sm text-outline">Supervisors record a reason on each review. Original fueling rows and stock movements remain intact.</p></div>
        {reviewer && <form className="grid gap-3 rounded-2xl border border-outline-variant/60 p-4 sm:grid-cols-2" onSubmit={reportIncident}>
          <label>Incident type<select className={input} value={incident.kind} onChange={(event) => setIncident({ ...incident, kind: event.target.value })}>
            <option value="MistakenEntry">Mistaken fuel entry</option><option value="DriveOff">Drive-off</option><option value="Spill">Spill</option>
            <option value="NozzleDiscrepancy">Nozzle or meter discrepancy</option><option value="FinancialReversal">Fuel-related financial reversal</option><option value="Other">Other</option>
          </select></label>
          <label>Related nozzle (optional)<select className={input} value={incident.positionId || ''} onChange={(event) => setIncident({ ...incident, positionId: Number(event.target.value) })}>
            <option value="">No nozzle selected</option>{setup.data?.positions.map((row) => <option key={row.id} value={row.id}>{row.label} · {row.gradeName}</option>)}
          </select></label>
          <label>Related tank (optional)<select className={input} value={incident.tankId || ''} onChange={(event) => setIncident({ ...incident, tankId: Number(event.target.value) })}>
            <option value="">No tank selected</option>{tanks.map((row) => <option key={row.id} value={row.id}>{row.code} · {row.name}</option>)}
          </select></label>
          <label>Fueling record ID (optional)<input className={input} type="number" min="1" step="1" value={incident.fuelDeliveryId} onChange={(event) => setIncident({ ...incident, fuelDeliveryId: event.target.value })} placeholder="For a specific drive-off or entry" /></label>
          <label className="sm:col-span-2">What happened?<textarea className={input} required maxLength={500} rows={2} value={incident.description} onChange={(event) => setIncident({ ...incident, description: event.target.value })} /></label>
          <label className="sm:col-span-2">Reason / immediate action<textarea className={input} required maxLength={500} rows={2} value={incident.reason} onChange={(event) => setIncident({ ...incident, reason: event.target.value })} /></label>
          <p className="text-xs text-outline sm:col-span-2">The report links to the open station shift, or to the fueling record’s original shift. A financial reversal report does not issue a refund; process an actual refund through Returns &amp; refunds.</p>
          <button className={`${primary} justify-self-end sm:col-span-2`} disabled={mutation.busy || !incident.description.trim() || !incident.reason.trim()}>Report fuel incident</button>
        </form>}
        {data.data?.exceptions.map((row) => <div key={row.id} className="grid gap-2 rounded-2xl border border-error/30 p-4 sm:grid-cols-[1fr_260px]">
          <div><strong>{row.kind}</strong><p className="text-sm">{row.description}</p><p className="text-xs text-outline">{row.reason}</p></div>
          {can('fuel.reconciliation.approve') && <div className="flex flex-col gap-2">
            <input className={input} required placeholder="Supervisor reason" value={reviewReasons[row.id] ?? ''} onChange={(event) => setReviewReasons({ ...reviewReasons, [row.id]: event.target.value })} />
            <div className="flex gap-2"><button type="button" className={secondary} disabled={mutation.busy || !reviewReasons[row.id]?.trim()} onClick={() => void mutation.save(() => api.reviewFuelException(row.id, true, reviewReasons[row.id]))}>Approve</button>
              <button type="button" className="rounded-xl border border-error/40 px-3 py-2 text-sm text-error disabled:opacity-50" disabled={mutation.busy || !reviewReasons[row.id]?.trim()} onClick={() => void mutation.save(() => api.reviewFuelException(row.id, false, reviewReasons[row.id]))}>Reject</button></div>
          </div>}
        </div>)}
        {!data.data?.exceptions.length && <p className="text-sm text-outline">No open fuel exceptions.</p>}
        <h3 className="pt-3 font-semibold">Recent price history</h3>
        <div className="divide-y divide-surface-container">{data.data?.prices.slice(0, 20).map((row) => <div key={row.id} className="flex justify-between gap-3 py-2 text-sm">
          <span>Grade {row.gradeId} · {new Date(row.effectiveAt).toLocaleString()} · {row.reason ?? 'Price update'}</span><strong>{formatMoney(row.pricePerLiter)}/L</strong>
        </div>)}</div>
      </section>}
  </MaintenancePage>;
}

export function Pts2Monitoring() {
  const { can } = useAuth();
  const writable = can('fuel.controller.manage');
  const reviewer = can('fuel.reconciliation.approve');
  const current = useAsync(() => api.ptsControllers(), 'pts2-controller-state');
  const setup = useAsync(() => api.fuelSetup(), 'pts2-equipment-options');
  const ops = useAsync(() => api.fuelOperations(), 'pts2-receipt-options');
  const shifts = useAsync(() => api.recentStationShifts(), 'pts2-shift-options');
  const register = useAsync(() => api.fuelRegister(), 'pts2-manual-candidates');
  const fallback = useAsync(() => reviewer ? api.manualFallbacks() : Promise.resolve({ stationShiftId: null, positions: [] }), `pts2-fallback:${reviewer}`);
  const mutation = useSave(current.reload);
  const fallbackMutation = useSave(fallback.reload);
  const [controllerCode, setControllerCode] = useState('');
  const [newSecret, setNewSecret] = useState('');
  const [controllerId, setControllerId] = useState(0);
  const [equipment, setEquipment] = useState({ equipmentKey: '', equipmentType: 'Nozzle', positionId: 0, tankId: 0 });
  const [review, setReview] = useState<Record<number, { reason: string; decision: string; deliveryId: number; receiptId: number; stationShiftId: number }>>({});
  const [fallbackReasons, setFallbackReasons] = useState<Record<number, string>>({});
  const positions = setup.data?.positions ?? [];
  const tanks = setup.data?.tanks ?? [];
  const controllers = current.data?.controllers ?? [];
  const events = current.data?.events ?? [];

  const addController = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void mutation.save(async () => {
      const created = await api.createPtsController(controllerCode);
      setNewSecret(created.secret); setControllerId(created.id); setControllerCode('');
    });
  };
  const saveMapping = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void mutation.save(async () => {
      await api.savePtsMapping(controllerId, { ...equipment, positionId: equipment.equipmentType === 'Nozzle' ? equipment.positionId : undefined,
        tankId: equipment.equipmentType === 'Tank' ? equipment.tankId : undefined, active: true });
      setEquipment({ equipmentKey: '', equipmentType: 'Nozzle', positionId: 0, tankId: 0 });
    });
  };
  const reviewEvent = (eventId: number) => {
    const item = review[eventId];
    if (!item) return;
    void mutation.save(async () => {
      await api.reviewPtsEvent(eventId, { decision: item.decision, reason: item.reason,
        fuelDeliveryId: item.deliveryId || undefined, receiptId: item.receiptId || undefined, stationShiftId: item.stationShiftId || undefined });
    });
  };
  const inputFor = (id: number) => review[id] ?? { reason: '', decision: 'Approve', deliveryId: 0, receiptId: 0, stationShiftId: 0 };

  return <MaintenancePage title="PTS-2 monitoring">
    {(mutation.error || fallbackMutation.error || current.error || setup.error || ops.error || shifts.error || fallback.error) && <Banner icon="error">{mutation.error || fallbackMutation.error || current.error || setup.error || ops.error || shifts.error || fallback.error}</Banner>}
    <Banner icon="info">Monitoring and recovery only. This setup does not start or stop pumps or change controller prices. Simulator data is isolated and cannot write station sales.</Banner>
    {!writable && <Banner icon="info">Read-only controller and event view.</Banner>}
    {(current.loading || setup.loading || ops.loading || shifts.loading || (reviewer && fallback.loading)) && <Spinner label="Loading PTS-2 monitor" />}
    {writable && <section className={panel}>
      <div><h2 className="font-semibold">Station controller</h2><p className="mt-1 text-sm text-outline">The station connector holds its secret locally and sends normalized, deduplicated events over the central API.</p></div>
      <form className="flex flex-wrap items-end gap-3" onSubmit={addController}>
        <label className="min-w-[240px] flex-1">Controller code<input className={input} required maxLength={64} pattern="[A-Za-z0-9_-]+" value={controllerCode} onChange={(event) => setControllerCode(event.target.value.toUpperCase())} placeholder="PTS2-STATION-01" /></label>
        <button className={primary} disabled={mutation.busy}>Register controller</button>
      </form>
      {newSecret && <div className="rounded-2xl border border-warning/40 bg-warning-container/40 p-4"><strong>Copy this station key now. It is shown only once.</strong><code className="mt-2 block break-all text-sm">{newSecret}</code></div>}
      <div className="grid gap-3 md:grid-cols-2">
        {controllers.map((controller) => <div key={controller.id} className="rounded-2xl border border-outline-variant/60 p-4">
          <button type="button" className="w-full text-left" onClick={() => setControllerId(controller.id)}><strong>{controller.controllerCode}</strong><span className="ml-2 rounded-full bg-brand-tint px-2 py-1 text-xs text-brand">{controller.active ? 'Active' : 'Disabled'}</span>
            <span className="mt-1 block text-sm text-outline">{controller.adapterVersion} · Last seen {controller.lastSeenAt ? new Date(controller.lastSeenAt).toLocaleString() : 'Never'}</span></button>
          <div className="mt-3 divide-y divide-surface-container">{controller.mappings.map((mapping) => <div key={mapping.id} className="py-2 text-sm">{mapping.equipmentKey} · {mapping.equipmentType} · {mapping.positionId ? positions.find((row) => row.id === mapping.positionId)?.label : tanks.find((row) => row.id === mapping.tankId)?.name ?? 'No mapped endpoint'}</div>)}</div>
        </div>)}
      </div>
      {!!controllerId && <form className="grid gap-3 rounded-2xl bg-surface-container-low p-4 sm:grid-cols-2" onSubmit={saveMapping}>
        <strong className="sm:col-span-2">Map controller equipment → station {controllers.find((row) => row.id === controllerId)?.controllerCode}</strong>
        <label>Controller equipment key<input className={input} required maxLength={80} value={equipment.equipmentKey} onChange={(event) => setEquipment({ ...equipment, equipmentKey: event.target.value })} placeholder="PUMP1_NOZZLE_A" /></label>
        <label>Equipment type<select className={input} value={equipment.equipmentType} onChange={(event) => setEquipment({ ...equipment, equipmentType: event.target.value })}><option>Nozzle</option><option>Tank</option><option>Pump</option><option>Equipment</option></select></label>
        {equipment.equipmentType === 'Nozzle' && <label>Nozzle<select className={input} required value={equipment.positionId || ''} onChange={(event) => setEquipment({ ...equipment, positionId: Number(event.target.value) })}><option value="">Choose nozzle</option>{positions.map((row) => <option key={row.id} value={row.id}>{row.label} · {row.gradeName}</option>)}</select></label>}
        {equipment.equipmentType === 'Tank' && <label>Tank<select className={input} required value={equipment.tankId || ''} onChange={(event) => setEquipment({ ...equipment, tankId: Number(event.target.value) })}><option value="">Choose tank</option>{tanks.map((row) => <option key={row.id} value={row.id}>{row.code} · {row.name}</option>)}</select></label>}
        <button className={`${primary} justify-self-end sm:col-span-2`} disabled={mutation.busy}>Save equipment mapping</button>
      </form>}
    </section>}

    {reviewer && <section className={panel}>
      <div><h2 className="font-semibold">Supervisor manual fallback</h2><p className="mt-1 text-sm text-outline">When a monitored nozzle is unavailable, explicitly enable conventional manual entry for this station shift. Record a reason and disable fallback when monitoring returns.</p></div>
      {!fallback.data?.stationShiftId && <Banner icon="warning" tone="warn">Open a station fuel shift before enabling manual fallback.</Banner>}
      {fallback.data?.positions.map((position) => <div key={position.positionId} className="grid items-center gap-3 rounded-2xl border border-outline-variant/60 p-4 sm:grid-cols-[1fr_260px_auto]">
        <span><strong>{position.label}</strong> · {position.gradeName}<span className="block text-sm text-outline">{position.enabled ? `Enabled: ${position.reason}` : 'Manual entry is supervisor-locked'}</span></span>
        <input className={input} placeholder="Supervisor reason" value={fallbackReasons[position.positionId] ?? ''} onChange={(event) => setFallbackReasons({ ...fallbackReasons, [position.positionId]: event.target.value })} />
        <button type="button" className={position.enabled ? 'rounded-xl border border-error/40 px-3 py-2 text-sm text-error disabled:opacity-50' : secondary}
          disabled={fallbackMutation.busy || !fallbackReasons[position.positionId]?.trim() || !fallback.data?.stationShiftId}
          onClick={() => void fallbackMutation.save(() => position.enabled
            ? api.disableManualFallback(position.positionId, fallbackReasons[position.positionId])
            : api.enableManualFallback(position.positionId, fallbackReasons[position.positionId]))}>{position.enabled ? 'Disable manual entry' : 'Enable manual entry'}</button>
      </div>)}
      {!fallback.data?.positions.length && <p className="text-sm text-outline">No controller-mapped nozzles yet.</p>}
    </section>}

    <section className={panel}>
      <div><h2 className="font-semibold">Controller event inbox</h2><p className="mt-1 text-sm text-outline">Retries are idempotent. Events keep device time, receive time, raw source data and their processing decision.</p></div>
      {events.map((row) => {
        const form = inputFor(row.id);
        const actionable = !['EvidenceOnly', 'MeasurementRecorded', 'FuelRecorded', 'SupervisorApproved', 'SupervisorAcknowledged', 'SupervisorRejected', 'ManualMatchConfirmed', 'ReceiptMatched'].includes(row.processingStatus);
        return <div key={row.id} className="grid gap-3 rounded-2xl border border-outline-variant/60 p-4 xl:grid-cols-[1fr_430px]">
          <div><div className="flex flex-wrap items-center gap-2"><strong>{row.eventType}</strong><span className="rounded-full bg-brand-tint px-2 py-1 text-xs text-brand">{row.processingStatus}</span></div>
            <p className="mt-1 text-sm">{row.equipmentKey} · {row.liters?.toFixed(3) ?? row.cumulativeLiters?.toFixed(3) ?? '—'} L · {row.pricePerLiter == null ? '—' : `${formatMoney(row.pricePerLiter)}/L`}</p>
            <p className="text-xs text-outline">Device {new Date(row.deviceAt).toLocaleString()} · Received {new Date(row.receivedAt).toLocaleString()} · Event {row.eventKey}</p>
          </div>
          {reviewer && actionable && <div className="grid gap-2">
            <div className="grid grid-cols-2 gap-2"><select className={input} value={form.decision} onChange={(event) => setReview({ ...review, [row.id]: { ...form, decision: event.target.value } })}>
              <option>Approve</option><option>Reject</option><option>MatchManual</option><option>MatchReceipt</option><option>Reprocess</option>
            </select><input className={input} required placeholder="Supervisor reason" value={form.reason} onChange={(event) => setReview({ ...review, [row.id]: { ...form, reason: event.target.value } })} /></div>
            {form.decision === 'MatchManual' && <select className={input} value={form.deliveryId || ''} onChange={(event) => setReview({ ...review, [row.id]: { ...form, deliveryId: Number(event.target.value) } })}>
              <option value="">Select manual fuel entry</option>{register.data?.pending.map((delivery) => <option key={delivery.id} value={delivery.id}>#{delivery.id} · {delivery.positionLabel} · {delivery.liters.toFixed(3)} L</option>)}
            </select>}
            {form.decision === 'MatchReceipt' && <select className={input} value={form.receiptId || ''} onChange={(event) => setReview({ ...review, [row.id]: { ...form, receiptId: Number(event.target.value) } })}>
              <option value="">Select supplier receipt</option>{ops.data?.receipts.filter((receipt) => receipt.status !== 2 && receipt.status !== 'Cancelled' && !events.some((event) => event.id !== row.id && event.matchedReceiptId === receipt.id)).map((receipt) => <option key={receipt.id} value={receipt.id}>{receipt.reference} · {receipt.tank} · {receipt.verifiedLiters.toFixed(3)} L</option>)}
            </select>}
            {form.decision === 'Reprocess' && <select className={input} value={form.stationShiftId || ''} onChange={(event) => setReview({ ...review, [row.id]: { ...form, stationShiftId: Number(event.target.value) } })}>
              <option value="">Station shift (use saved link if present)</option>{shifts.data?.map((shift) => <option key={shift.id} value={shift.id}>Shift {shift.id} · {new Date(shift.openedAt).toLocaleString()}</option>)}
            </select>}
            <button type="button" className={`${secondary} justify-self-end`} disabled={mutation.busy || !form.reason.trim()} onClick={() => reviewEvent(row.id)}>Record supervisor review</button>
          </div>}
        </div>;
      })}
      {!events.length && <p className="text-sm text-outline">No controller events received. The simulator can validate the local connector queue without sending operational station records.</p>}
    </section>
  </MaintenancePage>;
}

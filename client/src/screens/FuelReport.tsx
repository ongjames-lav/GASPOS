import { useState } from 'react';
import { BarChart } from '../components/BarChart';
import { DonutChart } from '../components/DonutChart';
import { VarianceBar } from '../components/FuelVisuals';
import { Link } from 'react-router-dom';
import { api } from '../api';
import { AppHeader } from '../components/AppHeader';
import { Banner, Spinner } from '../components/ui';
import { useAsync } from '../hooks';
import { formatMoney } from '../format';
import type { FuelException, FuelOutstanding, FuelReconciliation, PtsControllerEvent } from '../fuelTypes';

const card = 'panel p-5 sm:p-6';
const liters = (value: number) => `${value.toFixed(1)} L`;
const headings = 'bg-surface-container-low px-3 py-2.5 text-[13px] font-bold text-on-surface-variant';
const cell = 'whitespace-nowrap border-b border-surface-container px-3 py-2.5';
// The API sends enum names ("Open"); older rows and tests may still carry the number.
const isOpen = (status: number | string) => status === 0 || status === 'Open';
const exceptionStatus = (status: number | string) => typeof status === 'string' ? status : ['Open', 'Approved', 'Rejected', 'Resolved'][status] ?? 'Unknown';
const differenceClass = (value: number | null) => value == null || value === 0 ? 'text-outline' : 'font-semibold text-error';

type ClosingSnapshot = {
  nozzleReadings: FuelReconciliation['rows'];
  tankChecks: FuelReconciliation['tanks'];
  tillSessions: FuelReconciliation['tillSessions'];
  outstandingFuel: FuelOutstanding[];
  exceptionsAtClose: FuelException[];
  controllerEvents: PtsControllerEvent[];
};

function readClosingSnapshot(value: string | null | undefined): ClosingSnapshot | null {
  if (!value) return null;
  try {
    const snapshot = JSON.parse(value) as Partial<ClosingSnapshot>;
    return snapshot.nozzleReadings && snapshot.tankChecks && snapshot.tillSessions
      && snapshot.outstandingFuel && snapshot.exceptionsAtClose && snapshot.controllerEvents
      ? snapshot as ClosingSnapshot : null;
  } catch { return null; }
}

export function FuelReport() {
  const [shiftId, setShiftId] = useState<number | undefined>();
  const report = useAsync(() => api.fuelReconciliation(shiftId), `fuel-report:${shiftId ?? 'latest'}`);
  const data = report.data;
  const snapshot = data?.shift?.closedAt ? readClosingSnapshot(data.shift.closingSnapshotJson) : null;
  const rows = snapshot?.nozzleReadings ?? data?.rows ?? [];
  const tanks = snapshot?.tankChecks ?? data?.tanks ?? [];
  const tillSessions = snapshot?.tillSessions ?? data?.tillSessions ?? [];
  const outstandingFuel = snapshot?.outstandingFuel ?? data?.outstandingFuel ?? [];
  const liveOutstandingFuel = data?.outstandingFuel ?? [];
  const exceptions = snapshot?.exceptionsAtClose ?? data?.exceptions ?? [];
  const controllerEvents = snapshot?.controllerEvents ?? data?.controllerEvents ?? [];
  const closingEventIds = new Set(snapshot?.controllerEvents.map((event) => event.id) ?? []);
  const followUpEvents = snapshot ? (data?.controllerEvents ?? []).filter((event) => !closingEventIds.has(event.id)) : [];
  const followUpExceptions = snapshot ? (data?.exceptions ?? []).filter((item) => {
    const closedAt = new Date(data?.shift?.closedAt ?? 0).getTime();
    return new Date(item.createdAt).getTime() > closedAt || (item.reviewedAt != null && new Date(item.reviewedAt).getTime() > closedAt);
  }) : [];
  const hasController = rows.some((row) => row.controllerOpening != null || row.controllerClosing != null) || controllerEvents.length > 0;
  const nozzleHeadings = ['Nozzle', 'Opening (L)', 'Closing (L)', 'Recorded (L)', 'Variance (L)', ...(hasController ? ['PTS-2 opening', 'PTS-2 closing', 'PTS-2 variance'] : []), 'Unclaimed fuel'];
  const outstandingChanged = !!snapshot && JSON.stringify(liveOutstandingFuel) !== JSON.stringify(snapshot.outstandingFuel);
  return <div className="min-h-full bg-surface">
    <AppHeader />
    <main className="mx-auto flex max-w-[1280px] flex-col gap-4 px-6 py-5">
      <Link to="/reports" className="text-sm text-brand underline">All reports</Link>
      <div><h1 className="font-serif text-[28px]">Fuel reconciliation</h1><p className="mt-1 text-sm text-outline">Compare nozzle meters, documented fuel, tank stock and till settlement for a station shift.</p></div>
      {report.error && <Banner icon="error">{report.error}</Banner>}
      {report.loading && <Spinner />}
      {data && (data.shift ? <>
        <section className={card}>
          <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
            <label>Station shift <select className="field-control h-11" value={data.shift.id}
              onChange={(event) => setShiftId(Number(event.target.value))}>
              {data.recent.map((shift) => <option key={shift.id} value={shift.id}>Shift {shift.id} · {shift.closedAt ? 'Closed' : 'Open'} · {new Date(shift.openedAt).toLocaleString()}</option>)}
            </select></label>
            <span className="text-sm text-outline">{data.shift.closedAt ? `Closed ${new Date(data.shift.closedAt).toLocaleString()}` : 'Currently open'}{data.shift.closingReason ? ` · ${data.shift.closingReason}` : ''}</span>
          </div>
          {rows.length > 1 && <div className="mb-4 grid gap-4 xl:grid-cols-2">
            <BarChart title="Liters dispensed by pump" format={liters} bars={rows.map((r) => ({ label: r.positionLabel, value: r.recorded }))} />
            <DonutChart title="Share of fuel dispensed" format={liters} slices={rows.map((r) => ({ label: r.positionLabel, value: r.recorded }))} />
          </div>}
          <h2 className="mb-3 font-semibold">Nozzle meter reconciliation</h2>
          {rows.length ? <div className="overflow-x-auto"><table className="w-full text-left text-sm [&_th:nth-child(n+2)]:text-right [&_td:nth-child(n+2)]:text-right [&_td]:tnum">
            <thead><tr>{nozzleHeadings.map((label) => <th key={label} className={headings}>{label}</th>)}</tr></thead>
            <tbody>{rows.map((row) => <tr key={row.positionId}>
              <td className={cell}>{row.positionLabel}</td><td className={cell}>{row.opening.toFixed(3)}</td><td className={cell}>{row.closing?.toFixed(3) ?? '—'}</td>
              <td className={cell}>{row.recorded.toFixed(3)}</td><td className={cell}><VarianceBar value={row.variance ?? null} /></td>
              {hasController && <><td className={cell}>{row.controllerOpening?.toFixed(3) ?? '—'}</td><td className={cell}>{row.controllerClosing?.toFixed(3) ?? '—'}</td>
              <td className={`${cell} ${differenceClass(row.controllerVariance)}`}>{row.controllerVariance?.toFixed(3) ?? '—'}</td></>}
              <td className={cell}>{formatMoney(row.unpaid)}</td>
            </tr>)}</tbody>
          </table></div> : <p className="text-sm text-outline">No nozzle readings were captured for this shift.</p>}
        </section>

        <div className="grid gap-4 xl:grid-cols-2">
          <section className={`${card} xl:col-span-2`}>
            <h2 className="mb-3 font-semibold">Tank stock check</h2>
            {tanks.length ? <div className="overflow-x-auto"><table className="w-full text-left text-sm [&_th:nth-child(n+2)]:text-right [&_td:nth-child(n+2)]:text-right [&_td]:tnum">
              <thead><tr>{['Tank', 'Book (L)', 'Measured (L)', 'Difference (L)', 'Tolerance'].map((label) => <th key={label} className={`${headings} whitespace-nowrap`}>{label}</th>)}</tr></thead>
              <tbody>{tanks.map((tank) => <tr key={tank.id}>
                <td className={cell}>{tank.code} · {tank.name}</td><td className={cell}>{tank.bookLiters.toFixed(3)}</td>
                <td className={cell}>{tank.observedLiters?.toFixed(3) ?? 'No reading'}</td><td className={cell}><VarianceBar value={tank.varianceLiters ?? null} scale={50} /></td>
                <td className={cell}>{tank.toleranceLiters.toFixed(3)} L{tank.requiresReview ? ' · Review' : ''}</td>
              </tr>)}</tbody>
            </table></div> : <p className="text-sm text-outline">No active fuel tanks are configured.</p>}
          </section>
          <section className={card}>
            <h2 className="mb-3 font-semibold">Cashier till sessions</h2>
            {tillSessions.length ? <div className="overflow-x-auto"><table className="w-full text-left text-sm [&_th:nth-child(n+2)]:text-right [&_td:nth-child(n+2)]:text-right [&_td]:tnum">
              <thead><tr>{['Till / cashier', 'Cash received', 'Non-cash', 'Expected cash', 'Counted', 'Variance'].map((label) => <th key={label} className={headings}>{label}</th>)}</tr></thead>
              <tbody>{tillSessions.map((till) => <tr key={till.id}>
                <td className={cell}>{till.tillLabel} · {till.cashier}<span className="block text-xs text-outline">{isOpen(till.status) ? 'Open' : 'Closed'}</span></td>
                <td className={cell}>{formatMoney(till.cashPayments)}</td><td className={cell}>{formatMoney(till.nonCashPayments)}</td>
                <td className={cell}>{formatMoney(till.expectedCash)}</td><td className={cell}>{till.actualCash == null ? '—' : formatMoney(till.actualCash)}</td>
                <td className={`${cell} ${differenceClass(till.variance)}`}>{till.variance == null ? '—' : formatMoney(till.variance)}</td>
              </tr>)}</tbody>
            </table></div> : <p className="text-sm text-outline">No till sessions were opened in this station shift.</p>}
          </section>
        </div>

        <div className="grid gap-4 xl:grid-cols-2">
          <section className={card}>
            <h2 className="mb-3 font-semibold">Outstanding fuel and sale balances</h2>
            {outstandingFuel.length ? <div className="divide-y divide-surface-container">{outstandingFuel.map((row) => <div key={`${row.type}-${row.orderId ?? row.deliveryId}`} className="flex flex-wrap justify-between gap-2 py-3 text-sm">
              <span>{row.type === 'AssignedSale' ? `Sale ${row.orderNumber} · ${row.liters?.toFixed(3) ?? '—'} L across ${row.deliveryIds.length} fueling record(s)` : `${row.positionLabel} · ${row.gradeName} · ${row.liters?.toFixed(3) ?? '—'} L${row.requiresReview ? ' · supervisor review' : ' · not yet attached to a sale'}`}</span>
              <strong>{formatMoney(row.balance)}{row.type === 'AssignedSale' ? ' sale balance' : ''}</strong>
            </div>)}</div> : <p className="text-sm text-outline">No outstanding fuel from this station shift.</p>}
          </section>
          <section className={card}>
            <h2 className="mb-3 font-semibold">Exceptions</h2>
            {exceptions.length ? <div className="divide-y divide-surface-container">{exceptions.map((item) => <div key={item.id} className="py-3 text-sm">
              <div className="flex justify-between gap-2"><strong>{item.kind}</strong><span>{exceptionStatus(item.status)}</span></div>
              <p>{item.description}</p><p className="text-xs text-outline">{item.reason}</p>
            </div>)}</div> : <p className="text-sm text-outline">No fuel exceptions are recorded for this shift.</p>}
          </section>
        </div>

        {hasController && <section className={card}>
          <h2 className="mb-3 font-semibold">PTS-2 controller events</h2>
          {controllerEvents.length ? <div className="overflow-x-auto"><table className="w-full text-left text-sm [&_th:nth-child(n+3):nth-child(-n+5)]:text-right [&_td:nth-child(n+3):nth-child(-n+5)]:text-right [&_td]:tnum">
            <thead><tr>{['Event type', 'Equipment', 'Liters', 'Price / L', 'Amount', 'Device time', 'Received', 'Status'].map((label) => <th key={label} className={headings}>{label}</th>)}</tr></thead>
            <tbody>{controllerEvents.map((event) => <tr key={event.id}>
              <td className={cell}>{event.eventType}</td><td className={cell}>{event.equipmentKey}</td><td className={cell}>{event.liters?.toFixed(3) ?? '—'}</td>
              <td className={cell}>{event.pricePerLiter == null ? '—' : formatMoney(event.pricePerLiter)}</td><td className={cell}>{event.amount == null ? '—' : formatMoney(event.amount)}</td>
              <td className={cell}>{new Date(event.deviceAt).toLocaleString()}</td><td className={cell}>{new Date(event.receivedAt).toLocaleString()}</td><td className={cell}>{event.processingStatus}</td>
            </tr>)}</tbody>
          </table></div> : <p className="text-sm text-outline">No controller events recorded for this shift.</p>}
        </section>}
        {snapshot && (followUpEvents.length > 0 || followUpExceptions.length > 0 || outstandingChanged) && <section className={card}>
          <h2 className="mb-2 font-semibold">Activity recorded after close</h2>
          <p className="mb-3 text-sm text-outline">The closing snapshot above is preserved. This section shows later controller recovery, exception review, or settlement changes.</p>
          {outstandingChanged && <div className="mb-3 rounded-xl bg-brand-tint p-3 text-sm">
            <strong>Outstanding fuel updated after closing.</strong>
            {liveOutstandingFuel.length ? <span> Current open balances: {liveOutstandingFuel.map((item) => `${item.orderNumber ? `Sale ${item.orderNumber}` : item.positionLabel ?? 'Fuel'} ${formatMoney(item.balance)}`).join(' · ')}.</span> : <span> No fuel or sale balance remains open for this shift.</span>}
          </div>}
          {followUpExceptions.map((item) => <div key={item.id} className="border-t border-surface-container py-2 text-sm"><strong>{item.kind}</strong> · {item.description}<p className="text-xs text-outline">{item.reason}</p></div>)}
          {followUpEvents.map((event) => <div key={event.id} className="border-t border-surface-container py-2 text-sm"><strong>{event.eventType}</strong> · {event.equipmentKey} · {event.processingStatus}<p className="text-xs text-outline">Device {new Date(event.deviceAt).toLocaleString()} · received {new Date(event.receivedAt).toLocaleString()}</p></div>)}
        </section>}
      </> : <section className={card}><p>No station shifts have been opened.</p></section>)}
    </main>
  </div>;
}

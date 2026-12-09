import { useEffect, useState } from 'react';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { GradeTab, LowFuelAlert, PumpIcon, tankLevel } from './FuelVisuals';
import { formatMoney, formatUnitPrice } from '../format';
import type { FuelDelivery, FuelPosition } from '../fuelTypes';
import { randomId } from '../paths';
import { Banner } from './ui';
import { DialogShell } from './TillDialogs';

const lit = (value: number) => value.toFixed(3);

function fuelTotal(liters: number, pricePerLiter: number): string {
  // Both inputs have three decimal places. Scale them before multiplying so half cents round as on the server.
  const volumeInMilliliters = Math.round(liters * 1000);
  const priceInThousandths = Math.round(pricePerLiter * 1000);
  const cents = Math.round(volumeInMilliliters * priceInThousandths / 10000);
  return (cents / 100).toFixed(2);
}

export function FuelRegister({ locked, selected, onAdd }: {
  locked: boolean;
  selected: number[];
  onAdd: (delivery: FuelDelivery) => Promise<boolean>;
}) {
  const station = useAsync(() => api.fuelRegister(), 'fuel-register');
  const [entry, setEntry] = useState<{ pump: FuelPosition; stationShiftId: number; key: string } | null>(null);
  const [volume, setVolume] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const liters = Number(volume);
  const calculatedAmount = entry && liters > 0 && liters <= 1000 ? fuelTotal(liters, entry.pump.pricePerLiter) : '';
  const assignedOrders = [...new Map((station.data?.assigned ?? []).map((row) => [row.orderId, row])).values()];
  const { reload } = station;
  useEffect(() => {
    const refresh = () => reload();
    window.addEventListener('gaspos-shift-changed', refresh);
    return () => window.removeEventListener('gaspos-shift-changed', refresh);
  }, [reload]);

  const record = async () => {
    if (!entry) return;
    setBusy(true);
    setError('');
    try {
      await api.recordFuel({ clientRef: entry.key, positionId: entry.pump.id, stationShiftId: entry.stationShiftId, liters });
      setEntry(null);
      reload();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return <section className="shrink-0 rounded-2xl bg-white p-5 shadow-tile sm:p-7" aria-label="Fuel pumps and unpaid fuel">
    <div className="mb-4 flex items-center justify-between gap-3">
      <h2 className="text-lg font-semibold">Fuel</h2>
      <button type="button" onClick={reload} className="rounded-lg px-2 py-1 text-sm font-medium text-brand hover:bg-brand-tint">Refresh</button>
    </div>
    {station.error && <Banner icon="error">{station.error}</Banner>}
    {!!station.data?.pending.length && <div className="mb-5">
      <h3 className="mb-2 text-sm font-medium text-on-surface-variant">Ready to sell</h3>
      <div className="divide-y divide-surface-container rounded-2xl border border-outline-variant/60">
        {station.data.pending.map((delivery) => <div key={delivery.id} className="flex items-center justify-between gap-4 px-4 py-3">
          <div className="min-w-0">
            <div className="font-medium">{delivery.positionLabel}</div>
            <div className="text-sm text-outline">{delivery.gradeName} · <span className="tnum">{lit(delivery.liters)} L</span></div>
          </div>
          <div className="tnum ml-auto text-lg font-semibold">{formatMoney(delivery.total)}</div>
          <button type="button" disabled={locked || selected.includes(delivery.id)}
            className="h-11 shrink-0 rounded-xl bg-brand px-4 text-sm font-semibold text-white transition-colors hover:bg-brand-hover disabled:bg-surface-container-high disabled:text-outline"
            onClick={() => void onAdd(delivery)}>{selected.includes(delivery.id) ? 'In sale' : 'Add to sale'}</button>
        </div>)}
      </div>
    </div>}
    {station.data?.positions.length === 0 && <p className="text-sm text-outline">Set up fuel grades and pumps under Maintenance.</p>}
    {!!station.data?.positions.length && <>
      {station.data.stationShiftId === null && <p className="mb-2 text-sm text-outline">Open the station fuel shift before recording fuel.</p>}
      {station.data.stationShiftId !== null && !station.data.tillOpen && <p className="mb-2 text-sm text-outline">Open your cashier till session to record manual fuel.</p>}
      <h3 className="mb-2 text-sm font-medium text-on-surface-variant">Record fuel at a pump</h3>
      <div className="grid grid-cols-[repeat(auto-fill,minmax(11rem,1fr))] gap-3">
        {station.data.positions.map((pump) => <button type="button" key={pump.id}
          disabled={locked || station.data?.stationShiftId == null || !station.data?.tillOpen}
          onClick={() => {
            if (station.data?.stationShiftId == null || !station.data.tillOpen) return;
            setVolume(''); setError('');
            setEntry({ pump, key: randomId(), stationShiftId: station.data.stationShiftId });
          }}
          className="flex min-h-24 min-w-0 flex-col justify-between gap-2 rounded-2xl border border-outline-variant/60 p-4 text-left transition-colors hover:border-brand hover:bg-brand-tint/40 disabled:opacity-50">
          <span className="flex min-w-0 items-start justify-between gap-2"><span className="min-w-0 text-[17px] font-bold leading-6">{pump.label}</span><PumpIcon grade={pump.gradeName} className="h-9 w-7" /></span>
          <span className="flex items-center justify-between gap-2"><GradeTab name={pump.gradeName} /><span className="tnum whitespace-nowrap text-[16px] font-bold text-on-surface">{formatUnitPrice(pump.pricePerLiter)}<span className="text-[13px] font-medium text-outline">/L</span></span></span>
          {(() => {
            const tank = station.data?.tanks?.find((t) => t.id === pump.tankId);
            if (!tank) return null;
            const { percent, state } = tankLevel(tank.bookLiters, tank.capacityLiters);
            return <span className="flex items-center gap-2 text-xs text-outline" aria-label={`Tank ${Math.round(percent)} percent full`}>
              <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-surface-container"><span className="block h-full rounded-full" style={{ width: `${percent}%`, backgroundColor: state === 'critical' ? 'var(--color-error)' : state === 'low' ? 'var(--color-amber-warn)' : 'var(--color-brand)' }} /></span>
              <span className="tnum">{Math.round(percent)}%</span>
            </span>;
          })()}
        </button>)}
      </div>
    </>}
    <div className="mt-4 empty:hidden"><LowFuelAlert tanks={station.data?.tanks} /></div>
    {!!assignedOrders.length && <div className="mt-3 border-t border-surface-container pt-3">
      <h3 className="mb-1 text-sm font-semibold">Fuel attached to cashier sales</h3>
      <div className="max-h-32 overflow-y-auto">
        {assignedOrders.map((sale) => <div key={sale.orderId} className="flex items-center justify-between gap-3 border-b border-surface-container py-2 text-sm">
          <span>{sale.orderNumber} · {sale.requiresReview ? 'Supervisor review' : 'Partial or unpaid sale'}</span>
          <strong className="shrink-0 tabular-nums">Balance {formatMoney(sale.balance)}</strong>
        </div>)}
      </div>
    </div>}
    {entry && <DialogShell title="Record completed fuel" onClose={() => { if (!busy) setEntry(null); }} error={error}
      footer={<button type="submit" form="manual-fuel" disabled={busy}
        className="h-12 rounded-xl bg-brand px-4 font-semibold text-white disabled:opacity-50">Record fuel</button>}>
      <form id="manual-fuel" className="grid gap-5" onSubmit={(event) => { event.preventDefault(); void record(); }}>
        <p>{entry.pump.label} · {entry.pump.gradeName} · {formatUnitPrice(entry.pump.pricePerLiter)}/L</p>
        <label>Liters<input type="number" required min="0.001" max="1000" step="0.001" value={volume}
          className="block w-full field-control" onChange={(event) => {
            setVolume(event.target.value);
            setError('');
          }} /></label>
        <div className="rounded-2xl bg-brand-tint p-4">
          <span className="text-sm text-on-surface-variant">Calculated amount</span>
          <strong className="mt-1 block text-2xl tabular-nums text-brand">{calculatedAmount ? formatMoney(Number(calculatedAmount)) : 'Enter liters'}</strong>
          <p className="mt-1 text-xs text-on-surface-variant">Liters × captured station price per liter. The server recalculates and stores the final amount.</p>
        </div>
      </form>
    </DialogShell>}
  </section>;
}

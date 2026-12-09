import { useEffect, useState } from 'react';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { formatMoney, formatUnitPrice } from '../format';
import type { FuelDelivery, FuelPosition } from '../fuelTypes';
import { randomId } from '../paths';
import { Banner, Icon } from './ui';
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

  return <section className="shrink-0 rounded-[20px] bg-white p-5 shadow-tile sm:p-7" aria-label="Fuel pumps and unpaid fuel">
    <div className="mb-4 flex items-center justify-between gap-3">
      <h2 className="font-semibold">Fuel pumps</h2>
      <button type="button" onClick={reload} className="rounded-lg px-2 py-1 text-sm text-brand">Refresh fuel</button>
    </div>
    {station.error && <Banner icon="error">{station.error}</Banner>}
    {station.data?.positions.length === 0 && <p className="text-sm text-outline">Set up fuel grades and pumps under Maintenance.</p>}
    {!!station.data?.positions.length && <>
      {station.data.stationShiftId === null && <p className="mb-2 text-sm text-outline">Open the station fuel shift before recording fuel.</p>}
      {station.data.stationShiftId !== null && !station.data.tillOpen && <p className="mb-2 text-sm text-outline">Open your cashier till session to record manual fuel.</p>}
      <div className="grid grid-cols-1 gap-3 min-[400px]:grid-cols-2 sm:grid-cols-3">
        {station.data.positions.map((pump) => <button type="button" key={pump.id}
          disabled={locked || station.data?.stationShiftId == null || !station.data?.tillOpen}
          onClick={() => {
            if (station.data?.stationShiftId == null || !station.data.tillOpen) return;
            setVolume(''); setError('');
            setEntry({ pump, key: randomId(), stationShiftId: station.data.stationShiftId });
          }}
          className="flex min-w-0 flex-col gap-2 rounded-2xl border border-outline-variant/60 p-4 text-left text-sm hover:border-brand disabled:opacity-50">
          <span className="flex min-w-0 items-start gap-2 font-semibold"><Icon name="local_gas_station" className="shrink-0 text-brand" /><span className="min-w-0 break-words">{pump.label}</span></span>
          <span className="break-words">{pump.gradeName} · <span className="whitespace-nowrap">{formatUnitPrice(pump.pricePerLiter)}/L</span></span>
        </button>)}
      </div>
    </>}
    <div className="mt-4 max-h-40 overflow-y-auto">
      {station.data?.pending.map((delivery) => <div key={delivery.id} className="flex items-center justify-between gap-3 border-t border-surface-container py-3 text-sm">
        <span>{delivery.positionLabel} · {delivery.gradeName} · {lit(delivery.liters)} L · {formatMoney(delivery.total)}</span>
        <button type="button" disabled={locked || selected.includes(delivery.id)}
          className="shrink-0 rounded-lg bg-brand-tint px-2 py-1 font-medium text-brand disabled:opacity-50"
          onClick={() => void onAdd(delivery)}>{selected.includes(delivery.id) ? 'In sale' : 'Add to sale'}</button>
      </div>)}
    </div>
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
          className="block w-full rounded-xl border border-outline-variant px-3 py-2" onChange={(event) => {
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

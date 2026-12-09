import { useState } from 'react';
import { api, errorMessage } from '../api';
import { FloorMap } from '../components/FloorMap';
import { Banner } from '../components/ui';
import type { FloorPlan, StockRow } from '../types';

const field = 'h-11 rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';

/** Where one stock row sits at this branch: a zone of the floor plan, the bay in words and a pin on the map. */
export function ProductLocation({ productId, row, plan, onSaved }: { productId: number; row: StockRow; plan: FloorPlan; onSaved: (row: StockRow) => void }) {
  const [zoneId, setZoneId] = useState<number | null>(row.zoneId);
  const [aisle, setAisle] = useState(row.aisle);
  const [pin, setPin] = useState<{ x: number; y: number } | null>(row.pinX != null && row.pinY != null ? { x: row.pinX, y: row.pinY } : null);
  const [mapOpen, setMapOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const dirty = zoneId !== row.zoneId || aisle.trim() !== row.aisle || pin?.x !== (row.pinX ?? undefined) || pin?.y !== (row.pinY ?? undefined);

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      onSaved(await api.setLocation(productId, { variant: row.variant, zoneId, aisle: aisle.trim(), pinX: pin?.x ?? null, pinY: pin?.y ?? null }));
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="flex flex-col gap-2 pb-2">
      {error && <Banner icon="error">{error}</Banner>}
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-[12px] text-outline">Location</span>
        <select
          value={zoneId ?? ''}
          onChange={(event) => setZoneId(event.target.value === '' ? null : Number(event.target.value))}
          aria-label="Zone"
          className={`${field} min-w-40`}
        >
          <option value="">No zone</option>
          {plan.zones.map((zone) => (
            <option key={zone.id} value={zone.id}>
              {zone.name}
            </option>
          ))}
        </select>
        <input value={aisle} maxLength={80} onChange={(event) => setAisle(event.target.value)} placeholder="Aisle 4, Bay B-12" aria-label="Bay" className={`${field} min-w-48 flex-1`} />
        <button type="button" onClick={() => setMapOpen((open) => !open)} className="h-11 rounded-xl bg-surface-container-low px-4 text-[13px] font-medium text-on-surface">
          {pin ? 'Move pin' : 'Pin on map'}
        </button>
        {pin && (
          <button type="button" onClick={() => setPin(null)} className="h-11 px-2 text-[13px] text-outline underline">
            Clear pin
          </button>
        )}
        <button
          type="button"
          disabled={busy || !dirty}
          onClick={() => void save()}
          className="h-11 rounded-xl bg-brand px-4 text-[13px] font-semibold text-white disabled:opacity-50"
        >
          Save location
        </button>
      </div>
      {mapOpen && (
        <div className="max-w-xl">
          <p className="pb-1 text-[12px] text-outline">Tap the map where it sits.</p>
          <FloorMap plan={plan} zoneId={zoneId} pin={pin} onPick={(x, y) => setPin({ x, y })} />
        </div>
      )}
    </div>
  );
}

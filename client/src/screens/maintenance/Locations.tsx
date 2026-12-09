import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Card, fieldClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, EmptyState, Spinner } from '../../components/ui';
import type { FloorPlan, FloorZoneWrite, ZoneKind } from '../../types';

export const DEFAULT_ROOM = { width: 300, height: 150 };

export const KIND_LABELS: Record<ZoneKind, string> = { area: 'Area', shelf: 'Shelf', rack: 'Rack', table: 'Table', counter: 'Counter', wall: 'Wall' };

/** The floor plan's locations: the places products are put. Their position on the plan is drawn in the 3D builder. */
export function Locations() {
  const plan = useAsync(() => api.floorPlan(), 'maintenance-locations');

  return (
    <MaintenancePage title="Locations">
      {plan.error && <Banner icon="error">{plan.error}</Banner>}
      {plan.loading && !plan.data && <Spinner label="Loading the locations" />}
      {plan.data && <Editor key={JSON.stringify(plan.data)} plan={plan.data} onSaved={plan.reload} />}
    </MaintenancePage>
  );
}

function Editor({ plan, onSaved }: { plan: FloorPlan; onSaved: () => void }) {
  const [zones, setZones] = useState<(FloorZoneWrite & { used: number })[]>(() => plan.zones.map((z) => ({ ...z })));
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const room = plan.width > 0 && plan.height > 0 ? { width: plan.width, height: plan.height } : DEFAULT_ROOM;

  const change = (index: number, patch: Partial<FloorZoneWrite>) => setZones((current) => current.map((z, i) => (i === index ? { ...z, ...patch } : z)));

  const add = () => {
    const taken = new Set(zones.map((z) => z.name.toLowerCase()));
    let n = 1;
    while (taken.has((n === 1 ? 'New location' : `New location ${n}`).toLowerCase())) n++;
    setZones((current) => [
      ...current,
      { id: null, name: n === 1 ? 'New location' : `New location ${n}`, kind: 'area', x: 0, y: 0, width: Math.min(20, room.width), height: Math.min(10, room.height), rise: 0, used: 0 },
    ]);
  };

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.savePlan({ width: room.width, height: room.height, zones: zones.map(({ used: _used, ...zone }) => ({ ...zone, name: zone.name.trim() })) });
      onSaved();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      {error && <Banner icon="error">{error}</Banner>}
      <Card>
        <div className="flex flex-wrap items-center justify-between gap-3">
          <p className="text-[13px] text-on-surface-variant">Products are put in these. Draw them on the plan in the 3D view.</p>
          <div className="flex gap-2">
            <Link to="/stockroom/3d?edit=1" className="flex h-11 items-center rounded-xl bg-surface-container-low px-4 text-[13px] font-medium text-on-surface">
              Open the builder
            </Link>
            <button type="button" onClick={add} className="h-11 rounded-xl bg-surface-container-low px-4 text-[13px] font-medium text-on-surface">
              Add location
            </button>
          </div>
        </div>
      </Card>

      <Card>
        {zones.length === 0 && <EmptyState icon="location_on" title="No locations yet" hint="Add one, then put products in it from the product page." />}
        {zones.length > 0 && (
          <div className="flex flex-col gap-3">
            <div className="hidden grid-cols-[1fr_140px_96px_96px_auto] gap-3 text-[12px] font-medium text-outline sm:grid" aria-hidden="true">
              <span>Name</span>
              <span>Kind</span>
              <span>Height</span>
              <span>Products</span>
              <span className="w-[76px]" />
            </div>
            {zones.map((zone, index) => (
              <div key={zone.id ?? `new-${index}`} className="grid grid-cols-1 items-center gap-3 sm:grid-cols-[1fr_140px_96px_96px_auto]">
                <input value={zone.name} maxLength={60} onChange={(event) => change(index, { name: event.target.value })} aria-label="Location name" className={fieldClass} />
                <select value={zone.kind} onChange={(event) => change(index, { kind: event.target.value as ZoneKind })} aria-label="Kind" className={fieldClass}>
                  {(Object.keys(KIND_LABELS) as ZoneKind[]).map((kind) => (
                    <option key={kind} value={kind}>
                      {KIND_LABELS[kind]}
                    </option>
                  ))}
                </select>
                <input
                  type="number"
                  min={0}
                  max={1000}
                  inputMode="numeric"
                  value={zone.rise}
                  onChange={(event) => change(index, { rise: Number(event.target.value) || 0 })}
                  aria-label="Height in the 3D view (0 for the kind's usual)"
                  className={`${fieldClass} tnum`}
                />
                <span className="tnum text-[14px] text-on-surface-variant">{zone.used}</span>
                <button
                  type="button"
                  disabled={zone.used > 0}
                  title={zone.used > 0 ? 'Move its products to another location first' : undefined}
                  onClick={() => setZones((current) => current.filter((_, i) => i !== index))}
                  className="h-11 w-[76px] rounded-xl text-[13px] font-medium text-error disabled:opacity-40"
                >
                  Delete
                </button>
              </div>
            ))}
          </div>
        )}
      </Card>

      <div>
        <button type="button" disabled={busy} onClick={() => void save()} className="h-12 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50">
          Save locations
        </button>
      </div>
    </>
  );
}

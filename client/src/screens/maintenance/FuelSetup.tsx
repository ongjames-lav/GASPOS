import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api, errorMessage } from '../../api';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, Spinner } from '../../components/ui';
import { formatMoney } from '../../format';
import type { FuelGrade, FuelPosition, FuelUnit } from '../../fuelTypes';
import { useAsync } from '../../hooks';
import { useSettings } from '../../state/settings';

const input = 'w-full rounded-xl border border-outline-variant bg-white px-3 py-2 text-sm';
const panel = 'flex flex-col gap-6 rounded-[20px] bg-white p-5 shadow-tile sm:p-8';
const primary = 'rounded-xl bg-brand px-4 py-2 text-sm font-semibold text-white disabled:opacity-50';
const secondary = 'rounded-xl bg-brand-tint px-3 py-2 text-sm font-medium text-brand';

function useSaving(reload?: () => void) {
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const save = async (work: () => Promise<unknown>) => {
    setBusy(true);
    setError('');
    try {
      await work();
      reload?.();
      return true;
    } catch (caught) {
      setError(errorMessage(caught));
      return false;
    } finally {
      setBusy(false);
    }
  };
  return { error, busy, save };
}

export function Units() {
  const units = useAsync(() => api.units(), 'station-units');
  const [draft, setDraft] = useState<FuelUnit>({ code: '', name: '' });
  const mutation = useSaving(units.reload);
  return (
    <MaintenancePage title="Units of measure">
      {(mutation.error || units.error) && <Banner icon="error">{mutation.error || units.error}</Banner>}
      <form className={panel} onSubmit={(event) => {
        event.preventDefault();
        void mutation.save(async () => { await api.saveUnit(draft); setDraft({ code: '', name: '' }); });
      }}>
        <div className="grid gap-3 sm:grid-cols-2">
          <label>Unit code<input className={input} value={draft.code} maxLength={12} required
            onChange={(event) => setDraft({ ...draft, code: event.target.value })} /></label>
          <label>Unit name<input className={input} value={draft.name} maxLength={80} required
            onChange={(event) => setDraft({ ...draft, name: event.target.value })} /></label>
        </div>
        <button className={`${primary} self-end`} disabled={mutation.busy}>Save unit</button>
      </form>
      <section className={panel}>
        {units.loading && <Spinner />}
        {units.data?.map((unit) => <div key={unit.code} className="flex items-center justify-between border-b border-surface-container py-2">
          <span><strong>{unit.code}</strong> · {unit.name}</span>
          {unit.code === 'L' ? <span className="text-sm text-outline">Measured fuel</span> :
            <button type="button" className={secondary} onClick={() => setDraft(unit)}>Edit {unit.code}</button>}
        </div>)}
      </section>
    </MaintenancePage>
  );
}

const newGrade = (): Omit<FuelGrade, 'id'> & { id?: number } => ({ code: '', name: '', pricePerLiter: 0, taxClassId: null, active: true });

export function FuelSetup({ pumps = false }: { pumps?: boolean }) {
  const data = useAsync(() => api.fuelSetup(), 'station-fuel-setup');
  const taxes = useAsync(() => api.taxClasses(), 'station-fuel-tax');
  const mutation = useSaving(data.reload);
  const [grade, setGrade] = useState(newGrade);
  const [position, setPosition] = useState<Pick<FuelPosition, 'label' | 'gradeId' | 'active' | 'tankId'> & { id?: number }>(
    { label: '', gradeId: 0, active: true, tankId: null },
  );
  return (
    <MaintenancePage title={pumps ? 'Pumps and nozzles' : 'Fuel grades'}>
      {(mutation.error || data.error || taxes.error) && <Banner icon="error">{mutation.error || data.error || taxes.error}</Banner>}
      {pumps ? <>
        <form className={panel} onSubmit={(event) => {
          event.preventDefault();
          void mutation.save(async () => { await api.saveFuelPosition(position); setPosition({ label: '', gradeId: 0, active: true, tankId: null }); });
        }}>
          <h2 className="font-semibold">{position.id ? 'Edit pump or nozzle' : 'New pump or nozzle'}</h2>
          <div className="grid gap-3 sm:grid-cols-2">
            <label>Label<input className={input} required maxLength={60} placeholder="Pump 01 · Nozzle A" value={position.label}
              onChange={(event) => setPosition({ ...position, label: event.target.value })} /></label>
            <label>Fuel grade<select className={input} required value={position.gradeId || ''}
              onChange={(event) => setPosition({ ...position, gradeId: Number(event.target.value) })}>
              <option value="">Choose a grade</option>
              {data.data?.grades.map((row) => <option key={row.id} value={row.id}>{row.name}</option>)}
            </select></label>
          <label>Fuel tank (for stock tracking)<select className={input} value={position.tankId ?? ''}
            onChange={(event) => setPosition({ ...position, tankId: Number(event.target.value) || null })}>
            <option value="">No tank mapped</option>
            {data.data?.tanks.filter((tank) => tank.active && tank.gradeId === position.gradeId).map((tank) => <option key={tank.id} value={tank.id}>{tank.code} · {tank.name}</option>)}
          </select></label>
          </div>
          <label className="flex gap-2"><input type="checkbox" checked={position.active}
            onChange={(event) => setPosition({ ...position, active: event.target.checked })} />Active</label>
          <button className={`${primary} self-end`} disabled={mutation.busy}>Save pump</button>
        </form>
        <section className={panel}>{data.loading && <Spinner />}
          {data.data?.positions.map((row) => <div key={row.id} className="flex items-center justify-between gap-3 border-b border-surface-container py-2">
            <span><strong>{row.label}</strong> · {row.gradeName}{row.tankId ? ` · Tank ${data.data?.tanks.find((tank) => tank.id === row.tankId)?.code ?? row.tankId}` : ' · Tank not mapped'}{row.active ? '' : ' · Inactive'}</span>
            <button type="button" className={secondary} onClick={() => setPosition(row)}>Edit {row.label}</button>
          </div>)}
          {data.data?.positions.length === 0 && <p>No pumps or nozzles have been set up.</p>}
        </section>
      </> : <>
        <form className={panel} onSubmit={(event) => {
          event.preventDefault();
          void mutation.save(async () => { await api.saveFuelGrade(grade); setGrade(newGrade()); });
        }}>
          <h2 className="font-semibold">{grade.id ? 'Edit fuel grade' : 'New fuel grade'}</h2>
          <div className="grid gap-3 sm:grid-cols-2">
            <label>Grade code<input className={input} value={grade.code} required maxLength={24}
              onChange={(event) => setGrade({ ...grade, code: event.target.value })} /></label>
            <label>Grade name<input className={input} value={grade.name} required maxLength={100}
              onChange={(event) => setGrade({ ...grade, name: event.target.value })} /></label>
            <label>Price per liter<input className={input} type="number" value={grade.pricePerLiter || ''} required min="0.001" max="10000" step="0.001"
              onChange={(event) => setGrade({ ...grade, pricePerLiter: Number(event.target.value) })} /></label>
            <label>Tax class<select className={input} value={grade.taxClassId ?? ''}
              onChange={(event) => setGrade({ ...grade, taxClassId: Number(event.target.value) || null })}>
              <option value="">Business default</option>
              {taxes.data?.map((row) => <option key={row.id} value={row.id}>{row.name}</option>)}
            </select></label>
          </div>
          <label className="flex gap-2"><input type="checkbox" checked={grade.active}
            onChange={(event) => setGrade({ ...grade, active: event.target.checked })} />Active</label>
          <button className={`${primary} self-end`} disabled={mutation.busy}>Save grade</button>
        </form>
        <section className={panel}>{data.loading && <Spinner />}
          {data.data?.grades.map((row) => <div key={row.id} className="flex items-center justify-between gap-3 border-b border-surface-container py-2">
            <span><strong>{row.name}</strong> · {formatMoney(row.pricePerLiter)}/L{row.active ? '' : ' · Inactive'}</span>
            <button type="button" className={secondary} onClick={() => setGrade(row)}>Edit {row.name}</button>
          </div>)}
          {data.data?.grades.length === 0 && <p>No fuel grades have been set up.</p>}
          <Link className="text-sm font-medium text-brand underline" to="/maintenance/pumps">Set up pumps and nozzles</Link>
        </section>
      </>}
    </MaintenancePage>
  );
}

export function GasModules() {
  const { settings, reload } = useSettings();
  const mutation = useSaving(() => { void reload(); });
  return <MaintenancePage title="Modules">
    {mutation.error && <Banner icon="error">{mutation.error}</Banner>}
    <section className={panel}>
      <label className="flex items-start gap-3">
        <input className="mt-1" type="checkbox" checked={settings.merchandiseEnabled} disabled={mutation.busy}
          onChange={(event) => { const enabled = event.target.checked; void mutation.save(() => api.updateSettings({ ...settings, merchandiseEnabled: enabled })); }} />
        <span><strong>Merchandise checkout</strong><span className="block text-sm text-outline">Sell convenience-store products at the register.</span></span>
      </label>
    </section>
  </MaintenancePage>;
}

export function GasLicensing() {
  const status = useAsync(() => api.stationLicensing(), 'station-licensing');
  const mutation = useSaving(status.reload);
  const [client, setClient] = useState('');
  return <MaintenancePage title="Employee licensing">
    {(mutation.error || status.error) && <Banner icon="error">{mutation.error || status.error}</Banner>}
    <section className={panel}>
      {status.loading && <Spinner />}
      {status.data && <>
        <p><strong>Mode</strong> · {status.data.enforce ? 'Enforced' : 'Report only'}</p>
        <p><strong>Portal connector</strong> · {status.data.connectorConfigured ? 'Configured' : 'Unconfigured'}</p>
        {status.data.clientId ? <>
          <p><strong>Portal client</strong> · {status.data.clientId}</p>
          <Link className="text-brand underline" to="/maintenance/users">Manage employee seats in Users</Link>
          <button type="button" className={`${secondary} self-start`} disabled={mutation.busy || (!status.data.enforce && !status.data.connectorConfigured)}
            onClick={() => { const value = status.data!; void mutation.save(() => api.saveStationLicensing(value.clientId!, !value.enforce)); }}>
            {status.data.enforce ? 'Switch to report only' : 'Enforce verified seats'}
          </button>
        </> : <form className="grid gap-3" onSubmit={(event) => {
          event.preventDefault();
          void mutation.save(() => api.saveStationLicensing(client.trim(), false));
        }}>
          <label>Portal client document ID<input className={input} value={client} maxLength={128} required
            disabled={!status.data.connectorConfigured} onChange={(event) => setClient(event.target.value)} /></label>
          <button className={`${primary} self-start`} disabled={mutation.busy || !status.data.connectorConfigured}>Connect in report-only mode</button>
        </form>}
      </>}
    </section>
  </MaintenancePage>;
}

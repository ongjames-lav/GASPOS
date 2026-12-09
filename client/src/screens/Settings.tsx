import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync, useOnline } from '../hooks';
import { clockTime, formatMoney } from '../format';
import { BASE, deviceId } from '../paths';
import { useAuth } from '../state/auth';
import { arranged, groupsFor, useNavPrefs } from '../components/navMenu';
import { TILL_CHANGED } from '../components/AccountMenu';
import { Card, FormPage, Line, Section, actionClass } from '../components/FormPage';
import { OpenTillDialog, CashMovementDialog, XReadingDialog, CloseShiftDialog, EndOfDayDialog } from '../components/TillDialogs';
import { Banner, Icon, Spinner } from '../components/ui';
import { ConfirmDialog } from '../components/ConfirmDialog';
import type { MeterInput } from '../fuelTypes';

export function Settings() {
  const { can } = useAuth();

  return (
    <FormPage title="Register device" back="/" backLabel="station home">
      <MenuCard />
      <DeviceCard canTill={can('till.manage')} />
    </FormPage>
  );
}

export function Shifts() {
  const { can } = useAuth();
  return <FormPage title="Till & shifts" back="/" backLabel="station home">
    {can('fuel.reconciliation.approve') && <StationShiftCard />}
    {can('till.manage') && <TillCard />}
  </FormPage>;
}

function StationShiftCard() {
  const currentState = useAsync(() => api.currentStationShift(), 'station-shift-current');
  const fuel = useAsync(() => api.fuelSetup(), 'station-shift-nozzles');
  const history = useAsync(() => api.recentStationShifts(), 'station-shift-history');
  const current = currentState.data;
  const readings = useAsync(() => api.fuelReconciliation(current?.shift.id), `station-shift-recon:${current?.shift.id ?? 'latest'}`);
  const positions = (fuel.data?.positions ?? []).filter((row) => row.active);
  const prior = history.data?.find((row) => row.closedAt != null);
  const priorMeters = new Map((prior?.meters ?? []).map((row) => [row.positionId, row.closing]));
  const [opening, setOpening] = useState<Record<number, string>>({});
  const [resets, setResets] = useState<Record<number, string>>({});
  const [closing, setClosing] = useState<Record<number, string>>({});
  const [reason, setReason] = useState('');
  const [transfer, setTransfer] = useState(false);
  const [confirmClose, setConfirmClose] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    setOpening((old) => Object.fromEntries(positions.map((row) => [row.id, old[row.id] ?? (priorMeters.get(row.id) == null ? '' : String(priorMeters.get(row.id)))])));
  }, [fuel.data, history.data]);

  const open = async () => {
    setBusy(true); setError('');
    try {
      const meters: MeterInput[] = positions.map((row) => ({ positionId: row.id, reading: Number(opening[row.id]) }));
      const meterResetReasons = Object.fromEntries(positions.flatMap((row) => {
        const previous = priorMeters.get(row.id);
        return previous != null && Number(opening[row.id]) !== previous && resets[row.id]?.trim()
          ? [[row.id, resets[row.id].trim()]] : [];
      }));
      await api.openStationShift(meters, meterResetReasons);
      setReason(''); setResets({});
      currentState.reload(); history.reload(); readings.reload();
      window.dispatchEvent(new Event('gaspos-shift-changed'));
    } catch (caught) { setError(errorMessage(caught)); }
    finally { setBusy(false); }
  };

  const close = async () => {
    if (!current) return;
    setBusy(true); setError('');
    try {
      const meters: MeterInput[] = current.meters.map((row) => ({ positionId: row.positionId, reading: Number(closing[row.positionId]) }));
      await api.closeStationShift(current.shift.id, meters, reason.trim(), transfer);
      setConfirmClose(false); setReason(''); setTransfer(false); setClosing({});
      currentState.reload(); history.reload(); readings.reload();
      window.dispatchEvent(new Event('gaspos-shift-changed'));
    } catch (caught) { setError(errorMessage(caught)); setConfirmClose(false); }
    finally { setBusy(false); }
  };

  const inputClass = 'w-full rounded-xl border border-outline-variant bg-white px-3 py-2 text-sm tabular-nums';
  const outstanding = current?.outstandingFuel ?? [];

  return <Card>
    <Section title="Station fuel shift">
      {(error || currentState.error || fuel.error || history.error || readings.error) && <Banner icon="error">{error || currentState.error || fuel.error || history.error || readings.error}</Banner>}
      {(currentState.loading || fuel.loading || history.loading) && <Spinner label="Loading station fuel shift" />}
      {current ? <>
        <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl bg-brand-tint p-4">
          <div><strong className="block">Station shift #{current.shift.id} · Open</strong><span className="text-sm text-on-surface-variant">Opened {clockTime(current.shift.openedAt)} · {current.meters.length} nozzles</span></div>
          <span className="rounded-full bg-white px-3 py-1 text-sm text-brand">{current.activeTills.length} open till{current.activeTills.length === 1 ? '' : 's'}</span>
        </div>
        {!!current.activeTills.length && <p className="text-sm text-on-surface-variant">Close each cashier till before closing the station shift: {current.activeTills.map((till) => `${till.tillLabel} · ${till.cashier}`).join(', ')}.</p>}
        <div className="grid gap-3 md:grid-cols-2">
          {current.meters.map((meter) => {
            const recon = readings.data?.rows.find((row) => row.positionId === meter.positionId);
            const liters = recon?.recorded ?? 0;
            const delta = closing[meter.positionId] === undefined ? null : Number(closing[meter.positionId]) - meter.opening - liters;
            return <div key={meter.positionId} className="rounded-2xl border border-outline-variant/60 p-4">
              <strong>{meter.positionLabel}</strong>
              <p className="mt-1 text-sm text-on-surface-variant">Opening {meter.opening.toFixed(3)} L · Recorded {liters.toFixed(3)} L</p>
              <label className="mt-3 block text-sm">Closing meter (L)<input className={`${inputClass} mt-1`} type="number" min={meter.opening} step="0.001" value={closing[meter.positionId] ?? ''}
                onChange={(event) => setClosing({ ...closing, [meter.positionId]: event.target.value })} /></label>
              {delta != null && <p className={`mt-2 text-sm ${delta === 0 ? 'text-outline' : 'font-semibold text-error'}`}>Meter variance {delta.toFixed(3)} L</p>}
            </div>;
          })}
        </div>
        {!!outstanding.length && <section className="rounded-2xl border border-error/30 bg-error-container/20 p-4">
          <h4 className="font-semibold">Fuel to hand over ({outstanding.length})</h4>
          <div className="mt-2 grid gap-2 text-sm">
            {outstanding.map((item) => <div key={`${item.type}-${item.orderId ?? item.deliveryId}`} className="flex justify-between gap-3">
              <span>{item.type === 'AssignedSale' ? `Sale ${item.orderNumber} · ${item.liters?.toFixed(3) ?? '—'} L` : `${item.positionLabel} · ${item.gradeName} · ${item.liters?.toFixed(3) ?? '—'} L`}</span>
              <strong>{formatMoney(item.balance)}{item.requiresReview ? ' · Review' : ''}</strong>
            </div>)}
          </div>
          <label className="mt-3 flex items-start gap-2 text-sm"><input type="checkbox" checked={transfer} onChange={(event) => setTransfer(event.target.checked)} />I explicitly transfer these unsettled fueling records to the next station shift.</label>
        </section>}
        <label className="flex flex-col gap-1 text-sm">Supervisor close reason
          <textarea className={`${inputClass} min-h-20`} value={reason} onChange={(event) => setReason(event.target.value)} placeholder="Required when handing over fuel or recording a variance" />
        </label>
        <button type="button" disabled={busy || current.activeTills.length > 0 || current.meters.some((row) => !closing[row.positionId]?.trim()) || (outstanding.length > 0 && !transfer)}
          onClick={() => setConfirmClose(true)} className="h-12 self-end rounded-xl bg-brand px-5 text-sm font-semibold text-white disabled:opacity-50">Close station shift</button>
      </> : <>
        <p className="text-sm text-on-surface-variant">Open the shared station shift first. The opening nozzle readings carry forward from the previous close unless a supervisor records a reset.</p>
        {!positions.length && <Banner icon="warning" tone="warn">Add active fuel nozzles under Maintenance → Pumps and nozzles before opening the station shift.</Banner>}
        {!!positions.length && <div className="grid gap-3 md:grid-cols-2">
          {positions.map((position) => {
            const previous = priorMeters.get(position.id);
            const changed = previous != null && opening[position.id] !== undefined && Number(opening[position.id]) !== previous;
            return <div key={position.id} className="rounded-2xl border border-outline-variant/60 p-4">
              <strong>{position.label} · {position.gradeName}</strong>
              <label className="mt-2 block text-sm">Opening meter (L){previous != null && <span className="ml-1 text-outline">· carried {previous.toFixed(3)} L</span>}
                <input className={`${inputClass} mt-1`} type="number" min="0" step="0.001" value={opening[position.id] ?? ''}
                  onChange={(event) => setOpening({ ...opening, [position.id]: event.target.value })} /></label>
              {changed && <label className="mt-2 block text-sm">Supervisor reset reason<input className={`${inputClass} mt-1`} value={resets[position.id] ?? ''}
                onChange={(event) => setResets({ ...resets, [position.id]: event.target.value })} placeholder="Required for a changed reading" /></label>}
            </div>;
          })}
        </div>}
        <button type="button" disabled={busy || !positions.length || positions.some((row) => !opening[row.id]?.trim())
          || positions.some((row) => priorMeters.has(row.id) && Number(opening[row.id]) !== priorMeters.get(row.id) && !resets[row.id]?.trim())}
          onClick={() => void open()} className="h-12 self-end rounded-xl bg-brand px-5 text-sm font-semibold text-white disabled:opacity-50">Open station shift</button>
      </>}
    </Section>
    {confirmClose && <ConfirmDialog title="Close station fuel shift?"
      message="This saves an uneditable nozzle, tank, till, exception and outstanding-fuel snapshot for the handover."
      confirmLabel="Close station shift" tone="danger" onConfirm={() => void close()} onCancel={() => setConfirmClose(false)} />}
  </Card>;
}

function TillCard() {
  const shiftState = useAsync(() => api.currentShift(), 'settings-shift');
  const shift = shiftState.data ?? undefined;
  const dayState = useAsync(() => api.tillDay(), 'settings-day');
  const day = dayState.data ?? undefined;
  const navigate = useNavigate();
  const [till, setTill] = useState<'open' | 'cash' | 'x-reading' | 'close' | 'end-of-day' | null>(null);

  const tillChanged = () => {
    setTill(null);
    shiftState.reload();
    dayState.reload();
    window.dispatchEvent(new Event(TILL_CHANGED));
  };

  return (
    <Card>
      <Section title="Till">
        {shift ? (
          <>
            <div className="flex flex-col gap-1">
              <div className="flex items-center gap-2 text-[16px] font-semibold text-on-surface">
                <span className="h-2.5 w-2.5 rounded-full bg-brand" aria-hidden />
                {shift.tillLabel ?? 'Till'} is open
              </div>
              <div className="text-[14px] text-outline">
                {shift.associateName} · since {clockTime(shift.openedAt)} · float <span className="tnum">{formatMoney(shift.openingCash)}</span>
              </div>
            </div>
            <div className="grid grid-cols-2 gap-2">
              <button type="button" onClick={() => setTill('cash')} className={actionClass}>
                Cash in / out
              </button>
              <button type="button" onClick={() => setTill('x-reading')} className={actionClass}>
                X-reading
              </button>
            </div>
            <button
              type="button"
              onClick={() => setTill('close')}
              className="h-12 rounded-xl border border-error/40 text-[13px] font-semibold text-error hover:bg-error-container/40"
            >
              Close till (X-reading)
            </button>
          </>
        ) : (
          <div className="flex items-center justify-between gap-3">
            <span className="text-[14px] text-outline">{day?.zDone ? 'Z-reading done for today' : 'Till closed'}</span>
            <div className="flex gap-2">
              {day && day.waiting > 0 && (
                <button type="button" onClick={() => setTill('end-of-day')} className={actionClass}>
                  End-of-day Z-reading
                </button>
              )}
              {!day?.zDone && (
                <button
                  type="button"
                  onClick={() => setTill('open')}
                  className="h-12 rounded-xl bg-brand px-5 text-[13px] font-semibold text-white hover:bg-brand-dark"
                >
                  Open till
                </button>
              )}
            </div>
          </div>
        )}
      </Section>

      {till === 'open' && <OpenTillDialog onClose={() => setTill(null)} onOpened={tillChanged} />}
      {shift && till === 'cash' && <CashMovementDialog shiftId={shift.id} onClose={() => setTill(null)} onDone={tillChanged} />}
      {shift && till === 'x-reading' && <XReadingDialog shiftId={shift.id} onClose={() => setTill(null)} />}
      {shift && till === 'close' && <CloseShiftDialog shiftId={shift.id} onClose={() => setTill(null)} onClosed={tillChanged} />}
      {till === 'end-of-day' && (
        <EndOfDayDialog
          onClose={() => setTill(null)}
          onDone={(id) => {
            tillChanged();
            navigate(`/z-reading/${id}`);
          }}
        />
      )}
    </Card>
  );
}

function DeviceCard({ canTill }: { canTill: boolean }) {
  const online = useOnline();

  return (
    <Card>
      <Section title="Customer display and device">
        {canTill && (
          <button
            type="button"
            onClick={() => window.open(`${BASE.replace(/\/$/, '')}/counter/display`, 'ilaw-customer-display')}
            className={actionClass}
          >
            <Icon name="monitor" className="text-[18px]" />
            Open customer display
          </button>
        )}
        <Line label="Connection" value={online ? 'Online' : 'Offline'} />
        <Line label="Device" value={deviceId().slice(0, 8)} />
      </Section>
    </Card>
  );
}

/** The side menu, the way this person wants it: the order of the pages, and the ones they never use hidden. Kept per person on this device. */
function MenuCard() {
  const { can } = useAuth();
  const [prefs, save] = useNavPrefs();
  const pages = arranged(
    groupsFor(can).flat(),
    prefs.order,
  );
  const order = pages.map((p) => p.section);
  const move = (index: number, by: number) => {
    const next = [...order];
    [next[index], next[index + by]] = [next[index + by], next[index]];
    save({ ...prefs, order: next });
  };
  const show = (section: string, shown: boolean) =>
    save({ order, hidden: shown ? prefs.hidden.filter((s) => s !== section) : [...prefs.hidden, section] });
  const arrow = 'flex h-12 w-12 items-center justify-center rounded-xl text-on-surface-variant hover:bg-white disabled:opacity-30 disabled:hover:bg-transparent';
  const custom = prefs.order.length > 0 || prefs.hidden.length > 0;

  return (
    <Card>
      <Section title="Menu">
        <p className="text-[13px] text-outline">Put the pages you use most at the top, and hide the ones you never open. Settings always stays in the menu.</p>
        <ol className="flex flex-col gap-2">
          {pages.map((page, index) => {
            const shown = !prefs.hidden.includes(page.section);
            return (
              <li key={page.section} className="flex items-center gap-2 rounded-2xl bg-surface-container-low px-3 py-1">
                <span className="tnum w-5 text-center text-[12px] text-outline">{index + 1}</span>
                <Icon name={page.icon} className={`flex-shrink-0 text-[22px] ${shown ? 'text-on-surface-variant' : 'text-outline'}`} />
                <span className={`min-w-0 flex-1 truncate text-[14px] ${shown ? 'font-medium text-on-surface' : 'text-outline line-through'}`}>{page.label}</span>
                <button type="button" aria-label={`Move ${page.label} up`} disabled={index === 0} onClick={() => move(index, -1)} className={arrow}>
                  <Icon name="arrow_upward" className="text-[20px]" />
                </button>
                <button type="button" aria-label={`Move ${page.label} down`} disabled={index === pages.length - 1} onClick={() => move(index, 1)} className={arrow}>
                  <Icon name="arrow_downward" className="text-[20px]" />
                </button>
                <label className="flex h-12 cursor-pointer items-center gap-2 pl-1 text-[13px] text-on-surface-variant">
                  <input type="checkbox" checked={shown} onChange={(e) => show(page.section, e.target.checked)} className="h-5 w-5 accent-brand" />
                  <span className="w-12">{shown ? 'Shown' : 'Hidden'}</span>
                </label>
              </li>
            );
          })}
        </ol>
        <div>
          <button type="button" disabled={!custom} onClick={() => save({ order: [], hidden: [] })} className={`${actionClass} disabled:opacity-50`}>
            <Icon name="restart_alt" className="text-[18px]" />
            Put the menu back as it was
          </button>
        </div>
      </Section>
    </Card>
  );
}

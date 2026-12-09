import { useMemo, useState } from 'react';
import { errorMessage } from '../api';
import { useAsync } from '../hooks';
import type { LicenseSeat, StaffLicense } from '../types';
import { actionClass } from './FormPage';
import { Banner, Spinner } from './ui';

const day = (iso: string) => new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });

export function licenseLabel(license: StaffLicense) {
  const expiry = license.expiresAt && new Date(license.expiresAt).toLocaleDateString();
  return [license.status, license.seatCode, expiry && `Expires ${expiry}`].filter(Boolean).join(' · ');
}

/** The seat a person holds: its code and expiry, with the status as a chip. */
export function LicenseSummary({ license }: { license: StaffLicense }) {
  const tone =
    license.status === 'Active' ? 'bg-brand-tint text-brand'
    : license.status === 'Unassigned' || license.status === 'Pending' ? 'bg-surface-container-low text-on-surface-variant'
    : 'bg-error-container text-error';
  return (
    <div className="flex items-center justify-between gap-3">
      <div>
        <p className="text-[16px] font-semibold text-on-surface">{license.seatCode ?? 'No seat assigned'}</p>
        {license.expiresAt && <p className="text-[13px] text-on-surface-variant">Expires {day(license.expiresAt)}</p>}
      </div>
      <span className={`rounded-full px-3 py-1 text-[12px] font-semibold ${tone}`}>{license.status}</span>
    </div>
  );
}

export function LicenseSeatPicker({ load, assign, onAssigned, canAssign = true, label = 'Assign seat' }: {
  load: () => Promise<LicenseSeat[]>;
  assign: (seatId: string) => Promise<StaffLicense>;
  onAssigned: (assignment: StaffLicense) => void;
  canAssign?: boolean;
  label?: string;
}) {
  const seats = useAsync(load, 'license-seat-picker');
  const [selected, setSelected] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const sorted = useMemo(
    () => [...(seats.data ?? [])].sort((a, b) => a.seatCode.localeCompare(b.seatCode, undefined, { numeric: true })),
    [seats.data],
  );

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      onAssigned(await assign(selected));
      setSelected('');
    } catch (caught) {
      setError(errorMessage(caught));
      seats.reload();
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="grid gap-3">
      {seats.loading && <Spinner label="Loading available seats" />}
      {(error || seats.error) && <Banner icon="error">{error || seats.error}</Banner>}
      {seats.error && <button type="button" onClick={seats.reload} className={actionClass}>Retry</button>}
      {seats.data?.length === 0 && <p className="text-[13px] text-outline">No subscribed seats are available for this business.</p>}
      {!!sorted.length && (
        <>
          <div
            role="radiogroup"
            aria-label="Available seats"
            className="max-h-64 divide-y divide-outline-variant/30 overflow-y-auto rounded-xl border border-outline-variant"
          >
            {sorted.map((seat) => {
              const on = seat.seatId === selected;
              return (
                <button
                  key={seat.seatId}
                  type="button"
                  role="radio"
                  aria-checked={on}
                  disabled={busy}
                  onClick={() => setSelected(seat.seatId)}
                  className={`flex min-h-12 w-full items-center justify-between gap-3 px-4 text-left text-[14px] ${on ? 'bg-brand-tint font-semibold text-brand' : 'text-on-surface hover:bg-surface-container-low'}`}
                >
                  <span>{seat.seatCode}</span>
                  <span className="text-[13px] font-normal text-on-surface-variant">Expires {day(seat.expiresAt)}</span>
                </button>
              );
            })}
          </div>
          <button
            type="button"
            className="flex h-12 w-fit items-center justify-center rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-40"
            disabled={busy || !canAssign || !selected}
            onClick={() => void save()}
          >
            {busy ? 'Assigning…' : label}
          </button>
        </>
      )}
    </div>
  );
}

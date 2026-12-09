import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { dayAndTime, formatMoney } from '../format';
import { AppHeader } from '../components/AppHeader';
import { DialogShell } from '../components/TillDialogs';
import { Banner, EmptyState, Icon, Spinner } from '../components/ui';
import type { DrRow } from '../types';

type Filter = 'open' | 'billed' | 'cancelled' | 'all';

const FILTERS: { value: Filter; label: string }[] = [
  { value: 'open', label: 'Open' },
  { value: 'billed', label: 'Billed' },
  { value: 'cancelled', label: 'Cancelled' },
  { value: 'all', label: 'All' },
];

const TONE: Record<DrRow['status'], string> = {
  Open: 'bg-surface-container text-on-surface-variant',
  Billed: 'bg-brand text-white',
  Cancelled: 'bg-error/10 text-error',
};

/** Delivery receipts at the branch: what has gone out and is not billed yet, what was billed, what was cancelled. */
export function Deliveries() {
  const [filter, setFilter] = useState<Filter>('open');
  const { data, error, loading, reload } = useAsync<DrRow[]>(() => api.drList(filter), `deliveries:${filter}`);
  const [cancelling, setCancelling] = useState<DrRow | null>(null);
  const [reason, setReason] = useState('');
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => setProblem(null), [cancelling]);

  const cancel = async () => {
    if (!cancelling) return;
    setBusy(true);
    setProblem(null);
    try {
      await api.cancelDr(cancelling.number, reason.trim());
      setCancelling(null);
      setReason('');
      reload();
    } catch (caught) {
      setProblem(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  const overdue = data?.filter((r) => r.overdue).length ?? 0;

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto flex w-full max-w-[1180px] flex-1 flex-col gap-4 px-6 py-5">
        <div>
          <h1 className="font-serif text-[24px] text-on-surface">Deliveries</h1>
          <p className="text-[13px] text-outline">Delivery receipts are not invoices. An open one is billed from the counter queue, which issues the sales invoice.</p>
        </div>

        <div className="flex flex-wrap gap-2">
          {FILTERS.map((f) => (
            <button
              key={f.value}
              type="button"
              aria-pressed={filter === f.value}
              onClick={() => setFilter(f.value)}
              className={`h-10 rounded-full px-4 text-[13px] ${filter === f.value ? 'bg-brand-tint font-semibold text-brand' : 'bg-white text-on-surface-variant hover:bg-surface-container-low'}`}
            >
              {f.label}
            </button>
          ))}
        </div>

        {overdue > 0 && (
          <Banner icon="schedule" tone="warn">
            {overdue} open for 7 days or more.
          </Banner>
        )}
        {error && <Banner icon="error">{error}</Banner>}
        {loading && !data && <Spinner label="Loading deliveries" />}
        {data && data.length === 0 && <EmptyState icon="local_shipping" title="No delivery receipts here" hint="Press F10 at the Register to issue one." />}

        <div className="flex flex-col gap-2">
          {data?.map((r) => (
            <div key={r.number} className="flex items-center gap-4 rounded-2xl bg-white p-4 shadow-tile">
              <div className="min-w-0 flex-1">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-serif text-[18px] text-on-surface">{r.number}</span>
                  <span className={`rounded-full px-2.5 py-1 text-[11px] font-semibold ${TONE[r.status]}`}>{r.status}</span>
                  {r.overdue && <span className="rounded-full bg-error/10 px-2.5 py-1 text-[11px] font-semibold text-error">{r.ageDays} days</span>}
                  {r.invoice && <span className="text-[12px] text-outline">SI {r.invoice}</span>}
                </div>
                <div className="mt-0.5 truncate text-[13px] text-on-surface-variant">
                  {r.customer} • {r.units} item{r.units === 1 ? '' : 's'} • {r.issuedBy} • {dayAndTime(r.issuedAt)}
                  {r.cancelReason ? ` • ${r.cancelReason}` : ''}
                </div>
              </div>
              <span className="tnum flex-shrink-0 text-[16px] font-semibold text-on-surface">{formatMoney(r.total)}</span>
              <div className="flex flex-shrink-0 gap-1">
                <Link to={`/dr/${encodeURIComponent(r.number)}`} aria-label={`Print ${r.number}`} className="flex h-11 w-11 items-center justify-center rounded-xl bg-surface-container-low text-on-surface hover:bg-surface-container">
                  <Icon name="print" className="text-[20px]" />
                </Link>
                {r.status === 'Open' && (
                  <button type="button" onClick={() => { setCancelling(r); setReason(''); }} aria-label={`Cancel ${r.number}`} className="flex h-11 w-11 items-center justify-center rounded-xl bg-surface-container-low text-on-surface hover:bg-surface-container">
                    <Icon name="block" className="text-[20px]" />
                  </button>
                )}
              </div>
            </div>
          ))}
        </div>
      </main>

      {cancelling && (
        <DialogShell
          title={`Cancel ${cancelling.number}?`}
          onClose={busy ? () => undefined : () => setCancelling(null)}
          error={problem}
          width="w-[420px]"
          footer={
            <div className="flex gap-2">
              <button type="button" onClick={() => setCancelling(null)} disabled={busy} className="h-[56px] flex-1 rounded-xl border border-outline-variant text-[15px] font-semibold text-on-surface-variant">
                Keep it
              </button>
              <button type="button" disabled={busy || reason.trim() === ''} onClick={() => void cancel()} className="flex h-[56px] flex-[2] items-center justify-center rounded-xl bg-error text-[15px] font-semibold text-white disabled:opacity-50">
                {busy ? <Spinner /> : 'Cancel the delivery receipt'}
              </button>
            </div>
          }
        >
          <p className="text-[14px] text-on-surface-variant">The stock goes back on the shelf and the order is cancelled.</p>
          <label className="flex flex-col gap-1 text-[12px] font-semibold text-on-surface-variant">
            Why
            <input value={reason} onChange={(e) => setReason(e.target.value)} maxLength={200} className="h-12 rounded-xl border border-outline-variant bg-white px-3 text-[15px] font-normal text-on-surface outline-none focus:border-brand" />
          </label>
        </DialogShell>
      )}
    </div>
  );
}

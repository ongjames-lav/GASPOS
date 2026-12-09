import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api';
import { useAuth } from '../state/auth';
import { VoidDialog } from '../components/VoidDialog';
import { useAsync } from '../hooks';
import { clockTime, formatMoney } from '../format';
import { AppHeader } from '../components/AppHeader';
import { Banner, EmptyState, Icon, Spinner } from '../components/ui';
import type { TodayOrder, TodayStage } from '../types';

const STAGES: Record<TodayStage, { label: string; tone: string }> = {
  unpaid: { label: 'Waiting for payment', tone: 'bg-surface-container text-on-surface-variant' },
  part: { label: 'Part paid', tone: 'bg-surface-container text-on-surface-variant' },
  waiting: { label: 'Waiting for stock', tone: 'bg-surface-container text-on-surface-variant' },
  preparing: { label: 'Preparing', tone: 'bg-brand-tint text-brand' },
  complete: { label: 'Complete', tone: 'bg-brand text-white' },
  voided: { label: 'Voided', tone: 'bg-error/10 text-error' },
};

const FILTERS: { value: 'all' | TodayStage; label: string }[] = [
  { value: 'all', label: 'All' },
  { value: 'unpaid', label: 'Waiting for payment' },
  { value: 'part', label: 'Part paid' },
  { value: 'complete', label: 'Complete' },
  { value: 'voided', label: 'Voided' },
];

/** Every order in play at the branch today and the stage it has reached, for the counter and the manager. */
export function TodayOrders() {
  const { data, error, loading, refresh } = useAsync<TodayOrder[]>(() => api.todayOrders(), 'today-orders');
  const [filter, setFilter] = useState<'all' | TodayStage>('all');
  const [term, setTerm] = useState('');
  const { can } = useAuth();
  const [voiding, setVoiding] = useState<string | null>(null);

  useEffect(() => {
    const timer = window.setInterval(() => void refresh(), 15000);
    const onWake = () => document.visibilityState === 'visible' && void refresh();
    document.addEventListener('visibilitychange', onWake);
    return () => {
      window.clearInterval(timer);
      document.removeEventListener('visibilitychange', onWake);
    };
  }, [refresh]);

  const counts = useMemo(() => {
    const by: Partial<Record<TodayStage, number>> = {};
    for (const o of data ?? []) by[o.stage] = (by[o.stage] ?? 0) + 1;
    return by;
  }, [data]);

  const words = term.toLowerCase().split(/\s+/).filter(Boolean);
  const shown = (data ?? []).filter(
    (o) => (filter === 'all' || o.stage === filter) && words.every((w) => `${o.number} ${o.customer} ${o.associate}`.toLowerCase().includes(w)),
  );

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto flex w-full max-w-[1280px] flex-1 flex-col gap-4 px-6 py-5">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <h1 className="text-balance font-serif text-2xl text-on-surface">Today's sales</h1>
            <p className="text-[13px] text-outline">{data ? `${data.length} transaction${data.length === 1 ? '' : 's'} at this station` : 'Loading'}</p>
          </div>
          <div className="flex w-full items-center gap-2 sm:w-auto">
            <label className="flex h-12 w-full items-center gap-2 sm:w-[260px] rounded-xl bg-white px-3 shadow-sm">
              <Icon name="search" className="text-[20px] text-outline" />
              <input
                value={term}
                onChange={(e) => setTerm(e.target.value)}
                placeholder="Transaction, customer or cashier"
                aria-label="Find a transaction"
                className="min-w-0 flex-1 border-0 bg-transparent text-[14px] outline-none placeholder:text-outline"
              />
            </label>
            <button type="button" onClick={() => void refresh()} aria-label="Refresh" className="flex h-12 w-12 items-center justify-center rounded-xl bg-white text-on-surface-variant shadow-sm hover:bg-surface-container-low">
              <Icon name="refresh" className="text-[22px]" />
            </button>
          </div>
        </div>

        <div className="flex flex-wrap gap-2">
          {FILTERS.map((f) => {
            const count = f.value === 'all' ? (data?.length ?? 0) : (counts[f.value] ?? 0);
            const on = filter === f.value;
            return (
              <button
                key={f.value}
                type="button"
                aria-pressed={on}
                onClick={() => setFilter(f.value)}
                className={`h-10 rounded-lg px-4 text-[13px] transition-colors ${on ? 'bg-brand-tint font-semibold text-brand' : 'bg-white text-on-surface-variant hover:bg-surface-container-low'}`}
              >
                {f.label} <span className="tnum">{count}</span>
              </button>
            );
          })}
        </div>

        {error && <Banner icon="error">{error}</Banner>}
        {loading && !data && <Spinner label="Loading today's sales" />}
        {data && shown.length === 0 && <EmptyState icon="receipt_long" title="No matching sales" hint="Record and settle a delivery at the fuel register." />}

        <div className="flex flex-col gap-2">
          {shown.map((o) => (
            <div key={o.number} className="flex items-center gap-5 rounded-2xl bg-white p-5 shadow-tile sm:p-6">
              <div className="min-w-0 flex-1">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-serif text-[18px] text-on-surface">{o.number}</span>
                  <span className={`rounded-lg px-2.5 py-1 text-xs font-semibold ${STAGES[o.stage].tone}`}>{STAGES[o.stage].label}</span>
                  {o.dr && <span className="rounded-full bg-surface-container px-2.5 py-1 text-xs font-semibold text-on-surface-variant">{o.dr}</span>}
                </div>
                <div className="mt-0.5 truncate text-[13px] text-on-surface-variant">
                  {o.customer} • {o.items} item{o.items === 1 ? '' : 's'} • {o.associate} • {clockTime(o.at)}
                </div>
              </div>
              <div className="tnum flex-shrink-0 text-right">
                <div className="text-[16px] font-semibold text-on-surface">{formatMoney(o.total)}</div>
                <div className="text-[12px] text-outline">
                  {o.stage === 'voided' ? '' : o.balance > 0 ? `${formatMoney(o.paid)} paid • ${formatMoney(o.balance)} due` : 'Paid'}
                </div>
              </div>
              {o.receipt && <Link to={`/invoice/${encodeURIComponent(o.number)}`}
                className="flex h-10 shrink-0 items-center rounded-lg bg-brand-tint px-4 text-sm font-bold text-brand">Invoice</Link>}
              {o.stage === 'complete' && can('counter.use') && (
                <button
                  type="button"
                  onClick={() => setVoiding(o.number)}
                  className="h-10 flex-shrink-0 rounded-xl px-3 text-[13px] font-medium text-error hover:bg-error/10"
                >
                  Void invoice
                </button>
              )}
            </div>
          ))}
        </div>
      </main>

      {voiding && (
        <VoidDialog
          title="Void this invoice?"
          message={`Void the invoice for ${voiding}? Its number stays in the journal marked VOID. Dispensed liters remain in the pump record.`}
          onVoid={async (pin, reason) => {
            await api.voidOrder(voiding, pin, reason);
            setVoiding(null);
            void refresh();
          }}
          onClose={() => setVoiding(null)}
        />
      )}
    </div>
  );
}

import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { clockTime, formatMoney, relativeTime } from '../format';
import { AppHeader } from '../components/AppHeader';
import { Banner, Chip, EmptyState, Icon, Spinner } from '../components/ui';
import { useOrder } from '../state/order';
import type { AdvanceOrder } from '../types';

const FILTERS: { value: string; label: string }[] = [
  { value: 'all', label: 'All' },
  { value: 'Waiting for stock', label: 'Waiting for stock' },
  { value: 'Ready: balance due', label: 'Balance due' },
  { value: 'Paid: waiting for stock', label: 'Paid, waiting' },
];

/**
 * Orders that are not finished: a deposit is paid and stock or the balance is still to come, or the order is paid and
 * still waiting for stock. Stock counted in goes to the oldest of them by itself; "Check stock" does it again on request.
 */
export function AdvanceOrders() {
  const navigate = useNavigate();
  const { adopt } = useOrder();
  const orders = useAsync<AdvanceOrder[]>(() => api.advanceOrders(), 'advance-orders');
  const [filter, setFilter] = useState('all');
  const [note, setNote] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const shown = (orders.data ?? []).filter((o) => filter === 'all' || o.status === filter);

  const checkStock = async () => {
    setBusy(true);
    setError(null);
    try {
      const { filled } = await api.checkStock();
      setNote(filled > 0 ? `${filled} unit${filled === 1 ? '' : 's'} given to waiting orders.` : 'No stock to give out yet.');
      orders.reload();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  // The balance is paid at the Register, like any order waiting for payment.
  const collect = async (order: AdvanceOrder) => {
    setError(null);
    try {
      adopt(await api.order(order.number));
      navigate('/register');
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto flex w-full max-w-[1280px] flex-1 flex-col gap-4 px-6 py-5">
        <div className="flex items-center justify-between gap-3">
          <div>
            <h1 className="font-serif text-[24px] text-on-surface">Advance orders</h1>
            <p className="text-[13px] text-outline">
              {orders.data ? `${orders.data.length} not complete` : 'Loading'}
            </p>
          </div>
          <button
            type="button"
            disabled={busy}
            onClick={() => void checkStock()}
            className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm disabled:opacity-60"
          >
            <Icon name="sync" className={`text-[20px] ${busy ? 'animate-spin' : ''}`} />
            Check stock
          </button>
        </div>

        <div className="flex gap-2 overflow-x-auto pb-1">
          {FILTERS.map((f) => (
            <Chip key={f.value} active={filter === f.value} onClick={() => setFilter(f.value)}>
              {f.label}
            </Chip>
          ))}
        </div>

        {(error || orders.error) && <Banner icon="error">{error ?? orders.error}</Banner>}
        {note && (
          <Banner tone="info" icon="check_circle" onDismiss={() => setNote(null)}>
            {note}
          </Banner>
        )}
        {orders.loading && !orders.data && <Spinner label="Loading the orders" />}
        {orders.data && shown.length === 0 && <EmptyState icon="pending_actions" title="Nothing to chase" hint="Orders with a deposit or waiting for stock appear here." />}

        <div className="flex flex-col gap-3">
          {shown.map((order) => (
            <article key={order.number} className="flex flex-col gap-3 rounded-[18px] bg-white p-5 shadow-tile">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <div className="flex items-center gap-3">
                    <span className="font-serif text-[22px] leading-none text-on-surface">{order.number}</span>
                    <span className={`rounded-full px-3 py-1 text-[12px] font-medium ${order.status === 'Ready: balance due' ? 'bg-brand-tint text-brand' : 'bg-surface-container text-on-surface-variant'}`}>
                      {order.status}
                    </span>
                  </div>
                  <div className="mt-1.5 text-[13px] text-on-surface-variant">
                    {order.customer} • ordered {clockTime(order.sentAt)} ({relativeTime(order.sentAt)}) • {order.invoice ? `SI ${order.invoice}` : 'no SI yet'}
                  </div>
                </div>
                <div className="tnum text-right text-[13px] text-on-surface-variant">
                  <div>
                    Total <strong className="text-on-surface">{formatMoney(order.total)}</strong>
                  </div>
                  <div>
                    Paid <strong className="text-on-surface">{formatMoney(order.paid)}</strong>
                  </div>
                  <div>
                    Balance <strong className="text-[16px] text-on-surface">{formatMoney(order.balance)}</strong>
                  </div>
                </div>
              </div>

              <div className="flex flex-col divide-y divide-outline-variant/30 text-[14px]">
                {order.lines.map((line, index) => (
                  <div key={index} className="flex items-center justify-between gap-3 py-2">
                    <span className="min-w-0 truncate text-on-surface">
                      {line.name}
                      {line.details && <span className="text-outline"> • {line.details}</span>}
                    </span>
                    <span className="tnum flex-shrink-0 text-on-surface-variant">
                      × {line.quantity}
                      {line.waiting > 0 && <span className="ml-2 font-medium text-brand">{line.waiting} waiting</span>}
                    </span>
                  </div>
                ))}
              </div>

              <div className="flex gap-2">
                {order.balance > 0 && (
                  <button type="button" onClick={() => void collect(order)} className="h-12 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white">
                    Collect balance
                  </button>
                )}
                <button
                  type="button"
                  onClick={() => navigate(`/deposit/${encodeURIComponent(order.number)}`)}
                  className="flex h-12 items-center gap-2 rounded-xl border border-outline-variant px-4 text-[14px] font-medium text-on-surface"
                >
                  <Icon name="print" className="text-[18px]" />
                  Deposit slip
                </button>
              </div>
            </article>
          ))}
        </div>
      </main>
    </div>
  );
}

import { assetUrl } from '../paths';
import { useEffect, useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync, useOrderEvents } from '../hooks';
import { formatMoney, relativeTime, dayAndTime } from '../format';
import { AppHeader } from '../components/AppHeader';
import { Icon, Banner, Spinner, EmptyState, StatusPill, Segmented } from '../components/ui';
import { PickBadge } from '../components/PickBadge';
import { useOrder } from '../state/order';
import type { OrderStatus, OrderSummary } from '../types';
import { useSettings, taxCaption } from '../state/settings';

type Tab = 'open' | 'sent' | 'quotes' | 'completed';

const TABS: Tab[] = ['open', 'sent', 'quotes', 'completed'];

const EDITABLE: OrderStatus[] = ['Draft', 'Held', 'Quote'];

function matchesTab(order: OrderSummary, tab: Tab): boolean {
  switch (tab) {
    case 'open':
      return order.status === 'Draft' || order.status === 'Held';
    case 'sent':
      return order.status === 'SentToCashier';
    case 'quotes':
      return order.status === 'Quote';
    case 'completed':
      return order.status === 'Completed' || order.status === 'Cancelled';
  }
}

export function MyOrders() {
  const { settings } = useSettings();
  const navigate = useNavigate();
  const { number } = useParams();
  const { load, busy } = useOrder();

  const [tab, setTab] = useState<Tab>('open');
  const [selected, setSelected] = useState<string | null>(number ?? null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [working, setWorking] = useState(false);

  const { data: orders, loading, error, reload, refresh: refreshOrders } = useAsync(() => api.orders(), 'orders');

  const filtered = (orders ?? []).filter((order) => matchesTab(order, tab));
  const current = (orders ?? []).find((order) => order.number === selected) ?? null;

  const detail = useAsync(
    () => (selected === null ? Promise.resolve(null) : api.order(selected)),
    String(selected),
  );

  // The counter settles tickets while this list is open: refresh the list and, when it is
  // the order on screen, the panel too — quietly, so the list does not flash empty.
  const refreshDetail = detail.refresh;
  useOrderEvents((changed) => {
    void refreshOrders();
    if (changed === null || changed === selected) void refreshDetail();
  });

  // Arriving from a confirmation link: show the tab that actually holds that order.
  const deepLinked = useRef(false);
  useEffect(() => {
    if (deepLinked.current || !number || !orders) return;

    const target = orders.find((order) => order.number === number);
    if (!target) return;

    deepLinked.current = true;
    setTab(TABS.find((candidate) => matchesTab(target, candidate)) ?? 'open');
    setSelected(target.number);
  }, [number, orders]);

  // Keep the panel pointed at something visible when the tab changes.
  useEffect(() => {
    if (filtered.length > 0 && !filtered.some((order) => order.number === selected)) {
      setSelected(filtered[0].number);
    }
  }, [filtered, selected]);

  const act = async (action: () => Promise<void>) => {
    setWorking(true);
    setActionError(null);
    try {
      await action();
      reload();
    } catch (caught) {
      setActionError(errorMessage(caught));
    } finally {
      setWorking(false);
    }
  };

  const resume = async (target: string) => {
    await load(target);
    navigate('/order');
  };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />

      <main className="mx-auto w-full max-w-[1280px] flex flex-1 flex-col gap-4 px-6 py-5">
        <div className="flex items-end justify-between">
          <div>
            <h1 className="font-serif text-[24px] text-on-surface">My orders</h1>
            <p className="text-[13px] text-outline">
              {orders ? `${orders.length} orders total` : 'Loading'} • Showroom Terminal 04
            </p>
          </div>
          <span className="rounded-full bg-surface-container-low px-3 py-1.5 text-[12px] font-medium text-on-surface-variant">
            {new Date().toLocaleDateString('en-PH', { weekday: 'long', day: '2-digit', month: 'short' })}
          </span>
        </div>

        <div className="w-full max-w-[620px]">
          <Segmented<Tab>
            value={tab}
            onChange={setTab}
            options={[
              { value: 'open', label: `Open (${(orders ?? []).filter((o) => matchesTab(o, 'open')).length})` },
              { value: 'sent', label: `Cashier (${(orders ?? []).filter((o) => matchesTab(o, 'sent')).length})` },
              { value: 'quotes', label: `Quotes (${(orders ?? []).filter((o) => matchesTab(o, 'quotes')).length})` },
              { value: 'completed', label: `Closed (${(orders ?? []).filter((o) => matchesTab(o, 'completed')).length})` },
            ].filter((option) => settings.quotesEnabled || option.value !== 'quotes') as { value: Tab; label: string }[]}
          />
        </div>

        <div className="grid flex-1 grid-cols-1 gap-4 lg:grid-cols-12">
          <div className="flex flex-col gap-2 overflow-y-auto lg:col-span-7">
            {loading && <Spinner label="Loading orders" />}
            {error && <Banner icon="error">{error}</Banner>}
            {actionError && <Banner icon="error" onDismiss={() => setActionError(null)}>{actionError}</Banner>}
            {!loading && filtered.length === 0 && <EmptyState icon="receipt_long" title="Nothing in this tab" />}

            {filtered.map((order) => (
              <button
                key={order.number}
                type="button"
                onClick={() => setSelected(order.number)}
                className={`flex items-center gap-3 rounded-2xl p-3 text-left transition-all ${
                  order.number === selected ? 'bg-white shadow-tile ring-1 ring-brand/30' : 'bg-white/60 hover:bg-white'
                }`}
              >
                <div className="min-w-0 flex-1">
                  <div className="flex items-center gap-2">
                    <span className="text-[14px] font-semibold text-on-surface">{order.number}</span>
                    <StatusPill status={order.status} />
                    <PickBadge pick={order.pick} />
                  </div>
                  <div className="mt-0.5 truncate text-[13px] text-on-surface-variant">{order.customer.name}</div>
                  <div className="text-xs text-outline">
                    {relativeTime(order.createdAt)} • {order.itemCount} item{order.itemCount === 1 ? '' : 's'}
                  </div>
                </div>
                <span className="tnum text-[15px] font-bold text-on-surface">{formatMoney(order.money.total)}</span>
                <Icon name="chevron_right" className="text-[20px] text-outline" />
              </button>
            ))}
          </div>

          <div className="flex flex-col gap-3 overflow-y-auto rounded-2xl bg-white p-5 shadow-tile lg:col-span-5">
            {!current && !loading && <EmptyState icon="receipt_long" title="Select an order" />}

            {current && (
              <>
                <div className="flex items-start justify-between">
                  <div>
                    <h2 className="font-serif text-[22px] leading-tight text-on-surface">{current.number}</h2>
                    <p className="text-[12px] text-outline">
                      {current.status} • {dayAndTime(current.createdAt)}
                    </p>
                  </div>
                  <span className="flex items-center gap-2">
                    <PickBadge pick={current.pick} />
                    <StatusPill status={current.status} />
                  </span>
                </div>

                <div className="rounded-xl bg-surface-container-low p-3">
                  <div className="flex items-center gap-1.5 text-xs font-semibold text-outline">
                    <Icon name="badge" className="text-[14px]" />
                    Client reference
                  </div>
                  <div className="mt-1 text-[14px] font-medium text-on-surface">{current.customer.name}</div>
                  <div className="text-[12px] text-outline">
                    {current.customer.group}
                    {current.customer.tradeDiscountPercent > 0
                      ? ` • ${current.customer.tradeDiscountPercent}% trade tier`
                      : ''}
                  </div>
                </div>

                {detail.loading && <Spinner label="Loading fixtures" />}
                {detail.data && detail.data.lines.length > 0 && (
                  <div className="flex flex-col gap-1.5">
                    <span className="text-xs font-semibold text-outline">
                      Configured fixtures ({detail.data.lines.length})
                    </span>
                    {detail.data.lines.map((line) => (
                      <div key={line.id} className="flex items-center gap-2 rounded-lg bg-surface-container-low p-2">
                        <div className="h-9 w-9 flex-shrink-0 overflow-hidden rounded-md bg-surface-container">
                          <img src={assetUrl(line.imageUrl)} alt={line.name} className="h-full w-full object-cover" />
                        </div>
                        <div className="min-w-0 flex-1">
                          <div className="truncate text-[12px] font-medium text-on-surface">{line.name}</div>
                          <div className="truncate text-xs text-outline">
                            Qty {line.quantity} • {line.details}
                          </div>
                        </div>
                        <span className="tnum text-[12px] font-semibold text-on-surface">{formatMoney(line.lineTotal)}</span>
                      </div>
                    ))}
                  </div>
                )}

                <div className="flex flex-col gap-1 rounded-xl bg-surface-container-low p-3 text-[13px]">
                  <div className="flex justify-between text-on-surface-variant">
                    <span>Subtotal</span>
                    <span className="tnum">{formatMoney(current.money.subtotal)}</span>
                  </div>
                  {current.money.discount > 0 && (
                    <div className="flex justify-between text-brand">
                      <span>Trade discount</span>
                      <span className="tnum">-{formatMoney(current.money.discount)}</span>
                    </div>
                  )}
                  <div className="flex justify-between text-outline">
                    <span>{taxCaption(settings, current.money.taxIncluded)}</span>
                    <span className="tnum">{formatMoney(current.money.tax)}</span>
                  </div>
                  <div className="mt-1 flex items-baseline justify-between border-t border-surface-container-highest pt-1.5">
                    <span className="font-medium text-on-surface">Total payable</span>
                    <span className="tnum text-[16px] font-bold text-on-surface">{formatMoney(current.money.total)}</span>
                  </div>

                  {(detail.data?.paid ?? 0) > 0 && (
                    <>
                      <div className="flex justify-between text-on-surface-variant">
                        <span>Taken at counter</span>
                        <span className="tnum">{formatMoney(detail.data?.paid ?? 0)}</span>
                      </div>
                      <div className="flex justify-between font-medium text-on-surface">
                        <span>Balance</span>
                        <span className={`tnum ${(detail.data?.balance ?? 0) === 0 ? 'text-brand' : ''}`}>
                          {formatMoney(detail.data?.balance ?? 0)}
                        </span>
                      </div>
                    </>
                  )}
                </div>

                {EDITABLE.includes(current.status) && (
                  <button
                    type="button"
                    disabled={busy}
                    onClick={() => void resume(current.number)}
                    className="flex h-[52px] items-center justify-center gap-2 rounded-xl bg-brand text-[14px] font-semibold text-white shadow-action hover:bg-brand-dark disabled:opacity-60"
                  >
                    Continue order
                    <Icon name="arrow_forward" className="text-[18px]" />
                  </button>
                )}

                <div className="grid grid-cols-3 gap-2">
                  <button
                    type="button"
                    // A paid order prints its sales invoice; anything else the A4 summary.
                    onClick={() => navigate(current.status === 'Completed' ? `/invoice/${encodeURIComponent(current.number)}` : `/orders/${encodeURIComponent(current.number)}/quote`)}
                    className="flex h-11 items-center justify-center gap-1 rounded-lg bg-surface-container text-[12px] font-medium text-on-surface hover:bg-surface-container-high"
                  >
                    <Icon name="print" className="text-[16px] text-outline" />
                    Print
                  </button>
                  <button
                    type="button"
                    disabled={working}
                    onClick={() => void act(async () => {
                      const copy = await api.duplicateOrder(current.number);
                      setSelected(copy.summary.number);
                    })}
                    className="flex h-11 items-center justify-center gap-1 rounded-lg bg-surface-container text-[12px] font-medium text-on-surface hover:bg-surface-container-high disabled:opacity-50"
                  >
                    <Icon name="content_copy" className="text-[16px] text-outline" />
                    Duplicate
                  </button>
                  <button
                    type="button"
                    disabled={working || !EDITABLE.includes(current.status)}
                    onClick={() => void act(async () => {
                      await api.cancelOrder(current.number);
                    })}
                    className="flex h-11 items-center justify-center gap-1 rounded-lg bg-error-container/50 text-[12px] font-medium text-error hover:bg-error-container disabled:opacity-40"
                  >
                    <Icon name="cancel" className="text-[16px]" />
                    Cancel
                  </button>
                </div>
              </>
            )}
          </div>
        </div>
      </main>
    </div>
  );
}

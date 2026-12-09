import { useEffect } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api';
import { useAsync, useOrderEvents } from '../hooks';
import { formatMoney } from '../format';
import { AppHeader } from '../components/AppHeader';
import { Icon, Banner, Spinner, EmptyState } from '../components/ui';
import type { OrderSummary } from '../types';

const DAY_MS = 24 * 60 * 60_000;

function expiresIn(validUntil: string | null): string {
  if (!validUntil) return 'No expiry set';
  const days = Math.ceil((new Date(validUntil).getTime() - Date.now()) / DAY_MS);
  if (days < 0) return 'Expired';
  return `expires in ${days} day${days === 1 ? '' : 's'}`;
}

/** The associate's home after sign-in: today's sales and what still needs them. */
export function MyDay() {
  const day = useAsync(() => api.myDay(), 'my-day');
  const { refresh } = day;

  // A cashier taking payment on one of my orders moves "Paid today" without a reload.
  useOrderEvents(() => void refresh());

  useEffect(() => {
    const onVisible = () => {
      if (document.visibilityState === 'visible') void refresh();
    };
    document.addEventListener('visibilitychange', onVisible);
    return () => document.removeEventListener('visibilitychange', onVisible);
  }, [refresh]);

  const data = day.data;

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />

      <main className="mx-auto w-full max-w-[1280px] flex flex-1 flex-col gap-5 px-6 py-5">
        <h1 className="font-serif text-[24px] text-on-surface">My day</h1>

        {day.loading && !data && <Spinner label="Loading your day" />}
        {day.error && <Banner icon="error">{day.error}</Banner>}

        {data && (
          <>
            <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
              <Tile
                icon="payments"
                label="Paid today"
                value={formatMoney(data.paidToday.amount)}
                hint={`${data.paidToday.count} order${data.paidToday.count === 1 ? '' : 's'}`}
              />
              <Tile
                icon="calendar_month"
                label="Month to date"
                value={formatMoney(data.monthToDate.amount)}
                hint={`${data.monthToDate.count} order${data.monthToDate.count === 1 ? '' : 's'}`}
              />
              <Tile icon="point_of_sale" label="At the counter" value={String(data.atCounter.length)} />
              <Link to="/wishlists" className="contents">
                <Tile icon="favorite" label="Unclaimed wishlists" value={String(data.unclaimedWishlists)} />
              </Link>
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <OrderList
                title="At the counter"
                orders={data.atCounter}
                empty="Nothing waiting at the counter."
                note={() => 'Waiting for payment'}
              />
              <OrderList
                title="Open quotes"
                orders={data.openQuotes}
                empty="No open quotes."
                note={(order) => expiresIn(order.validUntil)}
              />
            </div>
          </>
        )}
      </main>
    </div>
  );
}

function Tile({ icon, label, value, hint }: { icon: string; label: string; value: string; hint?: string }) {
  return (
    <div className="rounded-2xl bg-white p-5 shadow-tile">
      <Icon name={icon} className="text-[22px] text-brand" />
      <div className="tnum mt-2 text-[24px] font-bold text-on-surface">{value}</div>
      <div className="text-[13px] text-on-surface-variant">{label}</div>
      {hint && <div className="tnum text-[12px] text-outline">{hint}</div>}
    </div>
  );
}

function OrderList({
  title,
  orders,
  empty,
  note,
}: {
  title: string;
  orders: OrderSummary[];
  empty: string;
  note: (order: OrderSummary) => string;
}) {
  return (
    <section className="flex flex-col gap-2 rounded-2xl bg-white p-5 shadow-tile">
      <h2 className="text-[12px] font-semibold text-outline">{title}</h2>
      {orders.length === 0 ? (
        <EmptyState icon="inbox" title={empty} />
      ) : (
        <ul className="space-y-2">
          {orders.map((order) => (
            <li key={order.number}>
              <Link
                to={`/orders/${encodeURIComponent(order.number)}`}
                className="flex min-h-12 items-center gap-3 rounded-xl bg-surface-container-low p-3 hover:bg-surface-container"
              >
                <div className="min-w-0 flex-1">
                  <div className="text-[14px] font-semibold text-on-surface">
                    {order.number} • <span className="font-normal">{order.customer.name}</span>
                  </div>
                  <div className="text-[12px] text-outline">{note(order)}</div>
                </div>
                <span className="tnum text-[14px] font-semibold text-on-surface">{formatMoney(order.money.total)}</span>
                <Icon name="chevron_right" className="text-[20px] text-outline" />
              </Link>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

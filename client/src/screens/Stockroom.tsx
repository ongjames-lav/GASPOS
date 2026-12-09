import { useCallback, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync, useStockroomFeed } from '../hooks';
import { relativeTime } from '../format';
import { chime } from '../chime';
import { AppHeader } from '../components/AppHeader';
import { Banner, EmptyState, Icon, Spinner } from '../components/ui';
import type { StockroomLine, StockroomOrder } from '../types';

const SOUND_KEY = 'pos.stockroom-sound';

function soundOn(): boolean {
  try {
    return localStorage.getItem(SOUND_KEY) !== '0';
  } catch {
    return true;
  }
}

/**
 * The stockman's list: every order to prepare, its items and where each one sits, with a Picked button per item.
 * An order is here from the moment it is sent or rung up, paid or not. It leaves when everything that can be picked is.
 */
export function Stockroom() {
  const orders = useAsync<StockroomOrder[]>(() => api.stockroomOrders(), 'stockroom');
  const [error, setError] = useState<string | null>(null);
  const [sound, setSound] = useState(soundOn);
  const seen = useRef<Set<string> | null>(null);

  const { reload } = orders;
  useStockroomFeed(reload);

  // A chime for an order that was not on the list before; the first load is the page opening, not news.
  useEffect(() => {
    if (!orders.data) return;
    const numbers = new Set(orders.data.map((o) => o.number));
    if (seen.current && sound && orders.data.some((o) => !seen.current!.has(o.number))) chime();
    seen.current = numbers;
  }, [orders.data, sound]);

  const toggleSound = () => {
    const next = !sound;
    setSound(next);
    try {
      localStorage.setItem(SOUND_KEY, next ? '1' : '0');
    } catch {
      // The choice then lasts until the page is closed.
    }
    if (next) chime();
  };

  const pick = useCallback(
    async (order: StockroomOrder, line: StockroomLine) => {
      setError(null);
      try {
        await api.pickLine(order.number, line.id);
        reload();
      } catch (caught) {
        setError(errorMessage(caught));
      }
    },
    [reload],
  );

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto flex w-full max-w-[1280px] flex-1 flex-col gap-4 px-6 py-5">
        <div className="flex items-center justify-between gap-3">
          <div>
            <h1 className="font-serif text-[24px] text-on-surface">Stock room</h1>
            <p className="text-[13px] text-outline">
              {orders.data ? `${orders.data.length} order${orders.data.length === 1 ? '' : 's'} to prepare` : 'Loading'}
            </p>
          </div>
          <button
            type="button"
            onClick={toggleSound}
            aria-label={sound ? 'Turn the new-order sound off' : 'Turn the new-order sound on'}
            className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm"
          >
            <Icon name={sound ? 'volume_up' : 'volume_off'} className="text-[20px]" />
            {sound ? 'Sound on' : 'Sound off'}
          </button>
        </div>

        {(error || orders.error) && <Banner icon="error">{error ?? orders.error}</Banner>}
        {orders.loading && !orders.data && <Spinner label="Loading the orders" />}
        {orders.data?.length === 0 && <EmptyState icon="warehouse" title="Nothing to prepare" hint="New orders appear here by themselves." />}

        <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
          {orders.data?.map((order) => (
            <OrderCard key={order.number} order={order} onPick={(line) => void pick(order, line)} />
          ))}
        </div>
      </main>
    </div>
  );
}

function OrderCard({ order, onPick }: { order: StockroomOrder; onPick: (line: StockroomLine) => void }) {
  return (
    <article className="flex flex-col gap-3 rounded-[18px] bg-white p-5 shadow-tile">
      <header className="flex items-start justify-between gap-3">
        <div>
          <div className="font-serif text-[30px] leading-none text-on-surface">{order.number}</div>
          <div className="mt-1.5 text-[13px] text-on-surface-variant">
            {order.customer} • sent {relativeTime(order.sentAt)}
          </div>
        </div>
        <span className={`rounded-full px-3 py-1 text-[12px] font-medium ${order.paid ? 'bg-brand-tint text-brand' : 'bg-surface-container text-on-surface-variant'}`}>
          {order.paid ? 'Paid' : order.partPaid ? 'Part paid' : 'Not paid yet'}
        </span>
      </header>

      <div className="flex flex-col divide-y divide-outline-variant/30">
        {order.lines.map((line) => (
          <LineRow key={line.id} line={line} onPick={() => onPick(line)} />
        ))}
      </div>
    </article>
  );
}

function LineRow({ line, onPick }: { line: StockroomLine; onPick: () => void }) {
  const toPick = line.quantity - line.waiting - line.picked;

  return (
    <div className="flex items-center gap-3 py-3 sm:gap-4">
      <div className="min-w-0 flex-1">
        <div className="truncate text-[15px] font-medium text-on-surface">{line.name}</div>
        {line.details && <div className="truncate text-[12px] text-outline">{line.details}</div>}
        <div className="mt-1.5 flex items-center gap-1.5 text-[14px] font-semibold text-brand">
          <Icon name="location_on" className="text-[18px]" />
          <span className="truncate">
            {line.location || 'No shelf record'}
            {line.zone && <span className="font-normal text-on-surface-variant"> • {line.zone}</span>}
          </span>
          {line.zoneId !== null && (
            <Link
              to={`/stockroom/3d?zone=${line.zoneId}${line.pinX !== null && line.pinY !== null ? `&x=${line.pinX}&y=${line.pinY}` : ''}`}
              aria-label="Show in 3D"
              title="Show in 3D"
              className="flex h-8 w-8 flex-shrink-0 items-center justify-center rounded-lg text-on-surface-variant hover:bg-surface-container"
            >
              <Icon name="view_in_ar" className="text-[18px]" />
            </Link>
          )}
        </div>
      </div>

      <div className="tnum w-12 flex-shrink-0 text-center text-[20px] font-bold text-on-surface sm:w-14 sm:text-[22px]">× {line.quantity}</div>

      <div className="flex w-[104px] flex-shrink-0 justify-end sm:w-[132px]">
        {toPick > 0 ? (
          <button
            type="button"
            onClick={onPick}
            className="h-12 w-full rounded-xl bg-brand text-[15px] font-semibold text-white hover:bg-brand-hover active:scale-[0.98]"
          >
            Picked{line.picked > 0 || line.waiting > 0 ? ` ${toPick}` : ''}
          </button>
        ) : line.waiting > 0 ? (
          <span className="text-right text-[12px] font-medium text-outline">Waiting for stock ({line.waiting})</span>
        ) : (
          <span className="flex items-center gap-1 text-[14px] font-medium text-brand">
            <Icon name="check_circle" className="text-[20px]" filled />
            Picked
          </span>
        )}
      </div>
    </div>
  );
}

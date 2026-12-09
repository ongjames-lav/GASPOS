import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { apiUrl } from '../paths';
import { chime } from '../chime';
import { useAuth } from '../state/auth';
import { useSettings } from '../state/settings';
import { Icon } from './ui';

/**
 * Tells the counter and the associate who owns an order when the stock room has picked all of it: a card with a chime.
 * Only while the Stock room module is on. The counter hears of every order at the branch, the associate of their own.
 */
export function ReadyNotifier() {
  const { settings } = useSettings();
  const { can } = useAuth();
  const navigate = useNavigate();
  const [ready, setReady] = useState<string[]>([]);
  const recent = useRef(new Map<string, number>());
  const counter = can('counter.use');

  useEffect(() => {
    if (!settings.stockroomEnabled) return;
    const onReady = (event: Event) => {
      const number = (event as MessageEvent<string>).data;
      // A cashier who also owns the order hears it on both streams.
      const last = recent.current.get(number) ?? 0;
      if (Date.now() - last < 5000) return;
      recent.current.set(number, Date.now());
      setReady((current) => [...current.filter((n) => n !== number), number]);
      chime();
      window.setTimeout(() => setReady((current) => current.filter((n) => n !== number)), 15000);
    };
    const streams = ['api/orders/stream', ...(counter ? ['api/pos/stream'] : [])].map((path) => {
      const stream = new EventSource(apiUrl(path), { withCredentials: true });
      stream.addEventListener('ready', onReady);
      return stream;
    });
    return () => streams.forEach((stream) => stream.close());
  }, [settings.stockroomEnabled, counter]);

  if (ready.length === 0) return null;
  return (
    <div className="fixed bottom-4 right-4 z-50 flex flex-col gap-2 print:hidden" role="status">
      {ready.map((number) => (
        <div key={number} className="flex w-[320px] items-center gap-3 rounded-2xl bg-brand p-3 pl-4 text-white shadow-tile">
          <Icon name="check_circle" filled className="text-[24px]" />
          <button
            type="button"
            onClick={() => {
              setReady((current) => current.filter((n) => n !== number));
              navigate(can('orders.view') ? `/orders/${number}` : '/register');
            }}
            className="min-w-0 flex-1 text-left"
          >
            <span className="block text-[15px] font-semibold">{number} is ready</span>
            <span className="block text-[12px] opacity-90">The stock room picked every item.</span>
          </button>
          <button type="button" onClick={() => setReady((current) => current.filter((n) => n !== number))} aria-label="Dismiss" className="flex h-11 w-11 items-center justify-center rounded-full hover:bg-white/15">
            <Icon name="close" className="text-[18px]" />
          </button>
        </div>
      ))}
    </div>
  );
}

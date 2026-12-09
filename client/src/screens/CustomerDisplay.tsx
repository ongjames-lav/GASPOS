import { useEffect, useState } from 'react';
import { api } from '../api';
import { apiUrl } from '../paths';
import { formatMoney } from '../format';
import { AmbientImages, SceneDots, useAmbientScene } from '../components/AmbientCarousel';
import { Icon } from '../components/ui';
import type { OrderDetail } from '../types';
import { useSettings, taxCaption } from '../state/settings';

const TILL_STREAM = apiUrl('api/pos/stream');

/**
 * The counter's second monitor, facing the customer: half branding, half whatever ticket the
 * cashier currently has open for tender. Read-only by construction — no input anywhere on this
 * screen. A second browser window on the cashier's own session, not a paired device: see
 * docs/superpowers/specs/2026-10-26-till-audit-trail-design.md.
 */
export function CustomerDisplay() {
  const { settings } = useSettings();
  const scene = useAmbientScene();
  const [order, setOrder] = useState<OrderDetail | null>(null);

  useEffect(() => {
    let stream: EventSource | null = null;

    const showOrder = async (number: string) => {
      if (!number) {
        setOrder(null);
        return;
      }
      try {
        setOrder(await api.order(number));
      } catch {
        setOrder(null);
      }
    };

    const connect = () => {
      stream?.close();
      stream = new EventSource(TILL_STREAM, { withCredentials: true });
      stream.addEventListener('till-selection', (event) => void showOrder((event as MessageEvent).data));
    };

    connect();

    const onWake = () => {
      if (document.visibilityState === 'visible' && stream?.readyState === EventSource.CLOSED) connect();
    };
    document.addEventListener('visibilitychange', onWake);

    return () => {
      stream?.close();
      document.removeEventListener('visibilitychange', onWake);
    };
  }, []);

  return (
    <div className="grid h-full w-full grid-cols-2 bg-surface pos-short:h-dvh">
      <div className="relative h-full w-full overflow-hidden bg-[#121212] text-white">
        <AmbientImages scene={scene} />
        <div className="absolute inset-x-0 bottom-10 z-10 flex flex-col items-center gap-4">
          <h1 className="font-serif text-4xl tracking-tight text-white drop-shadow-md">{settings.businessName}</h1>
          <SceneDots scene={scene} />
        </div>
      </div>

      <div className="flex h-full flex-col overflow-y-auto bg-surface p-8 pos-short:min-h-0">
        {!order && (
          <div className="flex flex-1 flex-col items-center justify-center text-center">
            <Icon name="storefront" className="text-[40px] text-outline" />
            <h2 className="mt-3 font-serif text-[26px] text-on-surface">Welcome to {settings.businessName}</h2>
            <p className="mt-1 text-[14px] text-outline">Your fixtures will appear here.</p>
          </div>
        )}

        {order && (
          <div className="flex flex-1 flex-col gap-5">
            <div>
              <h2 className="font-serif text-[22px] text-on-surface">{order.summary.number}</h2>
              <p className="text-[13px] text-outline">{order.summary.customer.name}</p>
            </div>

            <div className="flex flex-1 flex-col gap-3 overflow-y-auto">
              {order.lines.map((line) => (
                <div key={line.id} className="flex items-center justify-between gap-3 text-[14px]">
                  <div className="min-w-0">
                    <div className="truncate font-medium text-on-surface">{line.name}</div>
                    <div className="text-[12px] text-outline">Qty {line.quantity}</div>
                  </div>
                  <div className="tnum flex-shrink-0 font-semibold text-on-surface">{formatMoney(line.lineTotal)}</div>
                </div>
              ))}
            </div>

            <div className="flex flex-col gap-1.5 rounded-2xl bg-surface-container-low p-4 text-[14px]">
              <Row label="Subtotal" value={formatMoney(order.summary.money.subtotal)} />
              <Row label={taxCaption(settings, order.summary.money.taxIncluded)} value={formatMoney(order.summary.money.tax)} />
              <div className="my-1 h-px bg-outline-variant/30" />
              <Row label="Total" value={formatMoney(order.summary.money.total)} strong />
              <Row label="Paid" value={formatMoney(order.paid)} />
              {order.balance > 0 ? (
                <Row label="Balance due" value={formatMoney(order.balance)} strong accent />
              ) : (
                <Row label="Change due" value={formatMoney(Math.max(0, order.paid - order.summary.money.total))} strong accent />
              )}
            </div>
          </div>
        )}
      </div>
    </div>
  );
}

function Row({
  label,
  value,
  strong = false,
  accent = false,
}: {
  label: string;
  value: string;
  strong?: boolean;
  accent?: boolean;
}) {
  return (
    <div className="flex items-center justify-between">
      <span className="text-on-surface-variant">{label}</span>
      <span className={`tnum ${strong ? 'text-[16px] font-bold' : ''} ${accent ? 'text-brand' : 'text-on-surface'}`}>
        {value}
      </span>
    </div>
  );
}

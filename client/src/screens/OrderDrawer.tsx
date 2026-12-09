import { assetUrl } from '../paths';
import { useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { formatMoney, formatMoneyShort } from '../format';
import { lineKey, useOrder } from '../state/order';
import { Overlay } from '../components/Overlay';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { Icon, Banner, Segmented, QuantityStepper, Spinner, EmptyState, StatusPill } from '../components/ui';
import type { Fulfillment, OrderLine } from '../types';
import { useSettings, taxCaption } from '../state/settings';

export function OrderDrawer() {
  const { settings } = useSettings();
  const navigate = useNavigate();
  const {
    order,
    busy,
    error,
    changeQuantity,
    removeLine,
    attachCustomer,
    setFulfillment,
    send,
    hold,
    saveQuote,
    dismissError,
  } = useOrder();

  // A claimed wishlist arrives here with how many of its lines the catalogue no longer has.
  const location = useLocation();
  const [skipped, setSkipped] = useState(() => (location.state as { skipped?: number } | null)?.skipped ?? 0);
  const [pendingRemove, setPendingRemove] = useState<OrderLine | null>(null);

  const [pickerOpen, setPickerOpen] = useState(false);
  const [sending, setSending] = useState(false);

  const close = () => navigate('/catalog');

  const handleSend = async () => {
    if (!order) return;

    setSending(true);
    const sent = await send();
    setSending(false);

    if (sent) navigate(`/order/sent/${sent.summary.number}`);
  };

  const money = order?.summary.money;
  const customer = order?.summary.customer;

  return (
    <div className="min-h-full bg-surface">
      <div className="fixed inset-0 bg-on-surface/40 backdrop-blur-sm" onClick={close} aria-hidden="true" />

      <aside
        role="dialog"
        aria-modal="true"
        aria-label="Current order"
        className="animate-drawer-in fixed top-0 right-0 z-10 flex h-full w-full max-w-[510px] flex-col overflow-hidden rounded-l-[32px] bg-white shadow-2xl"
      >
        <div className="flex flex-shrink-0 flex-col gap-3 border-b border-surface-container px-7 pt-5 pb-4">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2">
              <span className="font-serif text-[26px] font-semibold tracking-tight text-on-surface">
                Current order
              </span>
              {order && <StatusPill status={order.summary.status} />}
            </div>

            <button
              type="button"
              onClick={close}
              aria-label="Close order drawer"
              className="flex h-[52px] w-[52px] items-center justify-center rounded-xl bg-surface-container-low text-on-surface-variant transition-colors hover:bg-surface-container hover:text-on-surface active:scale-95"
            >
              <Icon name="close" className="text-[24px]" />
            </button>
          </div>

          <div className="flex items-center justify-between rounded-2xl bg-surface-container-low p-2 pl-4 shadow-sm">
            <div className="flex min-w-0 flex-col">
              <div className="flex items-center gap-1.5">
                <Icon name="storefront" className="text-[18px] text-brand" />
                <span className="truncate text-[14px] font-semibold text-on-surface">
                  {customer?.name ?? 'Walk-in customer'}
                </span>
              </div>
              <span className="text-[12px] text-outline">
                {order ? `Order ${order.summary.number} • ${order.summary.lineCount} line item${order.summary.lineCount === 1 ? '' : 's'}` : 'No active order'}
                {customer && customer.tradeDiscountPercent > 0 ? ` • ${customer.tradeDiscountPercent}% trade` : ''}
              </span>
            </div>

            <button
              type="button"
              onClick={() => setPickerOpen(true)}
              disabled={!order}
              className="h-11 rounded-xl bg-white px-4 text-[14px] font-medium text-brand shadow-sm transition-all hover:bg-surface-container active:scale-95 disabled:opacity-50"
            >
              Change
            </button>
          </div>
        </div>

        <div className="flex flex-1 flex-col gap-5 overflow-y-auto px-7 py-4">
          {error && (
            <Banner icon="error" tone={error.includes('queued') ? 'warn' : 'error'} onDismiss={dismissError}>
              {error}
            </Banner>
          )}

          {skipped > 0 && (
            <Banner icon="info" tone="warn" onDismiss={() => setSkipped(0)}>
              {skipped} items from the list are no longer in the catalogue
            </Banner>
          )}

          {!order && (
            <EmptyState
              icon="shopping_bag"
              title="No fixtures yet"
              hint="Add a luminaire from the catalogue to start an order."
            />
          )}

          {order && order.lines.length === 0 && (
            <EmptyState
              icon="shopping_bag"
              title="This order is empty"
              hint="Add a luminaire from the catalogue, or close this and keep browsing."
            />
          )}

          {order && order.lines.length > 0 && (
            <div className="flex flex-col gap-3">
              <span className="text-[12px] font-semibold text-outline">
                Selected fixtures
              </span>

              {order.lines.map((line) => (
                <div
                  key={lineKey(line)}
                  className="flex items-center gap-3 rounded-2xl bg-surface-container-low p-3 shadow-[0_2px_12px_rgba(0,0,0,0.03)]"
                >
                  <div className="h-20 w-20 flex-shrink-0 overflow-hidden rounded-xl bg-surface-container-highest">
                    <img src={assetUrl(line.imageUrl)} alt={line.name} className="h-full w-full object-cover" />
                  </div>

                  <div className="flex h-full min-w-0 flex-1 flex-col justify-between py-0.5">
                    <div>
                      <div className="truncate font-serif text-[18px] leading-6 text-on-surface">{line.name}</div>
                      <div className="mt-0.5 truncate text-[12px] text-outline">{line.details}</div>
                      {line.backorder > 0 && <div className="mt-0.5 text-[12px] font-medium text-brand">{line.backorder} waiting for stock</div>}
                    </div>

                    <div className="mt-2 flex items-center justify-between gap-2">
                      <span className="tnum text-[18px] font-bold text-on-surface">{formatMoneyShort(line.lineTotal)}</span>

                      <div className="flex items-center gap-1">
                        <QuantityStepper
                          value={line.quantity}
                          onChange={(next) => void changeQuantity(lineKey(line), next)}
                          compact
                        />
                        <button
                          type="button"
                          onClick={() => setPendingRemove(line)}
                          aria-label={`Remove ${line.name}`}
                          className="flex h-9 w-9 items-center justify-center rounded-lg text-on-surface-variant transition-colors hover:bg-error-container hover:text-error"
                        >
                          <Icon name="delete" className="text-[18px]" />
                        </button>
                      </div>
                    </div>
                  </div>
                </div>
              ))}
            </div>
          )}

          {order && (
            <Segmented<Fulfillment>
              label="Fulfilment method"
              value={order.summary.fulfillment}
              onChange={(next) => void setFulfillment(next)}
              options={[
                { value: 'TakeHome', label: 'Take home', icon: 'package_2' },
                { value: 'Delivery', label: 'Delivery & installation', icon: 'local_shipping' },
              ]}
            />
          )}

          {money && (
            <div className="flex flex-col gap-1.5 rounded-2xl bg-surface-container-low p-4 shadow-sm">
              <div className="flex items-center justify-between">
                <span className="text-[16px] text-on-surface-variant">Subtotal</span>
                <span className="tnum text-[16px] text-on-surface">{formatMoney(money.subtotal)}</span>
              </div>

              {order.promotions.map((p) => (
                <div key={p.name} className="flex items-center justify-between">
                  <div className="flex items-center gap-1.5">
                    <Icon name="local_offer" className="text-[16px] text-brand" />
                    <span className="text-[16px] font-medium text-brand">{p.name}</span>
                  </div>
                  <span className="tnum text-[16px] font-semibold text-brand">-{formatMoney(p.saving)}</span>
                </div>
              ))}

              {money.discount - money.promoDiscount > 0 && (
                <div className="flex items-center justify-between">
                  <div className="flex items-center gap-1.5">
                    <Icon name="percent" className="text-[16px] text-brand" />
                    <span className="text-[16px] font-medium text-brand">
                      Trade discount ({customer?.tradeDiscountPercent ?? 0}%)
                    </span>
                  </div>
                  <span className="tnum text-[16px] font-semibold text-brand">-{formatMoney(money.discount - money.promoDiscount)}</span>
                </div>
              )}

              <div className="flex items-center justify-between">
                <span className="text-[12px] text-outline">{taxCaption(settings, money.taxIncluded)}</span>
                <span className="tnum text-[12px] text-outline">{formatMoney(money.tax)}</span>
              </div>

              <div className="my-1 h-px w-full bg-surface-container-highest" />

              <div className="flex items-baseline justify-between pt-1">
                <span className="font-serif text-[22px] text-on-surface">Total balance</span>
                <span className="tnum text-[24px] font-bold tracking-tight text-on-surface">{formatMoney(money.total)}</span>
              </div>
            </div>
          )}
        </div>

        <div className="flex flex-shrink-0 flex-col gap-3 border-t border-surface-container bg-white/95 px-7 py-4 shadow-[0_-8px_24px_rgba(0,0,0,0.04)]">
          <button
            type="button"
            onClick={() => void handleSend()}
            disabled={!order || order.lines.length === 0 || sending || busy}
            className="group flex h-16 w-full items-center justify-between rounded-2xl bg-brand px-7 text-white shadow-[0_12px_28px_rgba(15,107,58,0.22)] transition-all hover:bg-brand-dark active:scale-[0.99] disabled:opacity-50"
          >
            <div className="flex items-center gap-2.5">
              <Icon name={sending ? 'sync' : 'point_of_sale'} className={`text-[24px] ${sending ? 'animate-spin' : ''}`} />
              <span className="text-[18px] font-bold tracking-wide">Send to cashier</span>
            </div>
            <div className="flex items-center gap-2">
              <span className="tnum text-[18px] font-bold text-brand-ink">{money ? formatMoneyShort(money.total) : formatMoneyShort(0)}</span>
              <Icon name="arrow_forward" className="text-[22px] transition-transform group-hover:translate-x-1" />
            </div>
          </button>

          <div className={`grid gap-2 ${settings.quotesEnabled ? 'grid-cols-2' : 'grid-cols-1'}`}>
            {settings.quotesEnabled && (
            <button
              type="button"
              onClick={() => {
                if (!order) return;
                const number = order.summary.number;
                void saveQuote().then((saved) => saved && navigate(`/orders/${encodeURIComponent(number)}/quote`));
              }}
              disabled={!order || order.lines.length === 0 || busy}
              className="flex h-[52px] items-center justify-center gap-1.5 rounded-xl bg-surface-container text-[14px] font-medium text-on-surface transition-colors hover:bg-surface-container-high active:scale-95 disabled:opacity-50"
            >
              <Icon name="description" className="text-[20px] text-outline" />
              Save quote
            </button>
            )}
            <button
              type="button"
              onClick={() => void hold()}
              disabled={!order || order.lines.length === 0 || busy}
              className="flex h-[52px] items-center justify-center gap-1.5 rounded-xl bg-surface-container text-[14px] font-medium text-on-surface transition-colors hover:bg-surface-container-high active:scale-95 disabled:opacity-50"
            >
              <Icon name="pause_circle" className="text-[20px] text-outline" />
              Hold order
            </button>
          </div>
        </div>
      </aside>

      {pickerOpen && (
        <CustomerPicker
          onClose={() => setPickerOpen(false)}
          onPick={(id) => {
            void attachCustomer(id);
            setPickerOpen(false);
          }}
        />
      )}

      {pendingRemove && (
        <ConfirmDialog
          title="Remove fixture"
          message={`Remove ${pendingRemove.name} from this order?`}
          confirmLabel="Remove"
          tone="danger"
          onConfirm={() => {
            void removeLine(lineKey(pendingRemove));
            setPendingRemove(null);
          }}
          onCancel={() => setPendingRemove(null)}
        />
      )}
    </div>
  );
}

export function CustomerPicker({
  onClose,
  onPick,
}: {
  onClose: () => void;
  onPick: (customerId: number | null) => void;
}) {
  const [term, setTerm] = useState('');
  const { data, loading, error } = useAsync(() => api.customers(undefined, term), term);

  return (
    <Overlay onClose={onClose} className="items-center justify-center">
      <div className="flex h-[560px] max-h-[90dvh] w-[560px] max-w-[calc(100%-1.5rem)] flex-col overflow-hidden rounded-[20px] bg-white shadow-sheet">
        <div className="flex items-center justify-between border-b border-surface-container px-6 py-4">
          <h2 className="font-serif text-xl text-on-surface">Invoice customer</h2>
          <button type="button" onClick={onClose} aria-label="Close customer picker" className="text-outline">
            <Icon name="close" className="text-[22px]" />
          </button>
        </div>

        <div className="border-b border-surface-container px-6 py-3">
          <div className="flex h-12 items-center gap-2 rounded-xl bg-surface-container-low px-3">
            <Icon name="search" className="text-[20px] text-outline" />
            <input
              autoFocus
              value={term}
              onChange={(event) => setTerm(event.target.value)}
              placeholder="Name, mobile, company or TIN"
              aria-label="Search invoice customers"
              className="flex-1 border-0 bg-transparent text-[15px] outline-none placeholder:text-outline"
            />
          </div>
        </div>

        <div className="flex-1 overflow-y-auto p-2">
          <button
            type="button"
            onClick={() => onPick(null)}
            className="mb-1 flex w-full items-center gap-3 rounded-xl px-3 py-3 text-left transition-colors hover:bg-surface-container-low"
          >
            <span className="flex h-9 w-9 items-center justify-center rounded-full bg-surface-container">
              <Icon name="person_outline" className="text-[18px] text-outline" />
            </span>
            <span className="text-[14px] font-medium text-on-surface">Walk-in customer</span>
          </button>

          {loading && <Spinner label="Loading invoice customers" />}
          {error && <Banner icon="error">{error}</Banner>}

          {data?.map((customer) => (
            <button
              key={customer.id}
              type="button"
              onClick={() => onPick(customer.id)}
              className="flex w-full items-center gap-3 rounded-xl px-3 py-3 text-left transition-colors hover:bg-surface-container-low"
            >
              <span className="flex h-9 w-9 items-center justify-center rounded-full bg-brand-tint text-[12px] font-bold text-brand">
                {customer.name.slice(0, 2).toUpperCase()}
              </span>
              <span className="min-w-0 flex-1">
                <span className="block truncate text-[14px] font-medium text-on-surface">{customer.name}</span>
                <span className="block truncate text-[12px] text-outline">
                  {[customer.company, customer.mobile].filter(Boolean).join(' · ')}
                </span>
              </span>
            </button>
          ))}
        </div>
      </div>
    </Overlay>
  );
}

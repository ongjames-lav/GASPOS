import { useEffect, useMemo, useRef, useState } from 'react';
import type { FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { api, ApiError, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { formatMoney } from '../format';
import { randomId } from '../paths';
import { AppHeader } from '../components/AppHeader';
import { FuelRegister } from '../components/FuelRegister';
import { ProductCard } from '../components/ProductCard';
import { PaymentDialog } from '../components/PaymentDialog';
import { VariantDialog } from '../components/VariantDialog';
import { useAuth } from '../state/auth';
import { SpecialDiscountField } from '../components/SpecialDiscount';
import { Row } from '../components/TillDialogs';
import { Banner, Chip, EmptyState, Icon, QuantityStepper, Spinner } from '../components/ui';
import { CustomerPicker } from './OrderDrawer';
import { lineKey, useOrder } from '../state/order';
import { taxCaption, useSettings } from '../state/settings';
import type { ProductDetail, ProductSummary, TenderDetails, TenderMethod } from '../types';

/** Fuel and optional merchandise checkout for the station till. */
export function Register() {
  const { settings } = useSettings();
  const navigate = useNavigate();
  const { order, busy, error, addLine, changeQuantity, removeLine, attachCustomer, adopt, reset, dismissError } = useOrder();

  const everything = useAsync(() => api.products(), 'all-products');
  const [category, setCategory] = useState('All');
  const [term, setTerm] = useState('');
  const [code, setCode] = useState('');
  const [scanError, setScanError] = useState<string | null>(null);
  const [pickerOpen, setPickerOpen] = useState(false);
  const [paymentOpen, setPaymentOpen] = useState(false);
  const [paying, setPaying] = useState(false);
  const [payError, setPayError] = useState<string | null>(null);
  const [change, setChange] = useState(0);
  const [stockWarnings, setStockWarnings] = useState<string[]>([]);
  // Scans and taps wait their turn: each add rewrites the whole cart, so two at once would lose one.
  const [pending, setPending] = useState<({ code: string } | { id: number })[]>([]);
  const scanRef = useRef<HTMLInputElement>(null);
  const attemptRef = useRef(randomId());

  const categories = useMemo(() => {
    const counts = new Map<string, number>();
    for (const product of everything.data ?? []) counts.set(product.category, (counts.get(product.category) ?? 0) + 1);
    return ['All', ...[...counts.keys()].sort((a, b) => counts.get(b)! - counts.get(a)! || a.localeCompare(b)).slice(0, 8)];
  }, [everything.data]);

  const shown = useMemo(() => {
    const needle = term.trim().toLowerCase();
    return (everything.data ?? [])
      .filter((product) => category === 'All' || product.category === category)
      .filter((product) => !needle || product.name.toLowerCase().includes(needle) || product.sku.toLowerCase().includes(needle))
      .slice(0, 60);
  }, [everything.data, category, term]);

  // A sale that took money is finished at this screen; it can only be printed or closed.
  const completed = order?.summary.status === 'Completed';
  // An order sent from the floor can be paid or voided here, not edited.
  const sent = order?.summary.status === 'SentToCashier';
  const locked = completed || sent;
  const foreign = order && order.summary.status !== 'Draft' && !sent && !completed;
  const lines = order?.lines ?? [];

  const { can } = useAuth();
  // On a phone the products and the sale take turns on the screen (from lg both show).
  const [pane, setPane] = useState<'products' | 'sale'>('products');
  useEffect(() => {
    if (locked) setPane('sale');
  }, [locked]);

  const focusScan = () => window.setTimeout(() => scanRef.current?.focus(), 0);

  // Keyboard-wedge scanners type the code and press Enter.
  const scan = (event: FormEvent) => {
    event.preventDefault();
    const value = code.trim();
    if (!value) return;
    setCode('');
    setScanError(null);
    setPending((queue) => [...queue, { code: value }]);
  };

  const add = (id: number) => setPending((queue) => [...queue, { id }]);

  // A product with choices (size, colour...) asks for them first; one without goes straight onto the sale.
  const [choosing, setChoosing] = useState<ProductDetail | null>(null);
  const [choosingBusy, setChoosingBusy] = useState(false);
  const details = useRef(new Map<string, ProductDetail>());
  const tap = async (product: ProductSummary) => {
    try {
      let detail = details.current.get(product.sku);
      if (!detail) {
        detail = await api.product(product.sku);
        details.current.set(product.sku, detail);
      }
      if (detail.options.length > 0) setChoosing(detail);
      else add(product.id);
    } catch {
      add(product.id);
    }
  };

  // One add at a time, each against the cart the previous one returned.
  const working = useRef(false);
  useEffect(() => {
    if (busy || working.current || pending.length === 0) return;
    const [next] = pending;
    working.current = true;
    void (async () => {
      try {
        if ('id' in next) await addLine({ id: next.id }, {});
        else {
          const [match] = await api.productByCode(next.code);
          if (match) await addLine(match, {});
          else setScanError(`No shop product matches code ${next.code}.`);
        }
      } catch (caught) {
        setScanError(errorMessage(caught));
      } finally {
        working.current = false;
        setPending((queue) => queue.slice(1));
        focusScan();
      }
    })();
  }, [pending, busy, addLine]);

  // The customer display mirrors whatever the counter selects; re-selecting on every change
  // makes it re-read the sale (lines, customer, totals, payment). No sale = a blank display.
  const onDisplay = order ? `${order.summary.number}|${order.summary.status}|${order.summary.money.total}|${order.summary.itemCount}|${order.paid}|${order.summary.customer.id}` : '';
  useEffect(() => {
    const number = onDisplay.split('|')[0];
    void (number ? api.selectTicket(number) : api.deselectTicket()).catch(() => {});
  }, [onDisplay]);
  useEffect(() => () => void api.deselectTicket().catch(() => {}), []);

  // Whether a settled sale opens its invoice for printing by itself (Maintenance > Invoice).
  const invoiceSetup = useAsync(() => api.invoiceSetup(), 'invoice-setup');

  const tenders = useAsync(() => api.tenders(), 'tenders');

  const takePayment = async (method: TenderMethod, applied: number, tendered: number | undefined, details: TenderDetails = {}) => {
    if (!order) return;
    setPaying(true);
    setPayError(null);
    try {
      const paid = await api.payOrder(order.summary.number, { method, amount: applied, tendered, clientRef: attemptRef.current, ...details });
      attemptRef.current = randomId();
      adopt(paid.order);
      if (paid.balance === 0) {
        setChange(paid.change);
        setStockWarnings(paid.stockWarnings);
        setPaymentOpen(false);
        // The invoice page shows the change and any stock warning, since this screen is left behind.
        if (invoiceSetup.data?.template.autoPrint)
          navigate(`/invoice/${encodeURIComponent(order.summary.number)}`, { state: { stockWarnings: paid.stockWarnings } });
      }
    } catch (caught) {
      setPayError(errorMessage(caught));
      // A 409 can mean the promotions were re-priced: show the order's new total.
      if (caught instanceof ApiError && caught.status === 409) adopt(await api.order(order.summary.number).catch(() => order));
    } finally {
      setPaying(false);
    }
  };

  const newSale = () => {
    reset();
    setChange(0);
    setStockWarnings([]);
    setScanError(null);
    focusScan();
  };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />

      <main className="grid h-[calc(100dvh-64px)] grid-cols-1 grid-rows-[minmax(0,1fr)] gap-5 overflow-hidden px-4 pb-[84px] pt-4 sm:px-6 md:h-[calc(100dvh-72px)] lg:grid-cols-12 lg:py-6">
        <section className={`${pane === 'products' ? 'flex' : 'hidden'} min-h-0 flex-col gap-4 overflow-y-auto lg:col-span-7 lg:flex`}>
          <div className="flex shrink-0 flex-wrap items-center justify-between gap-2">
            <h1 className="text-balance font-serif text-[26px] leading-none text-on-surface">Fuel register</h1>
            {can('till.manage') && <Link to="/shifts" className="flex min-h-11 items-center gap-2 rounded-xl bg-white px-3 text-sm font-medium text-brand">
              <Icon name="payments" /> Till &amp; shifts
            </Link>}
          </div>
          <FuelRegister locked={locked || busy}
            selected={lines.flatMap((line) => line.fuelDeliveryId == null ? [] : [line.fuelDeliveryId])}
            onAdd={(delivery) => addLine({ id: delivery.productId }, {}, 1, delivery.id)} />
          {settings.merchandiseEnabled && <>
          <div className="flex flex-wrap gap-2">
            <form onSubmit={scan} className="flex min-w-0 flex-1">
              <label className="flex h-[52px] flex-1 items-center gap-2 rounded-xl bg-white px-3 shadow-sm ring-brand focus-within:ring-2">
                <Icon name="barcode_scanner" className="text-[22px] text-outline" />
                <input
                  ref={scanRef}
                  autoFocus
                  value={code}
                  onChange={(event) => setCode(event.target.value)}
                  placeholder="Scan or type a code"
                  aria-label="Scan or type a product code"
                  disabled={locked}
                  className="flex-1 border-0 bg-transparent text-[16px] outline-none placeholder:text-outline"
                />
              </label>
            </form>
            {/* A tapped card goes the same way as a scanned one: not a product, so it is looked up as a card. */}
            <input
              value={term}
              onChange={(event) => setTerm(event.target.value)}
              placeholder="Search"
              aria-label="Search products"
              className="h-12 w-full rounded-xl bg-white px-3 text-[15px] shadow-sm outline-none placeholder:text-outline sm:h-[52px] sm:w-[220px]"
            />
          </div>

          {scanError && <Banner icon="error">{scanError}</Banner>}

          <div className="flex gap-2 overflow-x-auto pb-1">
            {categories.map((entry) => (
              <Chip key={entry} active={entry === category} onClick={() => setCategory(entry)}>
                {entry}
              </Chip>
            ))}
          </div>

          <div className="grid min-h-0 flex-1 grid-cols-2 content-start gap-3 overflow-y-auto sm:grid-cols-3 xl:grid-cols-4">
            {everything.loading && <Spinner label="Loading products" />}
            {shown.map((product) => (
              <ProductCard
                key={product.id}
                product={product}
                onOpen={() => !locked && void tap(product)}
                onAdd={locked ? undefined : () => void tap(product)}
              />
            ))}
          </div>
          </>}
        </section>

        <aside className={`${pane === 'sale' ? 'flex' : 'hidden'} min-h-0 flex-col gap-5 rounded-[20px] bg-white p-5 shadow-tile sm:p-7 lg:col-span-5 lg:flex`}>
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h2 className="mr-auto text-balance font-serif text-xl">{order ? order.summary.number : 'Current sale'}</h2>
            {can('customers.use') && <button
              type="button"
              disabled={locked || foreign || busy}
              onClick={() => setPickerOpen(true)}
              className="flex h-10 items-center gap-1.5 rounded-lg px-2 text-[14px] text-on-surface-variant hover:bg-surface-container-low disabled:opacity-50"
            >
              <Icon name="person" className="text-[18px] text-outline" />
              {order?.summary.customer.id ? order.summary.customer.name : 'Invoice customer'}
            </button>}
          </div>

          {completed && stockWarnings.length > 0 && (
            <Banner icon="inventory_2" tone="warn">
              {stockWarnings.join(' ')}
            </Banner>
          )}
          {foreign && (
            <Banner icon="info">
              {order.summary.number} is {order.summary.status.toLowerCase()} and is not a counter sale.{' '}
              <button type="button" onClick={newSale} className="font-semibold underline">
                Start a new sale
              </button>
            </Banner>
          )}
          {(error || payError) && !paymentOpen && (
            <Banner icon="error" onDismiss={() => (dismissError(), setPayError(null))}>
              {error ?? payError}
            </Banner>
          )}

          <div className="flex min-h-0 flex-1 flex-col gap-2 overflow-y-auto">
            {lines.length === 0 && <EmptyState icon="shopping_basket" title="No items in this sale" hint="Add a completed fuel delivery to start." />}
            {lines.map((line) => (
              <div key={line.id} className="flex flex-wrap items-center gap-x-3 gap-y-1 border-b border-surface-container py-2">
                <div className="min-w-0 basis-full sm:flex-1 sm:basis-0">
                  <div className="break-words text-[14px] font-medium text-on-surface">{line.name}</div>
                  <div className="break-words text-[12px] text-outline">{line.details || line.sku}</div>
                  {line.backorder > 0 && <div className="text-[12px] font-medium text-brand">{line.backorder} waiting for stock</div>}
                </div>
                {line.fuelLiters != null ? (
                  <span className="tnum text-[13px] text-on-surface-variant">{line.fuelLiters.toFixed(3)} L</span>
                ) : locked ? (
                  <span className="tnum text-[13px] text-on-surface-variant">× {line.quantity}</span>
                ) : (
                  <QuantityStepper compact value={line.quantity} onChange={(next) => void changeQuantity(lineKey(line), next)} />
                )}
                <span className="tnum ml-auto min-w-[88px] whitespace-nowrap text-right text-[14px] font-semibold text-on-surface sm:ml-0">{formatMoney(line.lineTotal)}</span>
                {!locked && (
                  <button
                    type="button"
                    onClick={() => void removeLine(lineKey(line))}
                    aria-label={`Remove ${line.name}`}
                    className="flex h-10 w-10 items-center justify-center rounded-lg text-outline hover:bg-surface-container-low"
                  >
                    <Icon name="close" className="text-[18px]" />
                  </button>
                )}
              </div>
            ))}
          </div>

          {order && !completed && order.paid === 0 && !order.summary.drNumber && <SpecialDiscountField order={order} onChanged={adopt} />}

          {order && (
            <div className="flex flex-col gap-1 border-t border-surface-container pt-3">
              {order.summary.drNumber && <Row label="Delivery receipt" value={order.summary.drNumber} muted />}
              <Row label="Subtotal" value={formatMoney(order.summary.money.subtotal)} />
              {order.promotions.map((p) => (
                <Row key={p.name} label={p.name} value={`-${formatMoney(p.saving)}`} accent />
              ))}
              {order.special && order.special.discount > 0 ? (
                <>
                  {order.special.vatAdjustment > 0 && <Row label={`Less ${settings.taxLabel || 'tax'} (exempt)`} value={`-${formatMoney(order.special.vatAdjustment)}`} accent />}
                  <Row label={`${order.special.code} discount ${order.special.percent}%`} value={`-${formatMoney(order.special.discount)}`} accent />
                </>
              ) : (
                order.summary.money.discount - order.summary.money.promoDiscount > 0 && (
                  <Row label="Discount" value={`-${formatMoney(order.summary.money.discount - order.summary.money.promoDiscount)}`} accent />
                )
              )}
              {/* A delivery receipt carries no VAT: the line is for a sales invoice only. */}
              {!order.summary.drNumber && <Row label={taxCaption(settings, order.summary.money.taxIncluded)} value={formatMoney(order.summary.money.tax)} muted />}
              <Row label="Total" value={formatMoney(order.summary.money.total)} strong />
              {order.paid > 0 && !completed && <Row label="Balance due" value={formatMoney(order.balance)} strong accent />}
              {completed && change > 0 && <Row label="Change" value={formatMoney(change)} strong accent />}
            </div>
          )}

          {completed ? (
            <div className="grid grid-cols-2 gap-2">
              <button
                type="button"
                onClick={() => navigate(`/invoice/${encodeURIComponent(order.summary.number)}`)}
                className="flex h-[56px] items-center justify-center gap-2 rounded-xl border border-outline-variant text-[15px] font-semibold text-on-surface"
              >
                <Icon name="receipt_long" className="text-[20px]" />
                Print invoice
              </button>
              <button
                type="button"
                onClick={newSale}
                className="flex h-[56px] items-center justify-center gap-2 rounded-xl bg-brand text-[15px] font-semibold text-white"
              >
                New sale
              </button>
            </div>
          ) : (
            <div className="flex gap-2">
              <button
                type="button"
                disabled={!order || lines.length === 0 || busy || Boolean(foreign)}
                onClick={() => setPaymentOpen(true)}
                className="flex h-[60px] flex-1 items-center justify-center gap-2 rounded-xl bg-brand text-[17px] font-semibold text-white disabled:opacity-50"
              >
                {busy ? <Spinner /> : <Icon name="point_of_sale" className="text-[20px]" />}
                {`Take payment${order ? ` · ${formatMoney(order.balance)}` : ''}`}
              </button>
            </div>
          )}
        </aside>
      </main>

      {pickerOpen && (
        <CustomerPicker
          onClose={() => setPickerOpen(false)}
          onPick={(id) => {
            void attachCustomer(id);
            setPickerOpen(false);
          }}
        />
      )}

      <div className="fixed inset-x-0 bottom-0 z-30 border-t border-outline-variant/30 bg-white p-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] lg:hidden">
        {pane === 'products' ? (
          <button
            type="button"
            onClick={() => setPane('sale')}
            className="flex h-14 w-full items-center justify-between gap-3 rounded-xl bg-brand px-4 text-[16px] font-semibold text-white"
          >
            <span className="flex items-center gap-2">
              <Icon name="shopping_bag" className="text-[22px]" />
              Sale{order && order.summary.itemCount > 0 ? ` • ${order.summary.itemCount} item${order.summary.itemCount === 1 ? '' : 's'}` : ''}
            </span>
            <span className="tnum">{order ? formatMoney(order.balance) : ''}</span>
          </button>
        ) : (
          <button
            type="button"
            onClick={() => setPane('products')}
            className="flex h-14 w-full items-center justify-center gap-2 rounded-xl bg-surface-container-low text-[16px] font-semibold text-on-surface"
          >
            <Icon name="arrow_back" className="text-[22px]" />
            Fuel entry
          </button>
        )}
      </div>

      {choosing && (
        <VariantDialog
          product={choosing}
          busy={choosingBusy}
          error={error}
          onCancel={() => {
            setChoosing(null);
            dismissError();
          }}
          onAdd={(options) => {
            setChoosingBusy(true);
            void addLine(choosing, options)
              .then((added) => added && setChoosing(null))
              .finally(() => setChoosingBusy(false));
          }}
        />
      )}

      {paymentOpen && order && (
        <PaymentDialog
          order={order}
          busy={paying}
          error={payError}
          onCancel={() => setPaymentOpen(false)}
          onPay={(method, applied, tendered, details) => void takePayment(method, applied, tendered, details)}
          tenders={tenders.data ?? []}
        />
      )}
    </div>
  );
}

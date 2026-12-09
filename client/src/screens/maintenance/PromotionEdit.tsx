import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Card, Field, FormPage, fieldClass } from '../../components/FormPage';
import { ProductPicker } from '../../components/ProductPicker';
import { Banner, Segmented, Spinner } from '../../components/ui';
import { formatMoney } from '../../format';
import { useAuth } from '../../state/auth';
import type { Promotion, PromotionInput, PromotionItem, PromotionItemRole, PromotionKind } from '../../types';
import { KIND_LABELS } from './Promotions';

const saveClass = 'flex h-12 items-center gap-2 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50';
const DAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];

const today = () => new Date().toISOString().slice(0, 10);

function blank(): PromotionInput {
  return {
    name: '',
    kind: 'PriceOverride',
    startsOn: today(),
    endsOn: today(),
    days: 0,
    fromTime: null,
    toTime: null,
    branchId: null,
    code: null,
    limit: null,
    percent: 0,
    buyQty: 2,
    getQty: 1,
    bundlePrice: 0,
    minimumSpend: 0,
    isActive: true,
    items: [],
  };
}

/** One item row: the product shrinks to fit (a long name must not push the price off the card); only buy X get Y has a side. */
const ITEM_COLUMNS: Record<PromotionKind, string> = {
  PriceOverride: 'grid-cols-[minmax(0,1fr)_140px_auto]',
  PercentOff: 'grid-cols-[minmax(0,1fr)_auto]',
  BuyXGetY: 'grid-cols-[110px_minmax(0,1fr)_auto]',
  Bundle: 'grid-cols-[minmax(0,1fr)_140px_auto]',
  SpendGoal: '',
};

/** The role every new item gets for this kind of promotion. */
const ROLE_FOR: Record<PromotionKind, PromotionItemRole> = {
  PriceOverride: 'Target',
  PercentOff: 'Target',
  BuyXGetY: 'Buy',
  Bundle: 'BundlePart',
  SpendGoal: 'Target',
};

/** /maintenance/promotions/new or /maintenance/promotions/:id. */
export function PromotionEdit() {
  const { id } = useParams();
  const isNew = id === 'new';
  const list = useAsync(() => (isNew ? Promise.resolve([]) : api.promotions()), `promotion-edit-${id}`);
  const promotion = list.data?.find((p) => p.id === Number(id));

  if (!isNew && !promotion) {
    return (
      <FormPage title="Promotion" back="/maintenance/promotions" backLabel="promotions">
        {list.error ? (
          <Banner icon="error">{list.error}</Banner>
        ) : list.loading ? (
          <Spinner label="Loading promotion" />
        ) : (
          <Banner icon="info">No such promotion.</Banner>
        )}
      </FormPage>
    );
  }

  return <PromotionForm key={id} promotion={promotion} />;
}

function PromotionForm({ promotion }: { promotion?: Promotion }) {
  const navigate = useNavigate();
  const { branches } = useAuth();
  const products = useAsync(() => api.products(), 'promotion-products');
  const categories = useAsync(() => api.categories(), 'promotion-categories');
  const [form, setForm] = useState<PromotionInput>(promotion ?? blank());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const set = <K extends keyof PromotionInput>(key: K, value: PromotionInput[K]) => setForm((f) => ({ ...f, [key]: value }));
  const setItem = (index: number, patch: Partial<PromotionItem>) =>
    set(
      'items',
      form.items.map((item, i) => (i === index ? { ...item, ...patch } : item)),
    );
  const productPrice = (productId: number | null) => products.data?.find((p) => p.id === productId)?.price;

  /** A product's regular price and what one unit costs under this promotion, or null when that is not known yet. */
  const beforeAfter = (item: PromotionItem): { before: number; after: number; note?: string } | null => {
    const before = productPrice(item.productId);
    if (before == null) return null;
    const off = (percent: number) => Math.round(before * (100 - percent)) / 100;
    if (form.kind === 'PriceOverride') return item.price == null ? null : { before, after: item.price };
    if (form.kind === 'PercentOff') return { before, after: off(form.percent) };
    // Buy X get Y: the price changes only on the units they get (the "buy" side, when no "get" side is set).
    const getSide = form.items.some((i) => i.role === 'Get') ? 'Get' : 'Buy';
    if (form.kind === 'BuyXGetY' && item.role === getSide)
      return { before, after: off(form.percent), note: `on the ${form.getQty === 1 ? 'one' : form.getQty} they get` };
    return null;
  };
  const bundleParts = form.items.reduce((sum, i) => sum + (productPrice(i.productId) ?? 0) * i.quantity, 0);

  const changeKind = (kind: PromotionKind) =>
    // Items belong to one kind of deal; switching starts the list again.
    setForm((f) => ({
      ...f,
      kind,
      items: [],
      percent: kind === 'BuyXGetY' ? 100 : f.kind === 'BuyXGetY' ? 0 : f.percent,
    }));

  const addItem = () =>
    set('items', [
      ...form.items,
      {
        role: ROLE_FOR[form.kind],
        productId: null,
        category: null,
        price: null,
        quantity: 1,
      },
    ]);

  const byCategory = form.kind === 'PercentOff' || form.kind === 'BuyXGetY';
  const timed = form.fromTime !== null;

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const input = { ...form, code: form.code?.trim() || null };
      if (promotion) await api.updatePromotion(promotion.id, input);
      else await api.createPromotion(input);
      navigate('/maintenance/promotions');
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  const remove = async () => {
    if (!promotion) return;
    setBusy(true);
    try {
      await api.deletePromotion(promotion.id);
      navigate('/maintenance/promotions');
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  return (
    <FormPage
      title={promotion ? promotion.name : 'New promotion'}
      back="/maintenance/promotions"
      backLabel="promotions"
      actions={
        <div className="flex gap-2">
          {promotion && promotion.used === 0 && (
            <button type="button" disabled={busy} onClick={() => void remove()} className="h-12 rounded-xl px-4 text-[14px] font-medium text-error">
              Delete
            </button>
          )}
          <button
            type="button"
            disabled={
              busy ||
              form.name.trim() === '' ||
              (form.kind !== 'SpendGoal' && (form.items.length === 0 || form.items.some((i) => i.productId == null && !i.category)))
            }
            onClick={() => void save()}
            className={saveClass}
          >
            {promotion ? 'Save changes' : 'Create promotion'}
          </button>
        </div>
      }
    >
      {error && <Banner icon="error">{error}</Banner>}

      <Card>
        <Field label="Name" hint="Printed on the receipt.">
          <input value={form.name} onChange={(e) => set('name', e.target.value)} className={fieldClass} />
        </Field>
        <Segmented
          label="Kind"
          options={(Object.keys(KIND_LABELS) as PromotionKind[]).map((k) => ({
            value: k,
            label: KIND_LABELS[k],
          }))}
          value={form.kind}
          onChange={changeKind}
        />
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
          {form.kind === 'SpendGoal' && (
            <Field label="When the order reaches" hint="After the other promotions.">
              <input
                type="number"
                min={0}
                step="0.01"
                value={form.minimumSpend}
                onChange={(e) => set('minimumSpend', Number(e.target.value))}
                className={fieldClass}
              />
            </Field>
          )}
          {(form.kind === 'PercentOff' || form.kind === 'SpendGoal') && (
            <Field label="Percent off">
              <input type="number" min={0} max={100} value={form.percent} onChange={(e) => set('percent', Number(e.target.value))} className={fieldClass} />
            </Field>
          )}
          {form.kind === 'BuyXGetY' && (
            <>
              <Field label="Buy">
                <input type="number" min={1} value={form.buyQty} onChange={(e) => set('buyQty', Number(e.target.value))} className={fieldClass} />
              </Field>
              <Field label="Get">
                <input type="number" min={1} value={form.getQty} onChange={(e) => set('getQty', Number(e.target.value))} className={fieldClass} />
              </Field>
              <Field label="Percent off what they get" hint="100 = free.">
                <input type="number" min={1} max={100} value={form.percent} onChange={(e) => set('percent', Number(e.target.value))} className={fieldClass} />
              </Field>
            </>
          )}
          {form.kind === 'Bundle' && (
            <Field label="Bundle price">
              <input
                type="number"
                min={0}
                step="0.01"
                value={form.bundlePrice}
                onChange={(e) => set('bundlePrice', Number(e.target.value))}
                className={fieldClass}
              />
            </Field>
          )}
        </div>
      </Card>

      {form.kind !== 'SpendGoal' && (
        <Card>
          {products.error && <Banner icon="error">{products.error}</Banner>}
          {form.items.map((item, index) => (
            <div key={index} className={`grid items-end gap-3 ${ITEM_COLUMNS[form.kind]}`}>
              {form.kind === 'BuyXGetY' ? (
                <Field label="Side">
                  <select
                    value={item.role}
                    onChange={(e) =>
                      setItem(index, {
                        role: e.target.value as PromotionItemRole,
                      })
                    }
                    className={fieldClass}
                  >
                    <option value="Buy">Buy</option>
                    <option value="Get">Get</option>
                  </select>
                </Field>
              ) : null}
              <Field label={byCategory ? 'Product or category' : 'Product'}>
                <ProductPicker
                  value={item}
                  products={products.data ?? []}
                  categories={byCategory ? (categories.data ?? []).map((c) => c.name) : []}
                  onPick={(choice) => setItem(index, choice)}
                />
              </Field>
              {form.kind === 'PriceOverride' ? (
                <Field label="Promo price">
                  <input
                    type="number"
                    min={0}
                    step="0.01"
                    value={item.price ?? ''}
                    placeholder={productPrice(item.productId)?.toString()}
                    onChange={(e) =>
                      setItem(index, {
                        price: e.target.value === '' ? null : Number(e.target.value),
                      })
                    }
                    className={fieldClass}
                  />
                </Field>
              ) : form.kind === 'Bundle' ? (
                <Field label="Quantity">
                  <input
                    type="number"
                    min={1}
                    value={item.quantity}
                    onChange={(e) => setItem(index, { quantity: Number(e.target.value) })}
                    className={fieldClass}
                  />
                </Field>
              ) : null}
              <button
                type="button"
                onClick={() =>
                  set(
                    'items',
                    form.items.filter((_, i) => i !== index),
                  )
                }
                aria-label="Remove"
                className="h-11 rounded-xl px-3 text-[13px] font-medium text-error"
              >
                Remove
              </button>
              <PriceChange change={beforeAfter(item)} />
            </div>
          ))}
          {form.kind === 'Bundle' && bundleParts > 0 && (
            <PriceChange change={{ before: bundleParts, after: form.bundlePrice, note: 'bought separately, then as the bundle' }} />
          )}
          <button
            type="button"
            onClick={addItem}
            disabled={!products.data}
            className="h-11 self-start rounded-xl bg-surface-container-low px-4 text-[13px] font-medium text-on-surface"
          >
            Add {byCategory ? 'product or category' : 'product'}
          </button>
        </Card>
      )}

      <Card>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field label="Starts">
            <input type="date" value={form.startsOn} onChange={(e) => set('startsOn', e.target.value)} className={fieldClass} />
          </Field>
          <Field label="Ends" hint="Runs through the whole last day.">
            <input type="date" value={form.endsOn} onChange={(e) => set('endsOn', e.target.value)} className={fieldClass} />
          </Field>
        </div>
        <div className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          Days
          <div className="flex gap-2">
            {DAYS.map((day, i) => {
              const bit = 1 << i;
              const on = form.days === 0 || (form.days & bit) !== 0;
              return (
                <button
                  key={day}
                  type="button"
                  aria-pressed={on}
                  onClick={() => {
                    const next = (form.days === 0 ? 127 : form.days) ^ bit;
                    set('days', next === 127 ? 0 : next);
                  }}
                  className={`h-11 w-14 rounded-xl text-[13px] font-medium ${on ? 'bg-brand text-white' : 'bg-surface-container-low text-on-surface-variant'}`}
                >
                  {day}
                </button>
              );
            })}
          </div>
        </div>
        <label className="flex items-center gap-2 text-[14px] text-on-surface">
          <input
            type="checkbox"
            checked={timed}
            onChange={(e) =>
              setForm((f) => ({
                ...f,
                fromTime: e.target.checked ? '17:00:00' : null,
                toTime: e.target.checked ? '20:00:00' : null,
              }))
            }
            className="h-5 w-5 accent-brand"
          />
          Only at certain hours
        </label>
        {timed && (
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Field label="From">
              <input type="time" value={form.fromTime?.slice(0, 5) ?? ''} onChange={(e) => set('fromTime', `${e.target.value}:00`)} className={fieldClass} />
            </Field>
            <Field label="Until" hint="Earlier than From runs past midnight.">
              <input type="time" value={form.toTime?.slice(0, 5) ?? ''} onChange={(e) => set('toTime', `${e.target.value}:00`)} className={fieldClass} />
            </Field>
          </div>
        )}
      </Card>

      <Card>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
          <Field label="Branch">
            <select value={form.branchId ?? ''} onChange={(e) => set('branchId', e.target.value === '' ? null : Number(e.target.value))} className={fieldClass}>
              <option value="">All branches</option>
              {branches.map((b) => (
                <option key={b.id} value={b.id}>
                  {b.name}
                </option>
              ))}
            </select>
          </Field>
          <Field label="Coupon code" hint="Empty: applies by itself.">
            <input value={form.code ?? ''} onChange={(e) => set('code', e.target.value.toUpperCase())} className={fieldClass} />
          </Field>
          <Field
            label="Limit"
            hint={
              form.code
                ? 'Orders that may use the coupon.'
                : form.kind === 'BuyXGetY' || form.kind === 'Bundle' || form.kind === 'SpendGoal'
                  ? 'Times it may apply.'
                  : 'Units that get the deal.'
            }
          >
            <input
              type="number"
              min={1}
              value={form.limit ?? ''}
              placeholder="No limit"
              onChange={(e) => set('limit', e.target.value === '' ? null : Number(e.target.value))}
              className={fieldClass}
            />
          </Field>
        </div>
        <label className="flex items-center gap-2 text-[14px] text-on-surface">
          <input type="checkbox" checked={form.isActive} onChange={(e) => set('isActive', e.target.checked)} className="h-5 w-5 accent-brand" />
          On
        </label>
      </Card>
    </FormPage>
  );
}

/** "₱16,500 → ₱12,000 · save 27%": the regular price struck through, the promotion's price beside it. */
function PriceChange({ change }: { change: { before: number; after: number; note?: string } | null }) {
  if (!change) return null;
  const { before, after, note } = change;
  const save = before > 0 ? Math.round(((before - after) / before) * 100) : 0;
  return (
    <p className="col-span-full -mt-1 flex flex-wrap items-baseline gap-x-2 text-[13px]">
      <s className="tnum text-outline">{formatMoney(before)}</s>
      <span aria-hidden="true" className="text-outline">
        →
      </span>
      <span className={`tnum font-semibold ${after < before ? 'text-brand' : 'text-error'}`}>{formatMoney(after)}</span>
      <span className="text-on-surface-variant">{after < before ? `save ${save}%` : 'not lower than the regular price'}</span>
      {note && <span className="text-outline">{note}</span>}
    </p>
  );
}

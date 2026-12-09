import { useState } from 'react';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { formatMoney } from '../format';
import { actionClass, fieldClass } from './FormPage';
import { Banner, Icon } from './ui';
import type { PriceRule, PriceRuleKind, ProductSummary } from '../types';

type Who = { groupId: number } | { customerId: number };

const NOTHING = { productId: null, category: null };

const KINDS: { value: PriceRuleKind; label: string }[] = [
  { value: 'FixedPrice', label: 'Price' },
  { value: 'PercentOff', label: '% off' },
];

/** What the rule makes a product cost; null for a category rule (its products have different prices). */
export function after(rule: { kind: PriceRuleKind; value: number }, price: number | null): number | null {
  if (price === null) return null;
  return rule.kind === 'FixedPrice' ? rule.value : Math.round(price * (100 - rule.value)) / 100;
}

/**
 * The special prices of a customer group or one customer, on products or whole categories. The customer's own price
 * beats the group's, a product's beats its category's; at the till each line gets this or a promotion, whichever is lower.
 */
export function SpecialPrices({ who, canEdit }: { who: Who; canEdit: boolean }) {
  const key = 'groupId' in who ? `g${who.groupId}` : `c${who.customerId}`;
  const rules = useAsync(() => api.priceRules(who), `price-rules:${key}`);
  const products = useAsync(() => api.products(), 'special-price-products');
  const categories = useAsync(() => api.categories(), 'special-price-categories');
  const [error, setError] = useState<string | null>(null);

  const run = async (work: () => Promise<unknown>) => {
    setError(null);
    try {
      await work();
      rules.reload();
      return true;
    } catch (caught) {
      setError(errorMessage(caught));
      return false;
    }
  };

  const target = 'groupId' in who ? { customerGroupId: who.groupId } : { customerId: who.customerId };
  const categoryRules = rules.data?.filter((r) => r.productId === null) ?? [];
  const productRules = rules.data?.filter((r) => r.productId !== null) ?? [];

  const rows = (title: string, list: PriceRule[]) =>
    list.length > 0 && (
      <section className="flex flex-col gap-2">
        <h3 className="text-[11px] font-semibold uppercase tracking-wide text-outline">{title}</h3>
        {list.map((rule) => (
          <RuleRow
            key={`${rule.id}:${rule.kind}:${rule.value}`}
            rule={rule}
            canEdit={canEdit}
            onSave={(k, v) => run(() => api.updatePriceRule(rule.id, k, v))}
            onRemove={() => run(() => api.deletePriceRule(rule.id))}
          />
        ))}
      </section>
    );

  return (
    <div className="flex flex-col gap-4">
      {error && <Banner icon="error">{error}</Banner>}
      {rules.data?.length === 0 && <p className="text-[13px] text-outline">No special prices; the catalogue price applies.</p>}
      {rows('Categories', categoryRules)}
      {rows('Products', productRules)}

      {canEdit && (
        <Adder
          products={products.data ?? []}
          categories={(categories.data ?? []).map((c) => c.name)}
          pricedProducts={new Set(productRules.map((r) => r.productId))}
          pricedCategories={new Set(categoryRules.map((r) => r.categoryName))}
          onAdd={(choice, kind, value) => {
            const categoryId = choice.category ? categories.data?.find((c) => c.name === choice.category)?.id : null;
            return run(() => api.createPriceRule({ ...target, productId: choice.productId, categoryId, kind, value }));
          }}
        />
      )}
    </div>
  );
}

const chip = (active: boolean) =>
  `h-10 flex-shrink-0 rounded-full px-4 text-[13px] transition-colors ${
    active ? 'bg-brand-tint font-semibold text-brand' : 'bg-surface-container-low text-on-surface-variant hover:bg-surface-container'
  }`;

/**
 * Pick what the price is for, then say what it is. Categories are chips to tap; products are searched, with the
 * matches listed right below and a category to narrow them. What is already priced is shown but cannot be picked twice.
 */
function Adder({
  products,
  categories,
  pricedProducts,
  pricedCategories,
  onAdd,
}: {
  products: ProductSummary[];
  categories: string[];
  pricedProducts: Set<number | null | undefined>;
  pricedCategories: Set<string | null>;
  onAdd: (choice: { productId: number | null; category: string | null }, kind: PriceRuleKind, value: number) => Promise<boolean>;
}) {
  const [mode, setMode] = useState<'category' | 'product'>('category');
  const [term, setTerm] = useState('');
  const [narrow, setNarrow] = useState('');
  const [choice, setChoice] = useState<{ productId: number | null; category: string | null }>(NOTHING);
  const [kind, setKind] = useState<PriceRuleKind>('PercentOff');
  const [value, setValue] = useState('');

  const words = term.toLowerCase().split(/\s+/).filter(Boolean);
  const matches = products
    .filter((p) => (narrow === '' || p.category === narrow) && words.every((w) => `${p.name} ${p.sku} ${p.category}`.toLowerCase().includes(w)))
    .slice(0, 8);

  const chosen = products.find((p) => p.id === choice.productId);
  const picked = choice.productId !== null || choice.category !== null;
  const preview = chosen && value.trim() !== '' ? after({ kind, value: Number(value) }, chosen.price) : null;

  const pick = (next: { productId: number | null; category: string | null }) => {
    setChoice(next);
    setValue('');
  };
  const add = async () => {
    if (await onAdd(choice, kind, Number(value))) {
      setChoice(NOTHING);
      setValue('');
    }
  };

  return (
    <div className="flex flex-col gap-3 border-t border-surface-container pt-4">
      <div className="flex items-center justify-between gap-3">
        <h3 className="text-[14px] font-semibold text-on-surface">Add a special price</h3>
        <div className="flex gap-1 rounded-full bg-surface-container p-1" role="tablist">
          {(['category', 'product'] as const).map((m) => (
            <button
              key={m}
              type="button"
              role="tab"
              aria-selected={mode === m}
              onClick={() => {
                setMode(m);
                setChoice(NOTHING);
              }}
              className={`h-9 rounded-full px-4 text-[13px] ${mode === m ? 'bg-white font-semibold text-on-surface shadow-sm' : 'text-on-surface-variant'}`}
            >
              {m === 'category' ? 'A category' : 'A product'}
            </button>
          ))}
        </div>
      </div>

      {mode === 'category' ? (
        <div className="flex flex-wrap gap-2">
          {categories.map((c) => {
            const taken = pricedCategories.has(c);
            return (
              <button
                key={c}
                type="button"
                disabled={taken}
                aria-pressed={choice.category === c}
                onClick={() => pick({ productId: null, category: c })}
                className={`${chip(choice.category === c)} flex items-center gap-1.5 disabled:opacity-50`}
              >
                {taken && <Icon name="check" className="text-[16px]" />}
                {c}
              </button>
            );
          })}
        </div>
      ) : (
        <>
          <label className="flex h-11 items-center gap-2 rounded-xl border border-outline-variant bg-white px-3 focus-within:border-brand">
            <Icon name="search" className="text-[18px] text-outline" />
            <input
              value={term}
              onChange={(e) => setTerm(e.target.value)}
              placeholder="Name or SKU"
              aria-label="Find a product"
              className="min-w-0 flex-1 border-0 bg-transparent text-[14px] outline-none placeholder:text-outline"
            />
          </label>
          <div className="-mx-1 flex gap-2 overflow-x-auto px-1 pb-1">
            <button type="button" onClick={() => setNarrow('')} className={chip(narrow === '')}>
              All
            </button>
            {categories.map((c) => (
              <button key={c} type="button" onClick={() => setNarrow(c)} className={chip(narrow === c)}>
                {c}
              </button>
            ))}
          </div>
          <div className="flex flex-col">
            {matches.map((p) => {
              const taken = pricedProducts.has(p.id);
              return (
                <button
                  key={p.id}
                  type="button"
                  disabled={taken}
                  onClick={() => pick({ productId: p.id, category: null })}
                  className={`flex min-h-12 items-center gap-3 rounded-xl px-3 py-1.5 text-left hover:bg-surface-container-low disabled:opacity-50 ${
                    choice.productId === p.id ? 'bg-brand-tint' : ''
                  }`}
                >
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-[14px] font-medium text-on-surface">{p.name}</span>
                    <span className="block truncate text-[12px] text-outline">
                      {p.sku} · {p.category}
                    </span>
                  </span>
                  {taken ? <span className="text-[12px] text-outline">Has a price</span> : <span className="tnum text-[14px] text-on-surface">{formatMoney(p.price)}</span>}
                </button>
              );
            })}
            {matches.length === 0 && <p className="px-3 py-2 text-[13px] text-outline">No product matches.</p>}
          </div>
        </>
      )}

      {picked && (
        <div className="flex flex-col gap-2 rounded-2xl bg-surface-container-low p-3">
          <div className="flex items-center justify-between gap-2 text-[14px]">
            <span className="min-w-0 truncate font-medium text-on-surface">{chosen ? chosen.name : `All ${choice.category}`}</span>
            <button type="button" onClick={() => pick(NOTHING)} aria-label="Clear the choice" className="flex h-9 w-9 items-center justify-center rounded-full text-outline hover:bg-surface-container">
              <Icon name="close" className="text-[18px]" />
            </button>
          </div>
          <div className="grid grid-cols-2 items-center gap-2 sm:grid-cols-[112px_112px_minmax(0,1fr)_auto]">
            <KindSelect value={kind} onChange={setKind} />
            <ValueInput kind={kind} value={value} onChange={setValue} />
            <span className="tnum col-span-2 truncate text-[13px] text-on-surface-variant sm:col-span-1">
              {chosen && preview !== null ? `${formatMoney(chosen.price)} → ${formatMoney(preview)}` : ''}
            </span>
            <button type="button" disabled={value.trim() === ''} onClick={() => void add()} className={`${actionClass} col-span-2 bg-brand text-white hover:bg-brand-hover disabled:opacity-50 sm:col-span-1`}>
              Add
            </button>
          </div>
          {kind === 'PercentOff' && (
            <div className="flex gap-2">
              {[5, 10, 15, 20].map((p) => (
                <button key={p} type="button" onClick={() => setValue(String(p))} className={chip(value === String(p))}>
                  {p}%
                </button>
              ))}
            </div>
          )}
        </div>
      )}
    </div>
  );
}

function RuleRow({
  rule,
  canEdit,
  onSave,
  onRemove,
}: {
  rule: PriceRule;
  canEdit: boolean;
  onSave: (kind: PriceRuleKind, value: number) => Promise<unknown>;
  onRemove: () => Promise<unknown>;
}) {
  const [kind, setKind] = useState(rule.kind);
  const [value, setValue] = useState(String(rule.value));
  const changed = kind !== rule.kind || Number(value) !== rule.value;
  const special = after({ kind, value: Number(value) }, rule.cataloguePrice);

  return (
    <div className="grid grid-cols-2 items-center gap-2 sm:grid-cols-[minmax(0,1fr)_112px_112px_auto]">
      <span className="col-span-2 min-w-0 sm:col-span-1">
        <span className="block truncate text-[14px] text-on-surface">{rule.productName ?? `All ${rule.categoryName}`}</span>
        <span className="tnum block truncate text-[12px] text-outline">
          {rule.cataloguePrice === null
            ? 'Every product in the category'
            : `${rule.sku} · ${formatMoney(rule.cataloguePrice)}${special !== null && special < rule.cataloguePrice ? ` → ${formatMoney(special)}` : ''}`}
        </span>
      </span>
      {canEdit ? (
        <>
          <KindSelect value={kind} onChange={setKind} />
          <ValueInput kind={kind} value={value} onChange={setValue} />
          <span className="col-span-2 flex gap-1 sm:col-span-1">
            <button type="button" disabled={!changed} onClick={() => void onSave(kind, Number(value))} className={`${actionClass} disabled:opacity-50`}>
              Save
            </button>
            <button type="button" onClick={() => void onRemove()} aria-label={`Remove the special price for ${rule.productName ?? rule.categoryName}`} className={actionClass}>
              <Icon name="delete" className="text-[20px]" />
            </button>
          </span>
        </>
      ) : (
        <span className="tnum col-span-2 text-[14px] text-on-surface sm:col-span-3">
          {rule.kind === 'FixedPrice' ? formatMoney(rule.value) : `${rule.value}% off`}
        </span>
      )}
    </div>
  );
}

function KindSelect({ value, onChange }: { value: PriceRuleKind; onChange: (kind: PriceRuleKind) => void }) {
  return (
    <select value={value} onChange={(e) => onChange(e.target.value as PriceRuleKind)} aria-label="Kind of price" className={fieldClass}>
      {KINDS.map((k) => (
        <option key={k.value} value={k.value}>
          {k.label}
        </option>
      ))}
    </select>
  );
}

function ValueInput({ kind, value, onChange }: { kind: PriceRuleKind; value: string; onChange: (value: string) => void }) {
  return (
    <input
      type="number"
      min={0}
      max={kind === 'PercentOff' ? 100 : undefined}
      step="0.01"
      inputMode="decimal"
      value={value}
      onChange={(e) => onChange(e.target.value)}
      aria-label={kind === 'PercentOff' ? 'Percent off' : 'Price'}
      className={`${fieldClass} tnum min-w-0 text-right`}
    />
  );
}

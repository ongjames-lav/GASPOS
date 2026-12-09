import { useEffect, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { useSettings } from '../../state/settings';
import { useAuth } from '../../state/auth';
import { formatMoney } from '../../format';
import { assetUrl } from '../../paths';
import { AdminPage } from '../../components/AdminPage';
import { Pagination } from '../../components/Pagination';
import { Banner, EmptyState, Icon, Spinner } from '../../components/ui';
import { fieldClass } from '../../components/FormPage';
import type { CatalogItem, ProductBranchRow } from '../../types';
import { setDirty, useBusiness } from './business';
import { useBranchChoice } from './shared';

type Kind = 'price' | 'levels';
type Mode = 'branch' | 'product';

/** What an input shows: the price or the two levels as text ("" = not set, the product's own value applies). */
interface Fields {
  price: string;
  min: string;
  max: string;
}
interface Edit {
  value: Fields;
  base: Fields;
}

const text = (n: number | null) => (n === null ? '' : String(n));
const fieldsOf = (price: number | null, min: number | null, max: number | null): Fields => ({ price: text(price), min: text(min), max: text(max) });
const same = (a: Fields, b: Fields) => a.price.trim() === b.price.trim() && a.min.trim() === b.min.trim() && a.max.trim() === b.max.trim();
const PAGE = 12;

/**
 * Prices (or minimum and maximum stock) for the branches, edited two ways: pick a branch and see what it stocks, or pick a product and see
 * every branch that has it. Edits are kept while you page, filter or change branch, and saved together.
 */
export function CatalogEditor({ kind }: { kind: Kind }) {
  const { can } = useAuth();
  const { settings } = useSettings();
  const [params] = useSearchParams();
  const wide = kind === 'price' ? 'pricing.manage' : 'stocklevels.manage';
  const { branches, branchId, setBranchId, error: branchError } = useBranchChoice(wide);
  const [business] = useBusiness();
  const [mode, setMode] = useState<Mode>('branch');
  const byProduct = can(wide);

  // A branch card's shortcut arrives as ?branch=<id>.
  const preset = useRef(false);
  useEffect(() => {
    const wanted = Number(params.get('branch'));
    if (!preset.current && wanted && branches.some((b) => b.id === wanted)) {
      preset.current = true;
      setBranchId(wanted);
    }
  }, [params, branches, setBranchId]);

  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  const [category, setCategory] = useState('');
  const [stockedOnly, setStockedOnly] = useState(true);
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<number | null>(null);
  useEffect(() => {
    const id = window.setTimeout(() => {
      setTerm(search.trim());
      setPage(1);
    }, 250);
    return () => window.clearTimeout(id);
  }, [search]);

  const listBranch = mode === 'branch' ? branchId : null;
  const catalog = useAsync(
    () => (mode === 'branch' && branchId === null ? Promise.resolve(null) : api.adminCatalog({ branchId: listBranch ?? undefined, q: term, category, stockedOnly, page, pageSize: PAGE })),
    `catalog:${business}:${kind}:${mode}:${listBranch}:${term}:${category}:${stockedOnly}:${page}`,
    { keepPrevious: true },
  );
  const detail = useAsync(() => (mode === 'product' && selected !== null ? api.productBranches(selected) : Promise.resolve(null)), `product-branches:${business}:${mode}:${selected}`);

  const [edits, setEdits] = useState<Record<string, Edit>>({});
  // The scope bar asks before switching business while there are unsaved edits.
  useEffect(() => {
    setDirty(Object.keys(edits).length > 0);
    return () => setDirty(false);
  }, [edits]);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const setField = (key: string, base: Fields, field: keyof Fields, value: string) =>
    setEdits((current) => {
      const next = { ...(current[key]?.value ?? base), [field]: value };
      const { [key]: _removed, ...rest } = current;
      void _removed;
      return same(next, base) ? rest : { ...rest, [key]: { value: next, base } };
    });
  const view = (key: string, base: Fields): Fields => edits[key]?.value ?? base;

  const num = (v: string) => (v.trim() === '' ? null : Number(v));
  const invalid = Object.values(edits).some(({ value }) =>
    kind === 'price'
      ? num(value.price) !== null && !(Number(value.price) >= 0)
      : [num(value.min), num(value.max)].some((n) => n !== null && !(Number.isInteger(n) && n >= 0)) || (num(value.min) !== null && num(value.max) !== null && Number(value.min) > Number(value.max)),
  );
  const dirty = Object.keys(edits).length;

  const save = async () => {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      const byBranch = new Map<number, { productId: number; edit: Edit }[]>();
      for (const [key, edit] of Object.entries(edits)) {
        const [b, p] = key.split(':').map(Number);
        byBranch.set(b, [...(byBranch.get(b) ?? []), { productId: p, edit }]);
      }
      for (const [b, rows] of byBranch) {
        if (kind === 'price') await api.saveBranchPrices(b, rows.map((r) => ({ productId: r.productId, price: num(r.edit.value.price) })));
        else await api.saveStockLevels(b, rows.map((r) => ({ productId: r.productId, min: num(r.edit.value.min), max: num(r.edit.value.max) })));
      }
      setEdits({});
      catalog.reload();
      detail.reload();
      setNotice(`Saved ${dirty} ${kind === 'price' ? (dirty === 1 ? 'price' : 'prices') : dirty === 1 ? 'row' : 'rows'}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  const inputs = (key: string, base: Fields, own: { price: number; min: number | null; max: number | null }) => {
    const v = view(key, base);
    return kind === 'price' ? (
      <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
        Branch price <span className="font-normal">(own {formatMoney(own.price)})</span>
        <input inputMode="decimal" value={v.price} onChange={(e) => setField(key, base, 'price', e.target.value)} placeholder="Same as own" className={`${fieldClass} tnum`} />
      </label>
    ) : (
      <div className="grid grid-cols-2 gap-2">
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          Minimum <span className="font-normal">(own {own.min ?? '—'})</span>
          <input inputMode="numeric" value={v.min} onChange={(e) => setField(key, base, 'min', e.target.value)} placeholder="Own" className={`${fieldClass} tnum`} />
        </label>
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          Maximum <span className="font-normal">(own {own.max ?? '—'})</span>
          <input inputMode="numeric" value={v.max} onChange={(e) => setField(key, base, 'max', e.target.value)} placeholder="Own" className={`${fieldClass} tnum`} />
        </label>
      </div>
    );
  };

  const total = catalog.data?.total ?? 0;
  const categories = catalog.data?.categories ?? [];
  const filters = (
    <div className="flex flex-col gap-3">
      <div className="grid grid-cols-1 items-end gap-3 sm:grid-cols-[minmax(0,1fr)_auto]">
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          Find a product
          <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Name, SKU or barcode" className={fieldClass} />
        </label>
        <label className="flex h-11 items-center gap-2 text-[14px] text-on-surface">
          <input type="checkbox" checked={stockedOnly} onChange={(e) => { setStockedOnly(e.target.checked); setPage(1); }} className="h-5 w-5 accent-brand" />
          {mode === 'branch' ? 'Only what this branch stocks' : 'Only products with stock somewhere'}
        </label>
      </div>
      {categories.length > 1 && (
        <div className="flex flex-col gap-1">
          <span className="text-[12px] font-medium text-outline">Category</span>
          <div className="flex flex-wrap gap-2">
            <Pill active={category === ''} onClick={() => { setCategory(''); setPage(1); }}>All</Pill>
            {categories.map((c) => (
              <Pill key={c} active={category === c} onClick={() => { setCategory(c); setPage(1); }}>{c}</Pill>
            ))}
          </div>
        </div>
      )}
    </div>
  );

  return (
    <AdminPage title={kind === 'price' ? 'Prices by branch' : 'Minimum and maximum stock'} pickBusiness pickBranch={mode === 'branch' ? wide : undefined}>
      {kind === 'price' && !settings.branchPricing && (
        <Banner icon="info" tone="warn">
          Branch pricing is off in Maintenance → Business profile, so every branch still sells at the product's own price. What you save here starts to apply when it is turned on.
        </Banner>
      )}
      {(error || branchError) && <Banner icon="error">{error ?? branchError}</Banner>}
      {notice && (
        <Banner tone="info" icon="check_circle" onDismiss={() => setNotice(null)}>
          {notice}
        </Banner>
      )}

      {byProduct && (
        <div role="tablist" className="grid w-full grid-cols-2 gap-1 rounded-2xl bg-white p-1 shadow-tile sm:max-w-[420px]">
          {([['branch', 'By branch', 'store'], ['product', 'By product', 'inventory_2']] as const).map(([key, label, icon]) => (
            <button
              key={key}
              type="button"
              role="tab"
              aria-selected={mode === key}
              onClick={() => { setMode(key); setPage(1); }}
              className={`flex h-12 items-center justify-center gap-2 rounded-xl text-[14px] font-medium ${mode === key ? 'bg-brand text-white' : 'text-on-surface-variant hover:bg-surface-container-low'}`}
            >
              <Icon name={icon} className="text-[20px]" />
              {label}
            </button>
          ))}
        </div>
      )}

      {mode === 'branch' && (
        <>
          {filters}
          {catalog.error && <Banner icon="error">{catalog.error}</Banner>}
          {catalog.loading && !catalog.data && <Spinner label="Loading products" />}
          {catalog.data && catalog.data.items.length === 0 && <EmptyState icon="inventory_2" title="No products here" hint="Turn off the stock filter to set one this branch does not stock yet." />}
          <div className="grid grid-cols-1 gap-3 md:grid-cols-2 2xl:grid-cols-3">
            {catalog.data?.items.map((item) => {
              const key = `${branchId}:${item.productId}`;
              const base = fieldsOf(item.branchPrice, item.branchMin, item.branchMax);
              return (
                <ProductCard key={item.productId} item={item} changed={key in edits} stockLabel={item.quantity > 0 ? `${item.quantity} on hand` : 'Not stocked here'} stocked={item.quantity > 0}>
                  {inputs(key, base, { price: item.basePrice, min: item.productMin, max: item.productMax })}
                </ProductCard>
              );
            })}
          </div>
          <Pagination page={page} total={total} onPage={setPage} size={PAGE} />
        </>
      )}

      {mode === 'product' && (
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]">
          <div className="flex min-w-0 flex-col gap-3">
            {filters}
            {catalog.error && <Banner icon="error">{catalog.error}</Banner>}
            {catalog.loading && !catalog.data && <Spinner label="Loading products" />}
            {catalog.data && catalog.data.items.length === 0 && <EmptyState icon="search_off" title="No products match" />}
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-2 lg:grid-cols-1 xl:grid-cols-2">
              {catalog.data?.items.map((item) => (
                <button
                  key={item.productId}
                  type="button"
                  onClick={() => setSelected(item.productId)}
                  aria-pressed={selected === item.productId}
                  className={`flex items-center gap-3 rounded-2xl bg-white p-3 text-left shadow-tile ${selected === item.productId ? 'ring-2 ring-brand' : 'hover:bg-surface-container-low'}`}
                >
                  <Thumb url={item.imageUrl} />
                  <span className="min-w-0">
                    <span className="block truncate text-[14px] font-medium text-on-surface">{item.name}</span>
                    <span className="block truncate text-[12px] text-outline">{item.sku}</span>
                    <span className="block text-[12px] text-on-surface-variant">
                      {item.branchesStocked} {item.branchesStocked === 1 ? 'branch' : 'branches'} · {item.quantity} units
                    </span>
                  </span>
                </button>
              ))}
            </div>
            <Pagination page={page} total={total} onPage={setPage} size={PAGE} />
          </div>

          <div className="min-w-0 lg:sticky lg:top-[92px] lg:self-start">
            {selected === null && <EmptyState icon="touch_app" title="Pick a product" hint="Its branches, stock and values appear here." />}
            {detail.loading && !detail.data && selected !== null && <Spinner label="Loading branches" />}
            {detail.error && <Banner icon="error">{detail.error}</Banner>}
            {detail.data && selected !== null && (
              <ProductPanel
                kind={kind}
                product={detail.data.product}
                rows={detail.data.branches}
                inputs={(row, base) => inputs(`${row.branchId}:${detail.data!.product.productId}`, base, { price: detail.data!.product.basePrice, min: detail.data!.product.productMin, max: detail.data!.product.productMax })}
                changed={(row) => `${row.branchId}:${detail.data!.product.productId}` in edits}
                apply={(ids, value) => {
                  for (const row of detail.data!.branches.filter((r) => ids.includes(r.branchId))) {
                    const base = fieldsOf(row.branchPrice, row.branchMin, row.branchMax);
                    const key = `${row.branchId}:${detail.data!.product.productId}`;
                    for (const field of Object.keys(value) as (keyof Fields)[]) setField(key, base, field, value[field] ?? '');
                  }
                }}
                canBase={can('pricing.manage')}
                onBasePrice={async (price) => {
                  setError(null);
                  try {
                    await api.setBasePrice(detail.data!.product.productId, price);
                    catalog.reload();
                    detail.reload();
                    setNotice('Base price updated for every branch without its own price.');
                  } catch (caught) {
                    setError(errorMessage(caught));
                  }
                }}
              />
            )}
          </div>
        </div>
      )}

      {dirty > 0 && (
        <div className="sticky bottom-3 z-20 flex flex-wrap items-center justify-between gap-3 rounded-2xl bg-on-surface px-4 py-3 text-white shadow-lg">
          <span className="text-[14px]">
            {dirty} unsaved {dirty === 1 ? 'change' : 'changes'}
            {invalid && <span className="ml-2 text-amber-200">Check the values marked in the cards.</span>}
          </span>
          <span className="flex gap-2">
            <button type="button" onClick={() => setEdits({})} className="h-11 rounded-xl px-4 text-[14px] font-medium text-white/80 hover:bg-white/10">
              Discard
            </button>
            <button type="button" disabled={busy || invalid} onClick={() => void save()} className="h-11 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white disabled:opacity-50">
              Save
            </button>
          </span>
        </div>
      )}
    </AdminPage>
  );
}

/** A choice that wraps onto the next line when there are many, so nothing hides behind a sideways scroll. */
function Pill({ active, onClick, children }: { active: boolean; onClick: () => void; children: ReactNode }) {
  return (
    <button
      type="button"
      onClick={onClick}
      aria-pressed={active}
      className={`h-10 rounded-full px-4 text-[13px] font-medium transition-colors ${active ? 'bg-brand text-white' : 'bg-white text-on-surface-variant shadow-tile hover:text-on-surface'}`}
    >
      {children}
    </button>
  );
}

function Thumb({ url }: { url: string }) {
  return (
    <span className="flex h-16 w-16 flex-shrink-0 items-center justify-center overflow-hidden rounded-xl border border-outline-variant/40 bg-white">
      <img src={assetUrl(url)} alt="" loading="lazy" onError={(e) => (e.currentTarget.style.visibility = 'hidden')} className="h-full w-full object-contain mix-blend-multiply" />
    </span>
  );
}

function ProductCard({ item, changed, stockLabel, stocked, children }: { item: CatalogItem; changed: boolean; stockLabel: string; stocked: boolean; children: ReactNode }) {
  return (
    <article className={`flex flex-col gap-3 rounded-[18px] bg-white p-4 shadow-tile ${changed ? 'ring-2 ring-brand' : ''}`}>
      <div className="flex items-center gap-3">
        <Thumb url={item.imageUrl} />
        <div className="min-w-0 flex-1">
          <h3 className="truncate text-[15px] font-medium text-on-surface">{item.name}</h3>
          <p className="truncate text-[12px] text-outline">
            {item.sku} · {item.category}
          </p>
          <span className={`mt-1 inline-block rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${stocked ? 'bg-brand-tint text-brand' : 'bg-surface-container text-outline'}`}>{stockLabel}</span>
        </div>
      </div>
      {children}
    </article>
  );
}

function ProductPanel({
  kind, product, rows, inputs, changed, apply, canBase, onBasePrice,
}: {
  kind: Kind;
  product: CatalogItem;
  rows: ProductBranchRow[];
  inputs: (row: ProductBranchRow, base: Fields) => ReactNode;
  changed: (row: ProductBranchRow) => boolean;
  apply: (branchIds: number[], value: Partial<Fields>) => void;
  canBase: boolean;
  onBasePrice: (price: number) => Promise<void>;
}) {
  const [picked, setPicked] = useState<number[]>([]);
  const [all, setAll] = useState({ price: '', min: '', max: '' });
  const [base, setBase] = useState(String(product.basePrice));
  useEffect(() => setPicked([]), [product.productId]);
  useEffect(() => setBase(String(product.basePrice)), [product.productId, product.basePrice]);

  const toggle = (id: number) => setPicked((current) => (current.includes(id) ? current.filter((x) => x !== id) : [...current, id]));
  const baseValid = base.trim() !== '' && Number(base) >= 0 && Number(base) !== product.basePrice;
  const button = 'h-11 rounded-xl px-4 text-[13px] font-semibold disabled:opacity-50';

  return (
    <div className="flex flex-col gap-3 rounded-[20px] bg-surface-container-low p-4">
      <div className="flex items-center gap-3">
        <Thumb url={product.imageUrl} />
        <div className="min-w-0">
          <h2 className="truncate font-serif text-[18px] text-on-surface">{product.name}</h2>
          <p className="truncate text-[12px] text-outline">
            {product.sku} · {product.quantity} units in {product.branchesStocked} {product.branchesStocked === 1 ? 'branch' : 'branches'}
          </p>
        </div>
      </div>

      {kind === 'price' && canBase && (
        <div className="flex flex-wrap items-end gap-2 rounded-2xl bg-white p-3">
          <label className="flex min-w-[160px] flex-1 flex-col gap-1 text-[12px] font-medium text-outline">
            Base price for all branches
            <input inputMode="decimal" value={base} onChange={(e) => setBase(e.target.value)} className={`${fieldClass} tnum`} />
            <span className="font-normal">Every branch without a price of its own sells at this.</span>
          </label>
          <button type="button" disabled={!baseValid} onClick={() => void onBasePrice(Number(base))} className={`${button} bg-brand text-white`}>
            Update base price
          </button>
        </div>
      )}

      {rows.length > 1 && (
        <div className="flex flex-col gap-2 rounded-2xl bg-white p-3">
          <div className="flex flex-wrap items-center gap-2 text-[13px]">
            <span className="font-medium text-on-surface">{picked.length} of {rows.length} branches selected</span>
            <button type="button" onClick={() => setPicked(rows.map((r) => r.branchId))} className="h-9 rounded-lg px-3 font-medium text-brand hover:bg-brand-tint">
              Select all
            </button>
            <button type="button" onClick={() => setPicked(rows.filter((r) => r.quantity > 0).map((r) => r.branchId))} className="h-9 rounded-lg px-3 font-medium text-brand hover:bg-brand-tint">
              Only branches with stock
            </button>
            <button type="button" onClick={() => setPicked([])} className="h-9 rounded-lg px-3 font-medium text-on-surface-variant hover:bg-surface-container-low">
              None
            </button>
          </div>
          <div className="flex flex-wrap items-end gap-2">
            {kind === 'price' ? (
              <label className="flex min-w-[140px] flex-1 flex-col gap-1 text-[12px] font-medium text-outline">
                Branch price for the selected
                <input inputMode="decimal" value={all.price} onChange={(e) => setAll({ ...all, price: e.target.value })} className={`${fieldClass} tnum`} />
              </label>
            ) : (
              <>
                <label className="flex min-w-[100px] flex-1 flex-col gap-1 text-[12px] font-medium text-outline">
                  Minimum for the selected
                  <input inputMode="numeric" value={all.min} onChange={(e) => setAll({ ...all, min: e.target.value })} className={`${fieldClass} tnum`} />
                </label>
                <label className="flex min-w-[100px] flex-1 flex-col gap-1 text-[12px] font-medium text-outline">
                  Maximum for the selected
                  <input inputMode="numeric" value={all.max} onChange={(e) => setAll({ ...all, max: e.target.value })} className={`${fieldClass} tnum`} />
                </label>
              </>
            )}
            <button type="button" disabled={picked.length === 0} onClick={() => apply(picked, kind === 'price' ? { price: all.price } : { min: all.min, max: all.max })} className={`${button} bg-surface-container text-on-surface hover:bg-surface-container-high`}>
              Apply to selected
            </button>
            <button type="button" disabled={picked.length === 0} onClick={() => apply(picked, kind === 'price' ? { price: '' } : { min: '', max: '' })} className={`${button} text-on-surface-variant hover:bg-surface-container-low`}>
              {kind === 'price' ? 'Use base price' : 'Use own levels'}
            </button>
          </div>
        </div>
      )}

      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        {rows.map((row) => (
          <article key={row.branchId} className={`flex flex-col gap-3 rounded-2xl bg-white p-3 ${changed(row) ? 'ring-2 ring-brand' : ''}`}>
            <div className="flex items-center gap-2">
              {rows.length > 1 && (
                <input type="checkbox" checked={picked.includes(row.branchId)} onChange={() => toggle(row.branchId)} aria-label={`Select ${row.name}`} className="h-5 w-5 flex-shrink-0 accent-brand" />
              )}
              <span className="min-w-0 flex-1">
                <span className="block truncate text-[14px] font-medium text-on-surface">{row.name}</span>
                <span className="text-[12px] text-outline">{row.code}</span>
              </span>
              <span className={`flex-shrink-0 rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${row.quantity > 0 ? 'bg-brand-tint text-brand' : 'bg-surface-container text-outline'}`}>
                {row.quantity > 0 ? `${row.quantity} on hand` : 'Not stocked'}
              </span>
            </div>
            {inputs(row, fieldsOf(row.branchPrice, row.branchMin, row.branchMax))}
          </article>
        ))}
      </div>
    </div>
  );
}

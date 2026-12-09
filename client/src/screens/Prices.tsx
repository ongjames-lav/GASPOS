import { useEffect, useMemo, useState } from 'react';
import type { ReactNode } from 'react';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { MaintenancePage } from '../components/MaintenancePage';
import { Pagination } from '../components/Pagination';
import { SpecialPrices, after } from '../components/SpecialPrices';
import { Banner, EmptyState, Icon, Segmented, Spinner } from '../components/ui';
import { useAuth } from '../state/auth';
import { useSettings } from '../state/settings';
import type { CustomerGroup, CustomerSummary, PriceRule, ProductRow, StockFilter } from '../types';

const PAGE = 12;

/** Matches the server's LowStock: a product with no minimum of its own is low at this many or fewer. */
const DEFAULT_LOW = 5;

type View = 'list' | 'groups' | 'clients';

const cell =
  'tnum h-10 w-full rounded-lg border border-transparent bg-transparent px-2 text-right text-[14px] text-on-surface outline-none placeholder:text-outline hover:border-outline-variant focus:border-brand focus:bg-white disabled:hover:border-transparent';

/** Margin on the price before tax; null without a cost. */
function marginOf(price: number, cost: number, taxFactor: number): number | null {
  const net = price / taxFactor;
  return cost > 0 && net > 0 ? Math.round(((net - cost) / net) * 1000) / 10 : null;
}

/**
 * Products > Prices: each product's cost, price and margin, and what each customer group pays for it, in one table.
 * A group cell is that group's price for the product; blank = the catalogue price, or (greyed) its category's price.
 * Typing a margin sets the price from the cost. Everything saves when you leave the box. The other two views hold a
 * group's or one client's special prices, on products or whole categories, fixed or % off.
 */
export function Prices() {
  const canGroups = useAuth().can('discounts.any');
  const [view, setView] = useState<View>('list');

  return (
    <MaintenancePage title="Shop prices">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="w-full max-w-[440px]">
            <Segmented
              options={[
                { value: 'list', label: 'Price list' },
                { value: 'groups', label: 'Customer groups' },
                { value: 'clients', label: 'Clients' },
              ]}
              value={view}
              onChange={setView}
            />
          </div>
        </div>
        {view === 'list' ? <PriceList canGroups={canGroups} /> : view === 'groups' ? <GroupPrices canEdit={canGroups} /> : <ClientPrices canEdit={canGroups} />}
    </MaintenancePage>
  );
}

/** Pick a group, see and set its special prices. */
function GroupPrices({ canEdit }: { canEdit: boolean }) {
  const groups = useAsync<CustomerGroup[]>(() => api.customerGroups(), 'customer-groups');
  const [picked, setPicked] = useState<number | null>(null);
  const selected = groups.data?.find((g) => g.id === picked) ?? groups.data?.[0];
  return (
    <Split
      side={groups.data?.map((g) => (
        <Pick key={g.id} active={g.id === selected?.id} onClick={() => setPicked(g.id)}>
          {g.name}
        </Pick>
      ))}
    >
      {selected ? (
        <>
          <h2 className="text-[16px] font-semibold text-on-surface">{selected.name}</h2>
          <SpecialPrices key={selected.id} who={{ groupId: selected.id }} canEdit={canEdit} />
        </>
      ) : (
        groups.error && <Banner icon="error">{groups.error}</Banner>
      )}
    </Split>
  );
}

/** Find a client, see and set their own special prices (these beat their group's). */
function ClientPrices({ canEdit }: { canEdit: boolean }) {
  const [term, setTerm] = useState('');
  const [search, setSearch] = useState('');
  const [selected, setSelected] = useState<CustomerSummary | null>(null);
  useEffect(() => {
    const timer = window.setTimeout(() => setSearch(term.trim()), 250);
    return () => window.clearTimeout(timer);
  }, [term]);
  const found = useAsync(() => api.customers(undefined, search || undefined), `price-clients:${search}`);

  return (
    <Split
      side={
        <>
          <label className="flex h-11 items-center gap-2 rounded-xl border border-outline-variant bg-white px-3">
            <Icon name="search" className="text-[18px] text-outline" />
            <input
              value={term}
              onChange={(event) => setTerm(event.target.value)}
              placeholder="Name or mobile"
              aria-label="Find a client"
              className="min-w-0 flex-1 border-0 bg-transparent text-[14px] outline-none placeholder:text-outline"
            />
          </label>
          {found.data?.slice(0, 8).map((c) => (
            <Pick key={c.id} active={c.id === selected?.id} onClick={() => setSelected(c)}>
              {c.name}
            </Pick>
          ))}
        </>
      }
    >
      {selected ? (
        <>
          <h2 className="text-[16px] font-semibold text-on-surface">{selected.name}</h2>
          <SpecialPrices key={selected.id} who={{ customerId: selected.id }} canEdit={canEdit} />
        </>
      ) : (
        <EmptyState icon="person_search" title="Pick a client" hint="Their own prices beat their group's." />
      )}
    </Split>
  );
}

function Split({ side, children }: { side: React.ReactNode; children: React.ReactNode }) {
  return (
    <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-[260px_minmax(0,1fr)]">
      <div className="flex flex-col gap-1 rounded-[18px] bg-white p-3 shadow-tile">{side}</div>
      <div className="flex flex-col gap-4 rounded-[18px] bg-white p-6 shadow-tile">{children}</div>
    </div>
  );
}

function Pick({ active, onClick, children }: { active: boolean; onClick: () => void; children: React.ReactNode }) {
  return (
    <button
      type="button"
      onClick={onClick}
      aria-pressed={active}
      className={`h-12 truncate rounded-xl px-3 text-left text-[14px] ${active ? 'bg-brand-tint font-semibold text-brand' : 'text-on-surface hover:bg-surface-container-low'}`}
    >
      {children}
    </button>
  );
}

/** Every product's cost, price and margin, and a column per customer group. */
function PriceList({ canGroups }: { canGroups: boolean }) {
  const { settings } = useSettings();
  const [term, setTerm] = useState('');
  const [search, setSearch] = useState('');
  const [category, setCategory] = useState('');
  const [stock, setStock] = useState<StockFilter>('all');
  const [page, setPage] = useState(1);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setSearch(term.trim());
      setPage(1);
    }, 250);
    return () => window.clearTimeout(timer);
  }, [term]);

  const filter = { q: search, includeInactive: false, category, stock, page, size: PAGE };
  const list = useAsync(() => api.manageProducts(filter), `prices:${JSON.stringify(filter)}`);
  const categories = useAsync(() => api.categories(), 'categories');
  const taxClasses = useAsync(() => api.taxClasses(), 'tax-classes');
  const groups = useAsync<CustomerGroup[]>(() => api.customerGroups(), 'customer-groups');
  const groupIds = groups.data?.map((g) => g.id) ?? [];
  const rules = useAsync(
    () => Promise.all(groupIds.map((groupId) => api.priceRules({ groupId }))).then((all) => all.flat()),
    `group-rules:${groupIds.join(',')}`,
  );

  const categoryIds = useMemo(() => new Map((categories.data ?? []).map((c) => [c.name, c.id])), [categories.data]);

  // A tax-inclusive price carries its class's share; no class = the business default, the first (lowest id) class.
  const taxFactor = (row: ProductRow) => {
    if (!settings.pricesIncludeTax) return 1;
    const classes = taxClasses.data ?? [];
    return 1 + ((classes.find((t) => t.id === row.taxClassId) ?? classes[0])?.rate ?? 0);
  };

  // Keep the product name/SKU column visible when the customer-group columns overflow horizontally.
  const columns = { gridTemplateColumns: `minmax(240px,2.2fr) 84px 72px 72px 96px 104px 80px repeat(${groupIds.length}, 112px)` };

  return (
    <>
        <div className="flex flex-wrap items-center gap-3">
          <label className="flex h-12 min-w-[200px] flex-1 items-center gap-2 rounded-xl bg-white px-3 shadow-sm">
            <Icon name="search" className="text-[20px] text-outline" />
            <input
              value={term}
              onChange={(event) => setTerm(event.target.value)}
              placeholder="Name, SKU, barcode or category"
              aria-label="Search products"
              className="flex-1 border-0 bg-transparent text-[15px] outline-none placeholder:text-outline"
            />
          </label>
          <select
            value={category}
            onChange={(event) => {
              setCategory(event.target.value);
              setPage(1);
            }}
            aria-label="Category"
            className="h-12 rounded-xl bg-white px-3 text-[14px] text-on-surface shadow-sm outline-none"
          >
            <option value="">All categories</option>
            {categories.data?.map((c) => (
              <option key={c.id} value={c.name}>
                {c.name}
              </option>
            ))}
          </select>
          <div className="w-full max-w-[380px]">
            <Segmented
              options={[
                { value: 'all', label: 'All' },
                { value: 'low', label: 'Low' },
                { value: 'out', label: 'Out' },
                { value: 'over', label: 'Over max' },
              ]}
              value={stock}
              onChange={(next) => {
                setStock(next);
                setPage(1);
              }}
            />
          </div>
        </div>

        {(error || list.error) && (
          <Banner icon="error" onDismiss={error ? () => setError(null) : undefined}>
            {error ?? list.error}
          </Banner>
        )}

        <div className="overflow-x-auto rounded-[18px] bg-white shadow-tile">
          <div style={columns} className="hidden min-w-fit items-end gap-2 border-b border-surface-container px-4 py-3 text-[12px] font-semibold text-outline md:grid">
            <span>Product</span>
            <span className="text-right">On hand</span>
            <span className="text-right" title="Low stock below this many. Grey = the default.">Min</span>
            <span className="text-right" title="Over max above this many.">Max</span>
            <span className="text-right">Cost</span>
            <span className="text-right">Price</span>
            <span className="text-right">Margin %</span>
            {groups.data?.map((g) => (
              <span key={g.id} className="truncate text-right" title={g.name}>
                {g.name}
              </span>
            ))}
          </div>
          {list.loading && !list.data && <Spinner label="Loading prices" />}
          {!list.loading && list.data?.rows.length === 0 && <EmptyState icon="sell" title="No products found" hint="Try another search." />}
          {list.data?.rows.map((row) => (
            <PriceRow
              key={row.id}
              row={row}
              style={columns}
              taxFactor={taxFactor(row)}
              categoryId={categoryIds.get(row.category) ?? null}
              groups={groups.data ?? []}
              rules={rules.data ?? []}
              canGroups={canGroups}
              onRulesChanged={rules.reload}
              onError={setError}
            />
          ))}
        </div>
        {list.data && <Pagination page={page} total={list.data.total} size={PAGE} onPage={setPage} />}
    </>
  );
}

function PriceRow({
  row: initial,
  style,
  taxFactor,
  categoryId,
  groups,
  rules,
  canGroups,
  onRulesChanged,
  onError,
}: {
  row: ProductRow;
  style: React.CSSProperties;
  taxFactor: number;
  categoryId: number | null;
  groups: CustomerGroup[];
  rules: PriceRule[];
  canGroups: boolean;
  onRulesChanged: () => void;
  onError: (message: string | null) => void;
}) {
  const [row, setRow] = useState(initial);
  useEffect(() => setRow(initial), [initial]);
  const margin = marginOf(row.price, row.cost, taxFactor);
  const level =
    row.onHand === null ? null : row.onHand <= 0 ? 'Out' : row.onHand < (row.minStock ?? DEFAULT_LOW + 1) ? 'Low' : row.maxStock !== null && row.onHand > row.maxStock ? 'Over' : null;

  const fail = (caught: unknown) => onError(`${row.name}: ${errorMessage(caught)}`);

  // The whole product goes back, so every server check and the audit trail still apply.
  const saveProduct = async (change: { price?: number; cost?: number; minStock?: number | null; maxStock?: number | null }) => {
    const product = await api.manageProduct(row.id);
    const saved = await api.updateProduct(row.id, { ...product, ...change });
    setRow((current) => ({ ...current, price: saved.price, cost: saved.cost, minStock: saved.minStock, maxStock: saved.maxStock }));
  };

  // A margin sets the price from the cost, tax put back on where prices include it.
  const saveMargin = (percent: number) =>
    percent < 100 && row.cost > 0 ? saveProduct({ price: Math.round((row.cost / (1 - percent / 100)) * taxFactor * 100) / 100 }) : Promise.reject(new Error('Enter a cost and a margin under 100%.'));

  // A typed group price is a fixed price for this product; clearing it falls back to the category or catalogue price.
  const saveGroup = async (groupId: number, rule: PriceRule | undefined, value: number | null) => {
    if (value === null) {
      if (rule) await api.deletePriceRule(rule.id);
    } else if (rule) await api.updatePriceRule(rule.id, 'FixedPrice', value);
    else await api.createPriceRule({ customerGroupId: groupId, productId: row.id, kind: 'FixedPrice', value });
    onRulesChanged();
  };

  return (
    <div
      style={{ '--cols': style.gridTemplateColumns } as React.CSSProperties}
      className="grid grid-cols-3 items-center gap-2 border-b border-surface-container px-4 py-3 transition-colors hover:bg-surface-container-low/60 md:min-w-fit md:py-1.5 md:[grid-template-columns:var(--cols)]"
    >
      <span className="col-span-3 min-w-0 md:col-span-1">
        <span className="block truncate text-[14px] font-medium text-on-surface">{row.name}</span>
        <span className="block truncate text-[12px] text-outline">{row.sku}</span>
      </span>
      <span className="flex flex-col items-start px-2 md:items-end">
        <span className="text-[11px] text-outline md:hidden">On hand</span>
        <span className="tnum text-[14px] text-on-surface">{row.onHand ?? '—'}</span>
        {level && <span className={`text-[11px] font-semibold ${level === 'Over' ? 'text-brand' : 'text-error'}`}>{level}</span>}
      </span>
      <Captioned caption="Min"><Cell value={row.minStock} placeholder={String(DEFAULT_LOW)} step="1" label={`Minimum stock of ${row.name}`} onSave={(v) => saveProduct({ minStock: v })} onError={fail} /></Captioned>
      <Captioned caption="Max"><Cell value={row.maxStock} step="1" label={`Maximum stock of ${row.name}`} onSave={(v) => saveProduct({ maxStock: v })} onError={fail} /></Captioned>
      <Captioned caption="Cost"><Cell value={row.cost > 0 ? row.cost : null} label={`Cost of ${row.name}`} onSave={(v) => saveProduct({ cost: v ?? 0 })} onError={fail} /></Captioned>
      <Captioned caption="Price"><Cell value={row.price} label={`Price of ${row.name}`} required onSave={(v) => saveProduct({ price: v! })} onError={fail} /></Captioned>
      <Captioned caption="Margin %"><Cell value={margin} label={`Margin of ${row.name}`} step="0.1" required disabled={row.cost <= 0} onSave={(v) => saveMargin(v!)} onError={fail} /></Captioned>
      {groups.map((group) => {
        const own = rules.find((r) => r.customerGroupId === group.id && r.productId === row.id);
        const byCategory = categoryId === null ? undefined : rules.find((r) => r.customerGroupId === group.id && r.categoryId === categoryId);
        const ownPrice = own ? after(own, row.price) : null;
        const categoryPrice = byCategory ? after(byCategory, row.price) : null;
        return (
          <Captioned key={group.id} caption={group.name}>
          <Cell
            value={ownPrice}
            placeholder={categoryPrice !== null && categoryPrice < row.price ? String(categoryPrice) : '—'}
            label={`${group.name} price of ${row.name}`}
            disabled={!canGroups}
            onSave={(v) => saveGroup(group.id, own, v)}
            onError={fail}
          />
          </Captioned>
        );
      })}
    </div>
  );
}

/** A box with its name above it on a phone, where the column headings are gone. */
function Captioned({ caption, children }: { caption: string; children: ReactNode }) {
  return (
    <label className="flex min-w-0 flex-col gap-0.5">
      <span className="truncate px-2 text-[11px] text-outline md:hidden">{caption}</span>
      {children}
    </label>
  );
}

/** A number that saves when you leave it (or press Enter); Escape puts the old value back. Cleared = null. */
function Cell({
  value,
  label,
  placeholder = '—',
  step = '0.01',
  required = false,
  disabled = false,
  onSave,
  onError,
}: {
  value: number | null;
  label: string;
  placeholder?: string;
  step?: string;
  required?: boolean;
  disabled?: boolean;
  onSave: (value: number | null) => Promise<unknown>;
  onError: (caught: unknown) => void;
}) {
  const shown = value === null ? '' : String(value);
  return (
    <input
      key={shown}
      type="number"
      min={0}
      step={step}
      inputMode="decimal"
      defaultValue={shown}
      placeholder={placeholder}
      aria-label={label}
      disabled={disabled}
      onKeyDown={(event) => {
        if (event.key === 'Enter') event.currentTarget.blur();
        if (event.key === 'Escape') {
          event.currentTarget.value = shown;
          event.currentTarget.blur();
        }
      }}
      onBlur={(event) => {
        const input = event.currentTarget;
        const text = input.value.trim();
        if (text === shown || (text === '' && required)) {
          input.value = shown;
          return;
        }
        onSave(text === '' ? null : Number(text)).catch((caught: unknown) => {
          input.value = shown;
          onError(caught);
        });
      }}
      className={cell}
    />
  );
}

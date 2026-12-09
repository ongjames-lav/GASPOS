import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { AppHeader } from '../components/AppHeader';
import { Banner, Spinner } from '../components/ui';
import { Builder } from '../plan3d/Builder';
import { Room3D } from '../plan3d/Room3D';
import { useAuth } from '../state/auth';
import type { ProductSummary } from '../types';

interface Lit {
  zoneId: number | null;
  pin: { x: number; y: number } | null;
  note: string;
}

const number = (value: string | null) => (value !== null && value !== '' && !Number.isNaN(Number(value)) ? Number(value) : null);

/** The stock room in 3D: look around, find where a product sits, and (for those who may) build the layout. */
export function Stockroom3D() {
  const { can, associate } = useAuth();
  const [params, setParams] = useSearchParams();
  const plan = useAsync(() => api.floorPlan(), 'floorplan3d');
  const mayBuild = can('floorplan.manage');
  const editing = mayBuild && params.get('edit') === '1';

  const [lit, setLit] = useState<Lit>(() => {
    const x = number(params.get('x'));
    const y = number(params.get('y'));
    return { zoneId: number(params.get('zone')), pin: x !== null && y !== null ? { x, y } : null, note: '' };
  });
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<ProductSummary[]>([]);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const q = query.trim();
    if (q.length < 2) {
      setResults([]);
      return;
    }
    let cancelled = false;
    const timer = setTimeout(() => {
      api
        .products(undefined, q)
        .then((found) => !cancelled && setResults(found.slice(0, 6)))
        .catch(() => !cancelled && setResults([]));
    }, 250);
    return () => {
      cancelled = true;
      clearTimeout(timer);
    };
  }, [query]);

  const locate = async (product: ProductSummary) => {
    setError(null);
    setResults([]);
    setQuery('');
    try {
      const detail = await api.product(product.sku);
      const here = detail.stock.filter((row) => row.branchId === associate?.branchId);
      const row = here.find((r) => r.zoneId !== null) ?? here[0];
      setLit(
        row?.zoneId != null
          ? { zoneId: row.zoneId, pin: row.pinX != null && row.pinY != null ? { x: row.pinX, y: row.pinY } : null, note: `${product.name}${row.aisle ? `: ${row.aisle}` : ''}` }
          : { zoneId: null, pin: null, note: `${product.name} has no place in the room yet.` },
      );
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto flex w-full max-w-[1280px] flex-1 flex-col gap-4 px-6 py-5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h1 className="font-serif text-[24px] text-on-surface">{editing ? 'Build the room' : '3D view'}</h1>
            <p className="text-[13px] text-outline">{editing ? 'Add pieces, move them, and watch the room take shape.' : 'Drag to look around. Search a product to see where it sits.'}</p>
          </div>
          {mayBuild && !editing && (
            <button type="button" onClick={() => setParams({ edit: '1' })} className="h-12 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm">
              Edit layout
            </button>
          )}
        </div>

        {(error || plan.error) && <Banner icon="error">{error ?? plan.error}</Banner>}
        {plan.loading && !plan.data && <Spinner label="Loading the room" />}

        {plan.data && editing && (
          <Builder
            plan={plan.data}
            onSave={async (next) => {
              await api.savePlan(next);
              plan.reload();
              setParams({});
            }}
            onCancel={() => setParams({})}
          />
        )}

        {plan.data && !editing && (
          <>
            <div className="relative max-w-xl">
              <input
                value={query}
                onChange={(event) => setQuery(event.target.value)}
                placeholder="Find a product by name or SKU"
                aria-label="Find a product"
                className="h-12 w-full rounded-xl border border-outline-variant bg-white px-4 text-[14px] text-on-surface outline-none focus:border-brand"
              />
              {results.length > 0 && (
                <ul className="absolute z-10 mt-1 w-full overflow-hidden rounded-xl bg-white shadow-tile">
                  {results.map((product) => (
                    <li key={product.sku}>
                      <button type="button" onClick={() => void locate(product)} className="flex min-h-12 w-full items-center justify-between gap-3 px-4 text-left text-[14px] text-on-surface hover:bg-surface-container-low">
                        <span className="truncate">{product.name}</span>
                        <span className="text-[12px] text-outline">{product.sku}</span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>
            {lit.note && <p className="text-[14px] text-on-surface">{lit.note}</p>}
            {plan.data.zones.length === 0 && (
              <Banner icon="info">The room has no pieces yet.{mayBuild ? ' Use Edit layout to add shelves and racks.' : ''}</Banner>
            )}
            <div className="h-[calc(100vh-300px)] min-h-[420px]">
              <Room3D plan={plan.data} litZoneId={lit.zoneId} pin={lit.pin} />
            </div>
          </>
        )}
      </main>
    </div>
  );
}

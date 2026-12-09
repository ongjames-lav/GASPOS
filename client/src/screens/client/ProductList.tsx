import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../../api';
import { useAsync } from '../../hooks';
import { ClientHeader } from '../../components/ClientHeader';
import { ScanButton } from '../../components/ScanButton';
import { ProductCard } from '../../components/ProductCard';
import { Chip, EmptyState, Icon, Spinner } from '../../components/ui';
import { Pagination, pageOf } from '../../components/Pagination';
import { ProductSheet } from '../ProductSheet';

/** Fixtures for a room (?room=), a search (?q=) or everything, with category chips; ?sku= opens a sheet. */
export function ProductList() {
  const [params, setParams] = useSearchParams();
  const room = params.get('room') ?? undefined;
  const q = params.get('q') ?? undefined;
  const category = params.get('category');
  const openSku = params.get('sku');

  const { data: products, loading, error } = useAsync(() => api.products(undefined, q, room), `${room}|${q}`);

  // Chips come from what this room or search returned, so every chip has something behind it.
  const categories = [...new Set((products ?? []).map((product) => product.category))];
  const shown = (products ?? []).filter((product) => !category || product.category === category);
  const shownPage = pageOf(shown, Number(params.get('page')) || 1);

  const update = (name: string, value: string | null) =>
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        if (value === null) next.delete(name);
        else next.set(name, value);
        // A different category starts again from its first page.
        if (name === 'category') next.delete('page');
        return next;
      },
      { replace: true },
    );

  const title = room ?? (q ? `“${q}”` : 'All fixtures');

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <ClientHeader scanSlot={<ScanButton onSku={(sku) => update('sku', sku)} />} />

      <main className="mx-auto w-full max-w-[1280px] flex-1 px-6 py-5">
        <div className="mb-4 flex items-center gap-3">
          <Link
            to="/client"
            aria-label="Back to rooms"
            className="flex h-12 w-12 items-center justify-center rounded-full text-on-surface transition-colors hover:bg-surface-container"
          >
            <Icon name="arrow_back" className="text-[24px]" />
          </Link>
          <h1 className="font-serif text-[28px] text-on-surface">{title}</h1>
        </div>

        {categories.length > 1 && (
          <div className="no-scrollbar mb-4 flex items-center gap-3 overflow-x-auto py-1">
            <Chip active={!category} onClick={() => update('category', null)}>
              All
            </Chip>
            {categories.map((entry) => (
              <Chip key={entry} active={entry === category} onClick={() => update('category', entry)}>
                {entry}
              </Chip>
            ))}
          </div>
        )}

        {loading && <Spinner label="Loading fixtures" />}

        {error && <EmptyState icon="wifi_off" title="This item isn't available right now" />}

        {products && shown.length === 0 && (
          <EmptyState icon="search_off" title="Nothing here yet" hint="Try another room or search, or ask an associate." />
        )}

        <div className="grid grid-cols-4 gap-4">
          {shownPage.items.map((product) => (
            <ProductCard key={product.sku} product={product} onOpen={() => update('sku', product.sku)} />
          ))}
        </div>
        <Pagination
          page={shownPage.page}
          total={shown.length}
          onPage={(next) => {
            update('page', next === 1 ? null : String(next));
            window.scrollTo({ top: 0 });
          }}
        />
      </main>

      {openSku && <ProductSheet sku={openSku} onClose={() => update('sku', null)} />}
    </div>
  );
}

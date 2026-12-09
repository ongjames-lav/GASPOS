import { assetUrl } from '../paths';
import { useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { formatMoneyShort } from '../format';
import { useOrder } from '../state/order';
import { clearCompareSkus } from '../compare';
import { Icon, Spinner, Banner, EmptyState } from '../components/ui';
import type { ProductDetail } from '../types';
import { useSettings } from '../state/settings';

/** One row per compare attribute any of the products has, in the order they first appear. */
function compareRows(products: ProductDetail[]): string[] {
  const names: string[] = [];
  for (const product of products)
    for (const attribute of product.attributes)
      if (attribute.inCompare && !names.includes(attribute.name)) names.push(attribute.name);
  return names;
}

function attributeValue(product: ProductDetail, name: string): string {
  return product.attributes.find((attribute) => attribute.name === name)?.value || '—';
}

export function Compare() {
  const { settings } = useSettings();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const { addLine, busy } = useOrder();
  const [highlight, setHighlight] = useState(true);

  const skus = (params.get('skus') ?? '')
    .split(',')
    .map((value) => value.trim())
    .filter(Boolean);

  const { data: products, loading, error } = useAsync(() => api.compare(skus), skus.join(','));

  return (
    <div className="flex h-full flex-col bg-surface">
      <header className="flex items-center justify-between border-b border-outline-variant/30 bg-white/85 px-6 py-4 backdrop-blur-md">
        <div>
          <h1 className="font-serif text-[22px] text-on-surface">Compare products</h1>
          <p className="text-[13px] text-outline">
            {products ? `${products.length} product${products.length === 1 ? '' : 's'}` : 'Loading'}
          </p>
        </div>

        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={() => setHighlight((value) => !value)}
            aria-pressed={highlight}
            className={`flex h-11 items-center gap-1.5 rounded-xl px-3.5 text-[13px] font-medium transition-colors ${
              highlight ? 'bg-brand-tint text-brand' : 'bg-surface-container text-on-surface-variant'
            }`}
          >
            <Icon name="difference" className="text-[18px]" />
            Highlight differences
          </button>

          <button
            type="button"
            onClick={() => window.print()}
            className="flex h-11 items-center gap-1.5 rounded-xl border border-surface-container-highest bg-white px-3.5 text-[13px] font-medium text-on-surface"
          >
            <Icon name="picture_as_pdf" className="text-[18px] text-outline" />
            Export (PDF)
          </button>

          {products && products.length > 0 && (
            <button
              type="button"
              onClick={() => {
                clearCompareSkus();
                navigate('/catalog');
              }}
              className="flex h-11 items-center rounded-xl px-3 text-[13px] font-medium text-outline transition-colors hover:bg-surface-container-low hover:text-on-surface"
            >
              Clear
            </button>
          )}

          <button
            type="button"
            onClick={() => navigate('/catalog')}
            aria-label="Close comparison"
            className="flex h-11 w-11 items-center justify-center rounded-xl bg-surface-container-low text-on-surface-variant"
          >
            <Icon name="close" className="text-[20px]" />
          </button>
        </div>
      </header>

      <main className="mx-auto w-full max-w-[1280px] flex-1 overflow-auto px-6 py-5">
        {loading && <Spinner label="Building matrix" />}
        {error && <Banner icon="error">{error}</Banner>}

        {!loading && skus.length === 0 && (
          <EmptyState
            icon="compare_arrows"
            title="Nothing to compare yet"
            hint="Open a fixture and tap Compare to line it up against another."
          />
        )}

        {products && products.length > 0 && (
          <div className="min-w-[720px] overflow-hidden rounded-2xl bg-white shadow-tile">
            <div className="grid" style={{ gridTemplateColumns: `200px repeat(${products.length}, minmax(0, 1fr))` }}>
              <div className="border-b border-surface-container p-4" />

              {products.map((product) => (
                <div key={product.sku} className="border-b border-l border-surface-container p-4">
                  <div className="mb-2 aspect-[4/3] overflow-hidden rounded-xl bg-surface-container-low">
                    <img src={assetUrl(product.imageUrl)} alt={product.name} className="h-full w-full object-cover" />
                  </div>
                  <div className="font-serif text-[16px] leading-tight text-on-surface">{product.name}</div>
                  <div className="mt-0.5 text-[12px] text-outline">{product.sku}</div>
                  <div className="tnum mt-1 text-[16px] font-bold text-on-surface">{formatMoneyShort(product.price)}</div>
                  <div className="text-xs text-outline">{settings.pricesIncludeTax ? `${settings.taxLabel} incl.` : `excl. ${settings.taxLabel}`}</div>
                </div>
              ))}

              {compareRows(products).map((name) => {
                const row = { label: name };
                const values = products.map((product) => attributeValue(product, name));
                const differs = new Set(values).size > 1;
                const dimmed = highlight && !differs;

                return (
                  <RowGroup key={row.label}>
                    <div className={`p-4 text-[13px] font-medium text-outline ${dimmed ? 'opacity-50' : ''}`}>
                      {row.label}
                    </div>
                    {values.map((value, index) => (
                      <div
                        key={`${row.label}-${products[index].sku}`}
                        className={`border-l border-surface-container p-4 text-[13px] text-on-surface ${
                          dimmed ? 'opacity-50' : differs && highlight ? 'bg-brand-tint/40 font-medium' : ''
                        }`}
                      >
                        {value}
                      </div>
                    ))}
                  </RowGroup>
                );
              })}

              <div className="p-4" />
              {products.map((product) => (
                <div key={`add-${product.sku}`} className="border-l border-surface-container p-4">
                  <button
                    type="button"
                    disabled={busy}
                    onClick={() => void addLine(product, {})}
                    className="flex h-[52px] w-full items-center justify-center gap-2 rounded-xl bg-brand text-[14px] font-semibold text-white transition-colors hover:bg-brand-dark disabled:opacity-60"
                  >
                    <Icon name="add_shopping_cart" className="text-[18px]" />
                    Add to order
                  </button>
                </div>
              ))}
            </div>
          </div>
        )}

        {products && products.length === 1 && (
          <p className="mt-4 text-[13px] text-outline">
            Only one fixture loaded. Open another from the catalogue and tap Compare to add it here.
          </p>
        )}
      </main>
    </div>
  );
}

function RowGroup({ children }: { children: React.ReactNode }) {
  return <div className="contents">{children}</div>;
}

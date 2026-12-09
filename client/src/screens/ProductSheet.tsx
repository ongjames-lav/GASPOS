import { assetUrl } from '../paths';
import { useRef, useState } from 'react';
import { flyToList } from '../flyToList';
import { useNavigate } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { formatMoney, formatMoneyShort } from '../format';
import { useOrder } from '../state/order';
import { useAuth } from '../state/auth';
import { useWishlist } from '../state/wishlist';
import { FloorMap } from '../components/FloorMap';
import { readCompareSkus, toggleCompareSku } from '../compare';
import { Overlay } from '../components/Overlay';
import { Icon, QuantityStepper, Spinner, Banner } from '../components/ui';
import { useSettings } from '../state/settings';
import type { ProductOption } from '../types';

export function ProductSheet({ sku, onClose }: { sku: string; onClose: () => void }) {
  const { settings } = useSettings();
  const navigate = useNavigate();
  const { associate, mode } = useAuth();
  const client = mode === 'client';
  const { addLine, error: cartError, busy } = useOrder();
  const wishlist = useWishlist();
  const { data: product, loading, error } = useAsync(() => api.product(sku), sku);
  const { data: plan } = useAsync(() => api.floorPlan(), 'floorplan');

  const [chosen, setChosen] = useState<Record<string, string>>({});
  const [quantity, setQuantity] = useState(1);

  // Each option falls back to its first value until the user picks one.
  const selected = (option: ProductOption) => chosen[option.name] ?? option.values[0] ?? '';

  // This branch's row carries the bay and map position (the API lists it first for staff).
  const showroom = product?.stock.find((entry) => entry.branchId === associate?.branchId);
  const pin = showroom?.pinX != null && showroom.pinY != null ? { x: showroom.pinX, y: showroom.pinY } : null;

  // An attribute that only repeats the category ("Typology: Pendant") says nothing new.
  const specs = product?.attributes.filter((attribute) => attribute.value.trim() && attribute.value !== product.category) ?? [];

  const [added, setAdded] = useState(false);
  const addButton = useRef<HTMLButtonElement>(null);

  const handleAdd = async () => {
    if (!product || added) return;
    const options = Object.fromEntries(product.options.map((option) => [option.name, selected(option)]));
    if (client) {
      wishlist.add(product, options, quantity);
      flyToList(addButton.current);
      setAdded(true);
      window.setTimeout(onClose, 700);
      return;
    }
    // On a refusal the sheet stays open, so the reason (out of stock...) can be read.
    if (!(await addLine(product, options, quantity))) return;
    setAdded(true);
    window.setTimeout(onClose, 550);
  };

  return (
    <Overlay onClose={onClose}>
      <div
        role="dialog"
        aria-modal="true"
        aria-label={product ? product.name : 'Fixture detail'}
        className="animate-sheet-up relative mx-0 flex h-[92dvh] max-h-[740px] sm:mx-6 w-full max-w-[1232px] flex-col overflow-hidden rounded-t-[20px] bg-white shadow-[0_-8px_32px_rgba(0,0,0,0.12)]"
      >
        <div className="relative flex flex-shrink-0 items-center justify-center border-b border-surface-container py-2 pt-3">
          <div className="h-1.5 w-12 rounded-full bg-outline-variant/70" />
          <button
            type="button"
            onClick={onClose}
            aria-label="Close fixture detail"
            className="absolute top-2 right-4 flex h-[52px] w-[52px] items-center justify-center rounded-full text-on-surface transition-all hover:bg-surface-container active:scale-95"
          >
            <Icon name="close" className="text-[26px]" />
          </button>
        </div>

        {loading && <Spinner label="Loading fixture" />}

        {error && (
          <div className="p-6">
            <Banner icon="error">{client ? "This item isn't available right now" : error}</Banner>
          </div>
        )}

        {product && (
          <div className="grid flex-1 grid-cols-1 gap-6 overflow-y-auto p-4 lg:grid-cols-12 lg:overflow-hidden lg:p-6">
            <div className="flex flex-col lg:col-span-5 lg:h-full lg:overflow-y-auto">
              <div className="flex aspect-[4/3] w-full flex-shrink-0 items-center justify-center overflow-hidden rounded-2xl border border-surface-container-highest bg-white p-6">
                <img
                  src={assetUrl(product.imageUrl)}
                  alt={product.name}
                  onError={(event) => (event.currentTarget.style.visibility = 'hidden')}
                  className="h-full w-full object-contain mix-blend-multiply"
                />
              </div>

              {client ? (
                <section className="mt-5 flex flex-col gap-2">
                  <h2 className="text-[14px] font-semibold text-on-surface">
                    {product.availableHere ? 'Available here' : 'Ask an associate'}
                  </h2>
                  {showroom?.aisle && <p className="text-[13px] text-on-surface-variant">{showroom.aisle}</p>}
                  {/* A map with nothing lit on it says nothing: only draw it when this fixture has a place. */}
                  {settings.showroomEnabled && plan && showroom?.zoneId != null && (
                    <FloorMap plan={plan} zoneId={showroom.zoneId} pin={pin} />
                  )}
                </section>
              ) : (
                <section className="mt-5">
                  <h2 className="text-[14px] font-semibold text-on-surface">Stock by branch</h2>
                  {product.stock.length === 0 ? (
                    <p className="mt-1 text-[13px] text-on-surface-variant">No stock recorded for this fixture yet.</p>
                  ) : (
                    <ul className="mt-1 divide-y divide-surface-container-highest">
                      {product.stock.map((entry) => {
                        const here = entry.branchId === associate?.branchId;
                        return (
                          <li key={`${entry.branchId}|${entry.variant}`} className="flex items-baseline justify-between gap-4 py-2.5">
                            <span className="min-w-0">
                              <span className={`text-[14px] ${here ? 'font-semibold text-on-surface' : 'text-on-surface-variant'}`}>
                                {entry.branchName}
                                {here && ' (this branch)'}
                                {entry.variant && ` · ${entry.variant}`}
                              </span>
                              {here && entry.aisle && (
                                <span className="block text-[12px] text-on-surface-variant">{entry.aisle}</span>
                              )}
                            </span>
                            <span className="tnum flex-shrink-0 text-[14px] font-semibold text-on-surface">
                              {entry.quantity} {entry.quantity === 1 ? 'unit' : 'units'}
                            </span>
                          </li>
                        );
                      })}
                    </ul>
                  )}
                </section>
              )}
            </div>

            <div className="flex flex-col justify-between gap-4 lg:col-span-7 lg:h-full lg:overflow-y-auto lg:pr-1">
              <div className="flex flex-col gap-4">
                <div className="flex flex-col gap-1.5">
                  <div className="flex items-start justify-between gap-4">
                    <h1 className="font-serif text-[28px] leading-tight font-semibold text-on-surface">
                      {product.name}
                    </h1>
                    <div className="tnum text-[24px] font-bold tracking-tight whitespace-nowrap text-on-surface">
                      {formatMoneyShort(product.price)}
                    </div>
                  </div>
                  <span className="text-[13px] text-on-surface-variant">
                    {product.category} · SKU {product.sku}
                  </span>
                  {product.description && (
                    <p className="mt-2 max-w-prose text-[14px] leading-relaxed whitespace-pre-line text-on-surface-variant">
                      {product.description}
                    </p>
                  )}
                </div>

                {product.options.map((option) => (
                  <div key={option.name} className="flex flex-col gap-1.5">
                    <span className="text-[13px] font-semibold text-on-surface">{option.name}</span>
                    <div className="flex flex-wrap items-center gap-2">
                      {option.values.map((value) => (
                        <OptionButton
                          key={value}
                          active={value === selected(option)}
                          onClick={() => setChosen((current) => ({ ...current, [option.name]: value }))}
                          label={value}
                          compact={value.length <= 12}
                        />
                      ))}
                    </div>
                  </div>
                ))}

                {specs.length > 0 && (
                  <section className="flex flex-col gap-1">
                    <h2 className="text-[14px] font-semibold text-on-surface">Specifications</h2>
                    <dl className="grid grid-cols-2 gap-x-8">
                      {specs.map(({ name: label, value }) => (
                        <div key={label} className="flex flex-col gap-0.5 border-t border-surface-container-highest py-2.5">
                          <dt className="text-[12px] text-on-surface-variant">{label}</dt>
                          <dd className="text-[14px] font-medium text-on-surface">{value}</dd>
                        </div>
                      ))}
                    </dl>
                  </section>
                )}
              </div>

              <div className="mt-4 flex flex-col gap-3 border-t border-surface-container pt-4">
                {!client && cartError && <Banner icon="error">{cartError}</Banner>}

                <div className="flex items-center gap-3">
                  <div className="flex h-[64px] items-center gap-2 rounded-[14px] border border-surface-container-highest bg-surface-container-low px-2">
                    <QuantityStepper value={quantity} onChange={setQuantity} />
                  </div>

                  <button
                    type="button"
                    ref={addButton}
                    onClick={() => void handleAdd()}
                    disabled={busy && !client}
                    className="flex h-[64px] flex-1 items-center justify-center gap-3 rounded-[14px] bg-brand px-6 text-[18px] font-semibold text-white shadow-action transition-all hover:bg-brand-dark active:scale-[0.99] disabled:opacity-60"
                  >
                    {added ? (
                      <span className="animate-pop-in flex items-center gap-3">
                        <Icon name={client ? 'favorite' : 'check_circle'} filled className="text-[24px]" />
                        <span>{client ? 'Added to your list' : 'Added to order'}</span>
                      </span>
                    ) : client ? (
                      <>
                        <Icon name="favorite" filled className="text-[24px]" />
                        <span>Add to my list</span>
                      </>
                    ) : (
                      <>
                        <Icon name="shopping_bag" className="text-[24px]" />
                        <span className="tnum">Add to order • {formatMoneyShort(product.price * quantity)}</span>
                      </>
                    )}
                  </button>
                </div>

                {/* Compare is a staff route, and a print dialog on a handed-over tablet only confuses. */}
                {!client && (
                  <div className="grid grid-cols-2 gap-2">
                    <button
                      type="button"
                      onClick={() => {
                        const skus = toggleCompareSku(product.sku);
                        navigate(`/compare?skus=${skus.map(encodeURIComponent).join(',')}`);
                      }}
                      className="flex h-[52px] items-center justify-center gap-1.5 rounded-xl border border-surface-container-highest bg-white text-[13px] font-medium text-on-surface transition-all hover:bg-surface-container-low"
                    >
                      <Icon name="compare_arrows" className="text-[18px] text-outline" />
                      {readCompareSkus().includes(product.sku) ? 'In comparison' : 'Compare'}
                    </button>
                    <button
                      type="button"
                      onClick={() => window.print()}
                      className="flex h-[52px] items-center justify-center gap-1.5 rounded-xl border border-surface-container-highest bg-white text-[13px] font-medium text-on-surface transition-all hover:bg-surface-container-low"
                    >
                      <Icon name="ios_share" className="text-[18px] text-outline" />
                      Share spec sheet
                    </button>
                  </div>
                )}

                <p className="text-[11px] text-outline">
                  {formatMoney(product.price)}{product.unit && product.unit !== 'pc' ? ` / ${product.unit}` : ''} {settings.pricesIncludeTax ? `${settings.taxLabel} inclusive` : `excl. ${settings.taxLabel}`}
                </p>
              </div>
            </div>
          </div>
        )}
      </div>
    </Overlay>
  );
}

function OptionButton({
  active,
  label,
  onClick,
  compact = false,
}: {
  active: boolean;
  label: string;
  onClick: () => void;
  compact?: boolean;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      aria-pressed={active}
      className={`h-[52px] whitespace-nowrap rounded-xl text-[13px] transition-all ${
        compact ? 'flex-1 px-3' : 'px-4'
      } ${
        active
          ? 'bg-brand font-semibold text-white shadow-sm'
          : 'border border-surface-container-highest bg-white font-medium text-on-surface hover:bg-surface-container-low'
      }`}
    >
      {label}
    </button>
  );
}

import { formatMoneyShort } from '../format';
import { assetUrl } from '../paths';
import type { ProductSummary } from '../types';
import { Icon } from './ui';

export function ProductCard({
  product,
  onOpen,
  onAdd,
  added = false,
}: {
  product: ProductSummary;
  onOpen: () => void;
  /** Omitted in client mode: no add button. The staff catalogue opens the product's details from it. */
  onAdd?: () => void;
  /** This product was just put in the order: the button shows a check for a moment. */
  added?: boolean;
}) {
  return (
    <article className="flex flex-col rounded-2xl border border-surface-container-highest bg-surface-container-lowest transition-colors hover:border-outline-variant">
      <button type="button" onClick={onOpen} aria-label={`View ${product.name}`} className="flex flex-col text-left">
        {/* The whole fixture, never cropped; catalogue shots have white grounds, so the card ground is white too. */}
        <div className="aspect-square w-full overflow-hidden rounded-t-2xl bg-white p-4">
          <img
            src={assetUrl(product.imageUrl)}
            alt=""
            loading="lazy"
            decoding="async"
            onError={(event) => (event.currentTarget.style.visibility = 'hidden')}
            className="h-full w-full object-contain mix-blend-multiply"
          />
        </div>

        <div className="flex flex-col gap-0.5 px-4 pt-3">
          <h2 className="line-clamp-2 min-h-[2.6em] font-serif text-[16px] leading-[1.3] text-on-surface">
            {product.name}
          </h2>
          <span className="truncate text-[12px] text-on-surface-variant">{product.category}</span>
        </div>
      </button>

      <div className="mt-auto flex items-center justify-between gap-2 px-4 pt-2 pb-3">
        {product.promoPrice != null ? (
          <span className="flex items-baseline gap-2" title={product.promoName ?? undefined}>
            <span className="tnum text-[18px] font-semibold text-brand">{formatMoneyShort(product.promoPrice)}</span>
            <s className="tnum text-[13px] text-outline">{formatMoneyShort(product.price)}</s>
          </span>
        ) : (
          <span className="flex flex-col">
            <span className="tnum text-[18px] font-semibold text-on-surface">{formatMoneyShort(product.price)}</span>
            {product.promoName && <span className="truncate text-[12px] font-medium text-brand">{product.promoName}</span>}
          </span>
        )}
        {onAdd && (
          <button
            type="button"
            onClick={onAdd}
            aria-label={`Add ${product.name} to sale`}
            className={`flex h-12 w-12 items-center justify-center rounded-full border transition-colors active:scale-95 ${
              added
                ? 'animate-pop-in border-brand bg-brand text-white'
                : 'border-outline-variant text-on-surface hover:border-brand hover:bg-brand hover:text-white'
            }`}
          >
            <Icon name={added ? 'check' : 'add'} className="text-[22px]" />
          </button>
        )}
      </div>
    </article>
  );
}

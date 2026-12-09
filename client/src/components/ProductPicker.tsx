import { Fragment, useId, useState } from 'react';
import { fieldClass } from './FormPage';
import { formatMoney } from '../format';
import type { ProductSummary } from '../types';

export type Choice = { productId: number; category: null } | { productId: null; category: string };

/**
 * Finds a product (or, where the kind allows, a whole category) by typing part of its name, SKU or category.
 * The SKU is shown on every result: a catalogue often has several products with the same name.
 */
export function ProductPicker({
  value,
  products,
  categories,
  onPick,
}: {
  value: { productId: number | null; category: string | null };
  products: ProductSummary[];
  categories: string[];
  onPick: (choice: Choice) => void;
}) {
  const listId = useId();
  const [query, setQuery] = useState<string | null>(null);
  const [active, setActive] = useState(0);
  const chosen = products.find((p) => p.id === value.productId);
  const label = chosen ? `${chosen.name} · ${chosen.sku}` : value.category ? `All ${value.category}` : '';

  const words = (query ?? '').toLowerCase().split(/\s+/).filter(Boolean);
  const hits = (text: string) => words.every((w) => text.toLowerCase().includes(w));
  const options: { key: string; title: string; detail: string; choice: Choice }[] =
    query === null
      ? []
      : [
          ...categories
            .filter((c) => hits(c))
            // A few categories at most, so products always show below them.
            .slice(0, 3)
            .map((c) => ({ key: `c${c}`, title: `All ${c}`, detail: '', choice: { productId: null, category: c } as Choice })),
          ...products
            .filter((p) => hits(`${p.name} ${p.sku} ${p.category}`))
            .map((p) => ({
              key: `p${p.id}`,
              title: p.name,
              detail: `${p.sku} · ${p.category} · ${formatMoney(p.price)}`,
              choice: { productId: p.id, category: null } as Choice,
            })),
        ].slice(0, 11);

  const pick = (choice: Choice) => {
    onPick(choice);
    setQuery(null);
  };

  return (
    <div className="relative">
      <input
        role="combobox"
        aria-label={categories.length ? 'Product or category' : 'Product'}
        aria-expanded={options.length > 0}
        aria-controls={listId}
        aria-activedescendant={options[active] ? `${listId}-${active}` : undefined}
        autoFocus={!label}
        value={query ?? label}
        placeholder="Type a name, SKU or category"
        onFocus={() => setQuery('')}
        onBlur={() => setQuery(null)}
        onChange={(e) => {
          setQuery(e.target.value);
          setActive(0);
        }}
        onKeyDown={(e) => {
          if (e.key === 'ArrowDown') setActive((i) => Math.min(i + 1, options.length - 1));
          else if (e.key === 'ArrowUp') setActive((i) => Math.max(i - 1, 0));
          else if (e.key === 'Enter' && options[active]) pick(options[active].choice);
          else if (e.key === 'Escape') e.currentTarget.blur();
          else return;
          e.preventDefault();
        }}
        className={`${fieldClass} w-full`}
      />
      {query !== null && (
        <ul id={listId} role="listbox" className="absolute top-full right-0 left-0 z-20 mt-1 max-h-[360px] overflow-auto rounded-xl bg-white py-1 shadow-tile">
          {options.length === 0 && <li className="px-3 py-3 text-[13px] text-outline">{words.length ? 'Nothing matches.' : 'Start typing to search.'}</li>}
          {options.map((o, i) => (
            <Fragment key={o.key}>
              {/* Headings only where categories can be picked; a list of products alone needs none. */}
              {categories.length > 0 && (i === 0 || o.key[0] !== options[i - 1].key[0]) && (
                <li role="presentation" className="px-3 pt-2 pb-1 text-[11px] font-semibold tracking-wide text-outline uppercase">
                  {o.key[0] === 'c' ? 'Categories' : 'Products'}
                </li>
              )}
              <li
                id={`${listId}-${i}`}
                role="option"
                aria-selected={i === active}
                // mousedown, not click: the input's blur would close the list first.
                onMouseDown={(e) => {
                  e.preventDefault();
                  pick(o.choice);
                }}
                onMouseEnter={() => setActive(i)}
                className={`flex min-h-12 cursor-pointer flex-col justify-center px-3 py-1.5 ${i === active ? 'bg-brand-tint' : ''}`}
              >
                <span className="truncate text-[14px] text-on-surface">{o.title}</span>
                {o.detail && <span className="truncate text-[12px] text-outline">{o.detail}</span>}
              </li>
            </Fragment>
          ))}
        </ul>
      )}
    </div>
  );
}

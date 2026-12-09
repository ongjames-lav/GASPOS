import { useState } from 'react';
import { DialogShell } from './TillDialogs';
import { Icon, Spinner } from './ui';
import type { LineOptions } from '../state/order';
import type { ProductDetail } from '../types';

/** A product with choices (size, colour, ...): pick one value of each, then add it to the sale. */
export function VariantDialog({
  product,
  busy,
  error,
  onCancel,
  onAdd,
}: {
  product: ProductDetail;
  busy: boolean;
  error: string | null;
  onCancel: () => void;
  onAdd: (options: LineOptions) => void;
}) {
  const [chosen, setChosen] = useState<LineOptions>({});
  // Each option starts on its first value, as the product sheet does.
  const selected = (name: string, values: string[]) => chosen[name] ?? values[0] ?? '';
  const options = () => Object.fromEntries(product.options.map((o) => [o.name, selected(o.name, o.values)]));

  return (
    <DialogShell
      title={product.name}
      onClose={busy ? () => undefined : onCancel}
      error={error}
      width="w-[460px]"
      footer={
        <div className="flex gap-2">
          <button type="button" onClick={onCancel} disabled={busy} className="h-[56px] flex-1 rounded-xl border border-outline-variant text-[15px] font-semibold text-on-surface-variant disabled:opacity-50">
            Cancel
          </button>
          <button
            type="button"
            disabled={busy}
            onClick={() => onAdd(options())}
            className="flex h-[56px] flex-[2] items-center justify-center gap-2 rounded-xl bg-brand text-[16px] font-semibold text-white disabled:opacity-50"
          >
            {busy ? <Spinner /> : <Icon name="add_shopping_cart" className="text-[20px]" />}
            Add to sale
          </button>
        </div>
      }
    >
      <span className="text-[12px] text-outline">{product.sku}</span>
      {product.options.map((option) => (
        <div key={option.name} className="flex flex-col gap-1.5">
          <span className="text-[13px] font-semibold text-on-surface">{option.name}</span>
          <div className="flex flex-wrap gap-2">
            {option.values.map((value) => {
              const on = value === selected(option.name, option.values);
              return (
                <button
                  key={value}
                  type="button"
                  aria-pressed={on}
                  onClick={() => setChosen((current) => ({ ...current, [option.name]: value }))}
                  className={`min-h-12 rounded-xl px-4 text-[14px] transition-colors ${
                    on ? 'bg-brand font-semibold text-white' : 'bg-surface-container-low text-on-surface hover:bg-surface-container'
                  }`}
                >
                  {value}
                </button>
              );
            })}
          </div>
        </div>
      ))}
    </DialogShell>
  );
}

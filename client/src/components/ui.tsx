import type { ReactNode } from 'react';
import type { OrderStatus } from '../types';
import { humanise } from '../format';
import { assetUrl, logoSrc } from '../paths';
import { useSettings } from '../state/settings';

/** Icons the Material Symbols font does not have, drawn on the same 24px grid and sized by the font size like the rest. */
const CUSTOM_ICONS: Record<string, ReactNode> = {
  // request_quote with a peso sign (₱) where the font has a dollar sign
  request_peso: (
    <>
      <path d="M6 3h8l5 5v12a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1z" />
      <path d="M14 3v5h5" />
      <path strokeWidth="1.6" d="M10.5 10v9.5M10.5 10h2.5a3.25 3.25 0 0 1 0 6.5h-2.5M8.5 12h8M8.5 14.5h8" />
    </>
  ),
};

export function Icon({
  name,
  className = '',
  filled = false,
}: {
  name: string;
  className?: string;
  filled?: boolean;
}) {
  const custom = CUSTOM_ICONS[name];
  if (custom)
    return (
      <svg
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        strokeWidth="2"
        strokeLinecap="round"
        strokeLinejoin="round"
        className={`inline-block h-[1em] w-[1em] flex-shrink-0 select-none ${className}`}
        aria-hidden="true"
      >
        {custom}
      </svg>
    );

  return (
    <span
      className={`material-symbols-outlined leading-none select-none ${className}`}
      style={filled ? { fontVariationSettings: "'FILL' 1" } : undefined}
      aria-hidden="true"
    >
      {name}
    </span>
  );
}

/** The application's own name, as against the business that uses it (settings.businessName). */
export const SYSTEM_NAME = 'POINT7VEN';

/** The system's logo, for the screens shown before anyone is signed in; inside the app the business's own mark shows. */
export function SystemLogo({ className = 'h-14' }: { className?: string }) {
  return <img src={assetUrl('brand/point7ven-logo.png')} alt={SYSTEM_NAME} className={`w-auto object-contain ${className}`} />;
}

export function BrandMark({ onDark = false }: { onDark?: boolean }) {
  const { settings } = useSettings();
  if (settings.logoUrl) {
    return <img src={logoSrc(settings.logoUrl)} alt={settings.businessName} className="h-9 w-auto object-contain" />;
  }

  // A trailing full stop (as in "ilaw atbp.") is drawn in the brand colour.
  const dotted = settings.businessName.endsWith('.');
  const name = dotted ? settings.businessName.slice(0, -1) : settings.businessName;
  return (
    <span
      className={`font-serif text-[26px] leading-none tracking-tight ${onDark ? 'text-white' : 'text-on-surface'}`}
    >
      {name}
      {dotted && <span className={onDark ? 'text-brand-ink' : 'text-brand'}>.</span>}
    </span>
  );
}

export function Chip({
  active,
  onClick,
  children,
}: {
  active: boolean;
  onClick: () => void;
  children: ReactNode;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      aria-pressed={active}
      className={`h-[52px] flex-shrink-0 rounded-full px-5 text-[14px] font-medium transition-all ${
        active
          ? 'bg-brand text-white shadow-[0_8px_18px_rgba(15,107,58,0.18)]'
          : 'bg-surface-container-lowest text-on-surface-variant shadow-[0_4px_16px_rgba(0,0,0,0.03)] hover:text-on-surface'
      }`}
    >
      {children}
    </button>
  );
}

export function Segmented<T extends string>({
  options,
  value,
  onChange,
  label,
}: {
  options: { value: T; label: string; icon?: string }[];
  value: T;
  onChange: (next: T) => void;
  label?: string;
}) {
  return (
    <div>
      {label && <div className="mb-1.5 text-[12px] font-semibold text-outline">{label}</div>}
      <div className="flex h-[52px] items-center gap-1 rounded-2xl bg-surface-container p-1" role="tablist">
        {options.map((option) => {
          const active = option.value === value;
          return (
            <button
              key={option.value}
              type="button"
              role="tab"
              aria-selected={active}
              onClick={() => onChange(option.value)}
              className={`flex h-full flex-1 items-center justify-center gap-2 rounded-xl text-[14px] transition-all ${
                active
                  ? 'bg-brand font-semibold text-white shadow-sm'
                  : 'text-on-surface-variant hover:bg-surface-container-lowest/60 hover:text-on-surface'
              }`}
            >
              {option.icon && <Icon name={option.icon} className="text-[19px]" />}
              {option.label}
            </button>
          );
        })}
      </div>
    </div>
  );
}

export function QuantityStepper({
  value,
  onChange,
  min = 1,
  compact = false,
}: {
  value: number;
  onChange: (next: number) => void;
  min?: number;
  compact?: boolean;
}) {
  const side = compact ? 'h-9 w-9' : 'h-[52px] w-[52px]';

  return (
    <div className="flex h-[44px] items-center rounded-xl bg-surface-container-lowest p-1 shadow-sm">
      <button
        type="button"
        aria-label="Decrease quantity"
        disabled={value <= min}
        onClick={() => onChange(Math.max(min, value - 1))}
        className={`${side} flex items-center justify-center rounded-lg text-on-surface-variant transition-colors hover:bg-surface-container hover:text-on-surface active:scale-90 disabled:opacity-30`}
      >
        <Icon name="remove" className="text-[18px]" />
      </button>

      <span className="tnum w-8 text-center text-[15px] font-bold text-on-surface" aria-live="polite">
        {value}
      </span>

      <button
        type="button"
        aria-label="Increase quantity"
        onClick={() => onChange(value + 1)}
        className={`${side} flex items-center justify-center rounded-lg text-on-surface-variant transition-colors hover:bg-surface-container hover:text-on-surface active:scale-90`}
      >
        <Icon name="add" className="text-[18px]" />
      </button>
    </div>
  );
}

const STATUS_STYLES: Record<OrderStatus, string> = {
  Draft: 'bg-surface-container text-on-surface-variant',
  Held: 'bg-amber-tint text-amber-warn',
  SentToCashier: 'bg-brand-tint text-brand',
  Quote: 'bg-surface-container text-on-surface-variant',
  Completed: 'bg-brand-tint text-brand',
  Cancelled: 'bg-error-container text-error',
};

export function StatusPill({ status }: { status: OrderStatus }) {
  return (
    <span className={`rounded-full px-2.5 py-1 text-[11px] font-semibold ${STATUS_STYLES[status]}`}>
      {humanise(status)}
    </span>
  );
}

export function Banner({
  tone = 'error',
  icon,
  children,
  onDismiss,
}: {
  tone?: 'error' | 'warn' | 'info';
  icon: string;
  children: ReactNode;
  onDismiss?: () => void;
}) {
  const palette = {
    error: 'bg-error-container text-on-error-container',
    warn: 'bg-amber-tint text-amber-warn',
    info: 'bg-surface-container text-on-surface-variant',
  }[tone];

  return (
    <div className={`flex items-center gap-2 rounded-xl px-3.5 py-2.5 text-[13px] font-medium ${palette}`} role="alert">
      <Icon name={icon} className="text-[18px]" />
      <span className="flex-1">{children}</span>
      {onDismiss && (
        <button type="button" onClick={onDismiss} aria-label="Dismiss" className="opacity-60 hover:opacity-100">
          <Icon name="close" className="text-[16px]" />
        </button>
      )}
    </div>
  );
}

export function Spinner({ label = 'Loading' }: { label?: string }) {
  return (
    <div className="flex items-center justify-center gap-3 py-12 text-[13px] text-outline" role="status">
      <span className="h-4 w-4 animate-spin rounded-full border-2 border-outline-variant border-t-brand" />
      {label}
    </div>
  );
}

export function EmptyState({ icon, title, hint }: { icon: string; title: string; hint?: string }) {
  return (
    <div className="flex flex-col items-center justify-center gap-2 py-14 text-center">
      <Icon name={icon} className="text-[34px] text-outline-variant" />
      <div className="font-serif text-[18px] text-on-surface">{title}</div>
      {hint && <div className="max-w-[320px] text-[13px] text-outline">{hint}</div>}
    </div>
  );
}

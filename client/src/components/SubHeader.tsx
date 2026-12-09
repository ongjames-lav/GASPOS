import { BrandMark, Icon } from './ui';

/** Top bar for screens that are not part of the main tabbed shell. */
export function SubHeader({
  title,
  subtitle,
  onClose,
  closeLabel = 'Close',
}: {
  title?: string;
  subtitle?: string;
  onClose: () => void;
  closeLabel?: string;
}) {
  return (
    <header className="sticky top-0 z-40 flex items-center gap-4 border-b border-outline-variant/30 bg-white/85 px-6 py-3 backdrop-blur-md">
      <BrandMark />

      {title && (
        <div className="border-l border-surface-container-highest pl-4">
          <div className="text-[15px] font-semibold text-on-surface">{title}</div>
          {subtitle && <div className="text-[12px] text-outline">{subtitle}</div>}
        </div>
      )}

      <button
        type="button"
        onClick={onClose}
        aria-label={closeLabel}
        className="ml-auto flex h-11 w-11 items-center justify-center rounded-xl bg-surface-container-low text-on-surface-variant transition-colors hover:bg-surface-container hover:text-on-surface"
      >
        <Icon name="close" className="text-[20px]" />
      </button>
    </header>
  );
}

import { Overlay } from './Overlay';

/** A yes/no prompt in the app's own look, replacing the browser's native confirm(). */
export function ConfirmDialog({
  title,
  message,
  confirmLabel = 'Confirm',
  tone = 'brand',
  onConfirm,
  onCancel,
}: {
  title: string;
  message: string;
  confirmLabel?: string;
  tone?: 'brand' | 'danger';
  onConfirm: () => void;
  onCancel: () => void;
}) {
  return (
    <Overlay onClose={onCancel} className="items-center justify-center">
      <div className="w-[360px] max-w-[calc(100%-1.5rem)] rounded-2xl bg-white p-6 shadow-2xl">
        <h2 className="font-serif text-[18px] text-on-surface">{title}</h2>
        <p className="mt-1.5 text-[14px] text-outline">{message}</p>

        <div className="mt-6 flex gap-3">
          <button
            type="button"
            onClick={onCancel}
            className="h-11 flex-1 rounded-xl border border-outline-variant text-[14px] font-medium text-on-surface transition-colors hover:bg-surface-container-low"
          >
            Cancel
          </button>
          <button
            type="button"
            onClick={onConfirm}
            className={`h-11 flex-1 rounded-xl text-[14px] font-semibold text-white transition-colors ${
              tone === 'danger' ? 'bg-error hover:bg-on-error-container' : 'bg-brand hover:bg-brand-hover'
            }`}
          >
            {confirmLabel}
          </button>
        </div>
      </div>
    </Overlay>
  );
}

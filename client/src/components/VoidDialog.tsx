import { useState } from 'react';
import { errorMessage } from '../api';
import { DialogShell } from './TillDialogs';

/** A void needs a reason and a supervisor's PIN (RMO 24-2023). `onVoid` does the call; an error it throws is shown here. */
export function VoidDialog({
  title,
  message,
  onVoid,
  onClose,
}: {
  title: string;
  message: string;
  onVoid: (pin: string, reason: string) => Promise<void>;
  onClose: () => void;
}) {
  const [reason, setReason] = useState('');
  const [pin, setPin] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await onVoid(pin, reason.trim());
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  const field = 'h-[52px] rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';

  return (
    <DialogShell
      title={title}
      onClose={onClose}
      error={error}
      footer={
        <button
          type="button"
          disabled={busy || reason.trim() === '' || pin.length < 4}
          onClick={() => void submit()}
          className="h-[52px] w-full rounded-xl bg-error text-[15px] font-semibold text-white disabled:opacity-50"
        >
          Void
        </button>
      }
    >
      <p className="text-[13px] text-on-surface-variant">{message}</p>
      <label className="flex flex-shrink-0 flex-col gap-1">
        <span className="text-[13px] font-medium text-on-surface">Reason</span>
        <input value={reason} maxLength={250} onChange={(e) => setReason(e.target.value)} placeholder="e.g. Wrong item rung up" className={field} />
      </label>
      <label className="flex flex-shrink-0 flex-col gap-1">
        <span className="text-[13px] font-medium text-on-surface">Supervisor PIN</span>
        <input
          type="password"
          inputMode="numeric"
          autoComplete="off"
          maxLength={4}
          value={pin}
          onChange={(e) => setPin(e.target.value.replace(/\D/g, ''))}
          className={`tnum ${field}`}
        />
      </label>
    </DialogShell>
  );
}

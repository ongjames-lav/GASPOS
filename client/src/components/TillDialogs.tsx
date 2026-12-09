import { useState } from 'react';
import type { ReactNode } from 'react';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { formatMoney } from '../format';
import { Overlay } from './Overlay';
import { ConfirmDialog } from './ConfirmDialog';
import { Icon, Banner, Spinner } from './ui';
import type { ShiftReading } from '../types';

export const money = (value: string): number => {
  const parsed = Number(value);

  return Number.isFinite(parsed) ? parsed : 0;
};


/** A plain labelled number input, the shape every till dialog below needs once. */
export function MoneyField({
  label,
  value,
  onChange,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <label className="flex flex-col gap-1">
      <span className="text-[13px] font-medium text-on-surface">{label}</span>
      <input
        type="number"
        inputMode="decimal"
        min="0"
        step="0.01"
        value={value}
        onChange={(event) => onChange(event.target.value)}
        className="tnum h-[52px] rounded-xl border border-outline-variant bg-white px-3 text-[16px] text-on-surface outline-none focus:border-brand"
      />
    </label>
  );
}

export function DialogShell({
  title,
  onClose,
  error,
  children,
  footer,
  width = 'w-[440px]',
}: {
  title: string;
  onClose: () => void;
  error?: string | null;
  children: ReactNode;
  footer: ReactNode;
  width?: string;
}) {
  return (
    <Overlay onClose={onClose} className="items-end justify-center pb-3 sm:items-center sm:pb-0">
      <div className={`flex ${width} max-h-[90dvh] max-w-[calc(100%-1.5rem)] flex-col rounded-[24px] bg-white shadow-2xl`}>
        <div className="flex flex-shrink-0 items-center justify-between gap-4 px-6 pb-4 pt-6 sm:px-8 sm:pt-8">
          <h2 className="font-serif text-[18px] text-on-surface">{title}</h2>
          <button type="button" onClick={onClose} aria-label="Close" className="text-outline hover:text-on-surface">
            <Icon name="close" className="text-[20px]" />
          </button>
        </div>
        <div className="flex min-h-0 flex-1 flex-col gap-5 overflow-y-auto px-6 pb-6 pt-2 sm:px-8 [&>*]:flex-shrink-0">
          {error && <Banner icon="error">{error}</Banner>}
          {children}
        </div>
        {footer && <div className="flex-shrink-0 border-t border-outline-variant/30 p-6 sm:px-8">{footer}</div>}
      </div>
    </Overlay>
  );
}


export function OpenTillDialog({ onClose, onOpened }: { onClose: () => void; onOpened: () => void }) {
  const [openingCash, setOpeningCash] = useState('0');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.openShift(money(openingCash));
      window.dispatchEvent(new Event('gaspos-shift-changed'));
      onOpened();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <DialogShell
      title="Open till"
      onClose={onClose}
      error={error}
      footer={
        <button
          type="button"
          disabled={busy}
          onClick={() => void submit()}
          className="h-[52px] rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50"
        >
          Open till
        </button>
      }
    >
      <MoneyField label="Starting cash count" value={openingCash} onChange={setOpeningCash} />
    </DialogShell>
  );
}

export function CashMovementDialog({
  shiftId,
  onClose,
  onDone,
}: {
  shiftId: number;
  onClose: () => void;
  onDone: () => void;
}) {
  const [type, setType] = useState<'CashIn' | 'CashOut'>('CashOut');
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.cashMovement(shiftId, type, money(amount), reason);
      onDone();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <DialogShell
      title="Cash in / out"
      onClose={onClose}
      error={error}
      footer={
        <button
          type="button"
          disabled={busy || money(amount) <= 0 || !reason.trim()}
          onClick={() => void submit()}
          className="h-[52px] rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50"
        >
          Record
        </button>
      }
    >
      <div className="grid grid-cols-2 gap-2">
        <button
          type="button"
          aria-pressed={type === 'CashIn'}
          onClick={() => setType('CashIn')}
          className={`h-11 rounded-xl text-[13px] font-medium ${type === 'CashIn' ? 'bg-brand text-white' : 'bg-surface-container-low text-on-surface-variant'}`}
        >
          Cash in
        </button>
        <button
          type="button"
          aria-pressed={type === 'CashOut'}
          onClick={() => setType('CashOut')}
          className={`h-11 rounded-xl text-[13px] font-medium ${type === 'CashOut' ? 'bg-brand text-white' : 'bg-surface-container-low text-on-surface-variant'}`}
        >
          Cash out
        </button>
      </div>
      <MoneyField label="Amount" value={amount} onChange={setAmount} />
      <label className="flex flex-col gap-1">
        <span className="text-[13px] font-medium text-on-surface">Reason</span>
        <input
          value={reason}
          onChange={(event) => setReason(event.target.value)}
          placeholder="e.g. Change fund drop to safe"
          className="h-[52px] rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand"
        />
      </label>
    </DialogShell>
  );
}

function ReadingRows({ reading }: { reading: ShiftReading }) {
  return (
    <div className="flex flex-col gap-1.5 rounded-2xl bg-surface-container-low p-4">
      <Row label="Transactions" value={String(reading.transactionCount)} />
      <Row label="Cash sales" value={formatMoney(reading.cashSales)} />
      <Row label="Non-cash sales" value={formatMoney(reading.nonCashSales)} />
      {reading.cashRefunds > 0 && <Row label="Cash refunds" value={`-${formatMoney(reading.cashRefunds)}`} accent />}
      {reading.deposits > 0 && <Row label="Unapplied deposits" value={formatMoney(reading.deposits)} muted />}
      <Row label="Cash in" value={formatMoney(reading.cashIn)} />
      <Row label="Cash out" value={formatMoney(reading.cashOut)} />
      <div className="my-1 h-px bg-outline-variant/30" />
      <Row label="Opening cash" value={formatMoney(reading.openingCash)} />
      <Row label="Expected cash" value={formatMoney(reading.expectedCash)} strong />
    </div>
  );
}

export function XReadingDialog({ shiftId, onClose }: { shiftId: number; onClose: () => void }) {
  const reading = useAsync<ShiftReading>(() => api.xReading(shiftId), `x-reading:${shiftId}`);

  return (
    <DialogShell title="X-reading" onClose={onClose} error={reading.error} footer={<></>}>
      {reading.loading && <Spinner label="Reading the till" />}
      {reading.data && <ReadingRows reading={reading.data} />}
    </DialogShell>
  );
}

/** Closing the till at the end of a shift is the X-reading; the business day is closed by EndOfDayDialog. */
export function CloseShiftDialog({
  shiftId,
  onClose,
  onClosed,
}: {
  shiftId: number;
  onClose: () => void;
  onClosed: () => void;
}) {
  const reading = useAsync<ShiftReading>(() => api.xReading(shiftId), `z-preview:${shiftId}`);
  const [actualCash, setActualCash] = useState('');
  const [closingReason, setClosingReason] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const variance = money(actualCash) - (reading.data?.expectedCash ?? 0);
  const hasVariance = actualCash !== '' && Math.round(variance * 100) !== 0;
  // A count far from what the till should hold is usually a typing slip; the day's figures cannot be changed afterwards.
  const far = actualCash !== '' && Math.abs(variance) > Math.max(500, 0.1 * (reading.data?.expectedCash ?? 0));

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.closeShift(shiftId, money(actualCash), hasVariance ? closingReason.trim() : undefined);
      window.dispatchEvent(new Event('gaspos-shift-changed'));
      onClosed();
    } catch (caught) {
      setError(errorMessage(caught));
      setConfirming(false);
    } finally {
      setBusy(false);
    }
  };

  if (confirming) {
    return (
      <ConfirmDialog
        title={far ? 'Check the count' : 'Close the till?'}
        message={`Counted ${formatMoney(money(actualCash))} against an expected ${formatMoney(reading.data?.expectedCash ?? 0)}, a variance of ${formatMoney(variance)}.${far ? ' That is far from what the till should hold: check the amount before closing.' : ''} This closes the shift (X-reading) and cannot be undone.`}
        confirmLabel="Close till"
        tone="danger"
        onConfirm={() => void submit()}
        onCancel={() => setConfirming(false)}
      />
    );
  }

  return (
    <DialogShell
      title="Close till (X-reading)"
      onClose={onClose}
      error={error}
      footer={
        <button
          type="button"
          disabled={busy || !reading.data || money(actualCash) < 0 || actualCash === '' || (hasVariance && !closingReason.trim())}
          onClick={() => setConfirming(true)}
          className="h-[52px] rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50"
        >
          Count and close
        </button>
      }
    >
      {reading.loading && <Spinner label="Reading the till" />}
      {reading.data && <ReadingRows reading={reading.data} />}
      <MoneyField label="Actual cash counted" value={actualCash} onChange={setActualCash} />
      {hasVariance && (
        <label className="flex flex-col gap-1">
          <span className="text-[13px] font-medium text-on-surface">Reason for cash difference <span className="text-error">*</span></span>
          <textarea
            required
            maxLength={500}
            rows={3}
            value={closingReason}
            onChange={(event) => setClosingReason(event.target.value)}
            placeholder="Explain the shortage or overage and any action taken."
            className="rounded-xl border border-outline-variant bg-white px-3 py-2 text-[14px] text-on-surface outline-none focus:border-brand"
          />
        </label>
      )}
      {far && (
        <Banner tone="warn" icon="warning">
          {formatMoney(money(actualCash))} is {formatMoney(Math.abs(variance))} {variance > 0 ? 'more' : 'less'} than expected. Check the count; it cannot be changed after closing.
        </Banner>
      )}
    </DialogShell>
  );
}

/** The end-of-day Z-reading: closes the business day for this terminal. Nothing more is recorded for that date after it. */
export function EndOfDayDialog({ onClose, onDone }: { onClose: () => void; onDone: (id: number) => void }) {
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [remarks, setRemarks] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      const z = await api.endOfDay({ manualInvoiceFrom: from, manualInvoiceTo: to, remarks });
      onDone(z.id);
    } catch (caught) {
      setError(errorMessage(caught));
      setConfirming(false);
    } finally {
      setBusy(false);
    }
  };

  if (confirming) {
    return (
      <ConfirmDialog
        title="Do the end-of-day Z-reading?"
        message="This closes today's business day. No sale, return or new till is possible for today after it, and it cannot be undone."
        confirmLabel="Z-reading"
        tone="danger"
        onConfirm={() => void submit()}
        onCancel={() => setConfirming(false)}
      />
    );
  }

  const field = (label: string, value: string, set: (v: string) => void, hint?: string) => (
    <label className="flex flex-col gap-1">
      <span className="text-[13px] font-medium text-on-surface">{label}</span>
      <input
        value={value}
        onChange={(event) => set(event.target.value)}
        placeholder={hint}
        className="h-[52px] rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand"
      />
    </label>
  );

  return (
    <DialogShell
      title="End-of-day Z-reading"
      onClose={onClose}
      error={error}
      footer={
        <button
          type="button"
          disabled={busy}
          onClick={() => setConfirming(true)}
          className="h-[52px] rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50"
        >
          Continue
        </button>
      }
    >
      <p className="text-[13px] text-on-surface-variant">Sales invoices written by hand today (if any), for the BIR summary.</p>
      <div className="grid grid-cols-2 gap-2">
        {field('Manual invoice from', from, setFrom)}
        {field('to', to, setTo)}
      </div>
      {field('Remarks', remarks, setRemarks)}
    </DialogShell>
  );
}

export function Row({
  label,
  value,
  strong = false,
  muted = false,
  accent = false,
}: {
  label: string;
  value: string;
  strong?: boolean;
  muted?: boolean;
  accent?: boolean;
}) {
  return (
    <div className="flex items-center justify-between text-[14px]">
      <span className={muted ? 'text-outline' : 'text-on-surface-variant'}>{label}</span>
      <span
        className={`tnum ${strong ? 'text-[16px] font-bold' : ''} ${
          accent ? 'text-brand' : muted ? 'text-outline' : 'text-on-surface'
        }`}
      >
        {value}
      </span>
    </div>
  );
}

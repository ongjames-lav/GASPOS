import { useEffect, useRef, useState } from 'react';
import { formatMoney } from '../format';
import { DialogShell, Row, money } from './TillDialogs';
import { Icon, Spinner } from './ui';
import type { OrderDetail, TenderDetails, TenderMethod, TenderSetup } from '../types';

type Entry = { value: TenderMethod; name?: string; label: string; icon: string };

const METHODS: Entry[] = [
  { value: 'Cash', label: 'Cash', icon: 'payments' },
  { value: 'Card', label: 'Card', icon: 'credit_card' },
  { value: 'GCash', label: 'GCash', icon: 'account_balance_wallet' },
  { value: 'Maya', label: 'Maya', icon: 'smartphone' },
];

/** Today on this device, as a date input wants it. */
const today = () => {
  const now = new Date();
  return new Date(now.getTime() - now.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
};

/** Keeps what was typed or tapped a money amount: digits, one point, at most 2 decimals. */
const clean = (raw: string): string => {
  const [whole, ...rest] = raw.replace(/[^\d.]/g, '').split('.');
  const digits = whole.replace(/^0+(?=\d)/, '');
  return rest.length ? `${digits || '0'}.${rest.join('').slice(0, 2)}` : digits;
};

/** The notes a customer is likely to hand over: the next round figures above the amount due. */
const suggestions = (balance: number): number[] =>
  [...new Set([100, 500, 1000, 2000].map((step) => Math.ceil(balance / step) * step))].filter((v) => v > balance).slice(0, 3);

/**
 * The whole payment as one popup. Pick how the customer pays, enter one amount, press Enter (or the
 * big button). The amount is selected on open, so for an exact payment Enter alone is enough; the
 * keypad is for touch, the keyboard works too.
 */
export function PaymentDialog({
  order,
  busy,
  error,
  onCancel,
  onPay,
  points = null,
  tenders = [],
}: {
  order: OrderDetail;
  busy: boolean;
  error: string | null;
  onCancel: () => void;
  onPay: (method: TenderMethod, amount: number, tendered: number | undefined, details: TenderDetails) => void;
  /** The customer's points and what one is worth; null for a walk-in or with points off. */
  points?: { balance: number; value: number } | null;
  /** Card, GCash, Maya and added payment methods (Maintenance > Payment methods); a switched-off one is not offered. */
  tenders?: TenderSetup[];
}) {
  const balance = order.balance;
  // The most the points can pay: whole points only, never more than is owed.
  const pointsMax = points ? Math.floor(Math.min(points.balance * points.value, balance) / points.value) * points.value : 0;
  const setupOf = (m: TenderMethod, name?: string) => tenders.find((t) => t.method === m && (t.name ?? undefined) === name);
  const offered: Entry[] = [
    ...METHODS.filter((m) => setupOf(m.value)?.enabled !== false),
    ...tenders.filter((t) => t.method === 'Other' && t.enabled).map((t) => ({ value: 'Other' as TenderMethod, name: t.name!, label: t.name!, icon: 'receipt_long' })),
  ];
  const methods: Entry[] = pointsMax > 0 ? [...offered, { value: 'Points', label: `${points!.balance} pts`, icon: 'loyalty' }] : offered;
  const [method, setMethod] = useState<TenderMethod>('Cash');
  const [typeName, setTypeName] = useState<string | undefined>(undefined);
  const [value, setValue] = useState(balance.toFixed(2));
  // True until the amount is edited: the first keypad tap replaces it instead of appending to it.
  const [fresh, setFresh] = useState(true);
  const input = useRef<HTMLInputElement>(null);
  const [reference, setReference] = useState('');
  const [bank, setBank] = useState('');
  const [paidOn, setPaidOn] = useState(today);

  const reset = (to: TenderMethod = method) => {
    setValue((to === 'Points' ? pointsMax : balance).toFixed(2));
    setFresh(true);
  };

  // A partial payment reopens this dialog against a smaller balance: start again from it. After points, the rest is
  // paid another way, so it goes back to cash.
  useEffect(() => {
    const next = method === 'Points' ? 'Cash' : method;
    setMethod(next);
    reset(next);
    setReference('');
    setBank('');
    input.current?.focus();
    input.current?.select();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [balance]);

  const cash = method === 'Cash';
  const typed = money(value);
  // Cash: the customer may hand over more than is due, and the extra comes back as change.
  const applied = cash ? Math.min(typed, balance) : typed;
  const change = cash ? Math.max(0, typed - balance) : 0;
  const remaining = Math.max(0, balance - applied);
  const open = order.summary.status === 'SentToCashier' || order.summary.status === 'Draft';
  const withinPoints = method !== 'Points' || (applied <= pointsMax && Number.isInteger(Math.round(applied * 100) / Math.round(points!.value * 100)));
  const setup = setupOf(method, typeName);
  const detailsDone = !setup || ((!setup.askReference || reference.trim() !== '') && (!setup.askBank || bank.trim() !== '') && (!setup.askDate || paidOn !== ''));
  const canPay = open && applied > 0 && applied <= balance && withinPoints && detailsDone && !busy;

  const submit = () => {
    if (canPay)
      onPay(method, applied, cash ? typed : undefined, {
        methodName: typeName,
        reference: setup?.askReference ? reference.trim() : undefined,
        bank: setup?.askBank ? bank.trim() : undefined,
        paidOn: setup?.askDate ? paidOn : undefined,
      });
  };
  const asks = setup && (setup.askReference || setup.askBank || setup.askDate);
  const onEnter = (event: React.KeyboardEvent) => {
    if (event.key === 'Enter') {
      event.preventDefault();
      submit();
    }
  };
  const detail = 'h-12 min-w-0 rounded-xl border border-outline-variant bg-white px-3 text-[15px] text-on-surface outline-none focus:border-brand';

  const edit = (next: string) => {
    setValue(clean(next));
    setFresh(false);
  };
  const tap = (digit: string) => {
    edit(fresh ? (digit === '.' ? '0.' : digit) : value + digit);
    input.current?.focus();
  };
  const pickMethod = (next: TenderMethod, name?: string) => {
    setMethod(next);
    setTypeName(name);
    reset(next);
    input.current?.focus();
    input.current?.select();
  };

  const key = 'h-12 rounded-xl bg-surface-container-low text-[18px] font-semibold text-on-surface transition-colors hover:bg-surface-container active:bg-surface-container-high';
  const quick = 'h-11 flex-1 rounded-xl border border-outline-variant text-[14px] font-medium text-on-surface transition-colors hover:bg-surface-container-low';

  return (
    <DialogShell
      title="Take payment"
      onClose={busy ? () => undefined : onCancel}
      error={error}
      width="w-[420px]"
      footer={
        <div className="flex gap-2">
          <button
            type="button"
            onClick={onCancel}
            disabled={busy}
            className="h-[56px] flex-1 rounded-xl border border-outline-variant text-[15px] font-semibold text-on-surface-variant disabled:opacity-50"
          >
            Cancel
          </button>
          <button
            type="button"
            disabled={!canPay}
            onClick={submit}
            className="flex h-[56px] flex-[2] items-center justify-center gap-2 rounded-xl bg-brand text-[16px] font-semibold text-white disabled:opacity-50"
          >
            {busy ? <Spinner /> : <Icon name="point_of_sale" className="text-[20px]" />}
            Take {formatMoney(applied)}
          </button>
        </div>
      }
    >
      <div className="flex flex-col gap-1 border-b border-surface-container pb-3">
        <div className="flex items-center justify-between">
          <span className="font-serif text-[16px] text-on-surface">{order.summary.number}</span>
          <span className="text-[13px] text-outline">{order.summary.customer.name}</span>
        </div>
        <Row label="Total" value={formatMoney(order.summary.money.total)} muted />
        {order.paid > 0 && <Row label="Already paid" value={formatMoney(order.paid)} muted />}
        <Row label="To pay" value={formatMoney(balance)} strong accent />
      </div>

      <div role="radiogroup" aria-label="Pay with" className="grid gap-2" style={{ gridTemplateColumns: `repeat(${Math.min(methods.length, 4)}, minmax(0, 1fr))` }}>
        {methods.map((entry, index) => {
          const on = method === entry.value && typeName === entry.name;
          return (
            <button
              key={`${entry.value}:${entry.name ?? ''}`}
              type="button"
              role="radio"
              aria-checked={on}
              title={`${entry.label} (Alt+${index + 1})`}
              onClick={() => pickMethod(entry.value, entry.name)}
              className={`flex h-[52px] min-w-0 flex-col items-center justify-center gap-0.5 rounded-xl px-1 text-[12px] font-medium transition-colors ${
                on ? 'bg-brand text-white' : 'bg-surface-container-low text-on-surface-variant hover:bg-surface-container'
              }`}
            >
              <Icon name={entry.icon} className="text-[18px]" />
              <span className="max-w-full truncate">{entry.label}</span>
            </button>
          );
        })}
      </div>

      <label className="flex flex-col gap-1">
        <span className="text-[12px] font-semibold text-on-surface-variant">
          {cash ? 'Cash from customer' : method === 'Points' ? `Pay with points (up to ${formatMoney(pointsMax)})` : `Amount to charge to ${typeName ?? method}`}
        </span>
        <div className="flex h-14 items-center gap-2 rounded-xl border-2 border-brand bg-white px-3 focus-within:ring-2 focus-within:ring-brand/30">
          <span className="text-[18px] text-outline">{formatMoney(0).replace(/[\d.,\s]/g, '')}</span>
          <input
            ref={input}
            autoFocus
            inputMode="decimal"
            autoComplete="off"
            value={value}
            onFocus={(event) => event.currentTarget.select()}
            onChange={(event) => edit(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter') {
                event.preventDefault();
                submit();
              } else if (event.altKey && /^[1-9]$/.test(event.key) && methods[Number(event.key) - 1]) {
                event.preventDefault();
                pickMethod(methods[Number(event.key) - 1].value, methods[Number(event.key) - 1].name);
              }
            }}
            className="tnum min-w-0 flex-1 border-0 bg-transparent text-[22px] font-semibold text-on-surface outline-none"
          />
        </div>
      </label>

      <div className="flex items-center gap-2">
        <button type="button" onClick={() => { reset(); input.current?.focus(); input.current?.select(); }} className={quick}>
          Exact
        </button>
        {order.advance && order.paid === 0 && (
          <button
            type="button"
            onClick={() => { setValue((Math.round(balance * 50) / 100).toFixed(2)); setFresh(true); input.current?.focus(); input.current?.select(); }}
            className={quick}
          >
            50%
          </button>
        )}
        {cash &&
          suggestions(balance).map((amount) => (
            <button key={amount} type="button" onClick={() => { setValue(amount.toFixed(2)); setFresh(true); input.current?.focus(); }} className={`${quick} tnum`}>
              {formatMoney(amount).replace(/\.00$/, '')}
            </button>
          ))}
      </div>

      <div className="flex items-center justify-between text-[14px]">
        {cash ? (
          <span className="text-on-surface-variant">
            Change <strong className="tnum text-[18px] text-on-surface">{formatMoney(change)}</strong>
          </span>
        ) : (
          <span />
        )}
        {remaining > 0 && applied > 0 && (
          <span className="text-on-surface-variant">
            Still to pay <strong className="tnum text-on-surface">{formatMoney(remaining)}</strong>
          </span>
        )}
      </div>

      {asks && (
        <div className="grid grid-cols-2 gap-2">
          {setup.askReference && (
            <label className={`flex flex-col gap-1 ${setup.askBank || !setup.askDate ? 'col-span-2' : ''}`}>
              <span className="text-[12px] font-semibold text-on-surface-variant">Transaction reference #</span>
              <input value={reference} onChange={(e) => setReference(e.target.value)} onKeyDown={onEnter} maxLength={60} autoComplete="off" className={detail} />
            </label>
          )}
          {setup.askBank && (
            <label className={`flex flex-col gap-1 ${setup.askDate ? '' : 'col-span-2'}`}>
              <span className="text-[12px] font-semibold text-on-surface-variant">Bank / card</span>
              <input value={bank} onChange={(e) => setBank(e.target.value)} onKeyDown={onEnter} maxLength={60} placeholder="BDO Visa" className={detail} />
            </label>
          )}
          {setup.askDate && (
            <label className={`flex flex-col gap-1 ${setup.askReference || setup.askBank ? '' : 'col-span-2'}`}>
              <span className="text-[12px] font-semibold text-on-surface-variant">Date</span>
              <input type="date" value={paidOn} max={today()} onChange={(e) => setPaidOn(e.target.value)} onKeyDown={onEnter} className={`${detail} tnum`} />
            </label>
          )}
        </div>
      )}

      {/* The keypad gives way to the details: card and e-wallet amounts are usually the exact balance. */}
      <div className={`grid grid-cols-4 gap-2 ${asks ? 'hidden' : ''}`}>
        {['1', '2', '3', '4', '5', '6', '7', '8', '9'].map((digit) => (
          <button key={digit} type="button" onClick={() => tap(digit)} className={key}>
            {digit}
          </button>
        ))}
        <button type="button" onClick={() => tap('.')} className={key}>
          .
        </button>
        <button type="button" onClick={() => tap('0')} className={key}>
          0
        </button>
        <button
          type="button"
          aria-label="Backspace"
          onClick={() => {
            edit(fresh ? '' : value.slice(0, -1));
            input.current?.focus();
          }}
          className={`${key} flex items-center justify-center`}
        >
          <Icon name="backspace" className="text-[18px]" />
        </button>
      </div>
    </DialogShell>
  );
}

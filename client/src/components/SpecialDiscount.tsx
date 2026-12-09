import { useState } from 'react';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { Overlay } from './Overlay';
import { Banner, Chip } from './ui';
import type { OrderDetail } from '../types';

/**
 * The statutory discount on an order (SC, PWD ...): claim it with the holder's name and ID, or take it off.
 * The server prices it and gives the holder this or the other deals, whichever is worth more.
 */
export function SpecialDiscountField({ order, onChanged }: { order: OrderDetail; onChanged: (order: OrderDetail) => void }) {
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const special = order.special;

  const remove = async () => {
    setBusy(true);
    setError(null);
    try {
      onChanged(await api.setSpecial(order.summary.number, { code: null }));
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="flex flex-col gap-1">
      {special ? (
        <div className="flex items-center gap-2 text-[13px]">
          <span className="min-w-0 flex-1 truncate">
            <span className="font-medium text-brand">{special.code}</span>{' '}
            <span className="text-on-surface-variant">
              {special.holderName} · {special.holderIdNumber}
            </span>
          </span>
          <button type="button" disabled={busy} onClick={() => void remove()} className="h-11 px-2 font-medium text-on-surface-variant">
            Remove
          </button>
        </div>
      ) : (
        <button
          type="button"
          onClick={() => setOpen(true)}
          className="h-11 rounded-xl border border-outline-variant text-[14px] font-medium text-on-surface hover:bg-surface-container-low"
        >
          SC / PWD discount
        </button>
      )}
      {special && special.discount === 0 && (
        <p className="text-[12px] text-outline">The promotion is worth more, so no {special.code} discount applies.</p>
      )}
      {error && <Banner icon="error">{error}</Banner>}
      {open && (
        <ClaimDialog
          order={order}
          onClose={() => setOpen(false)}
          onClaimed={(next) => {
            setOpen(false);
            onChanged(next);
          }}
        />
      )}
    </div>
  );
}

function ClaimDialog({ order, onClose, onClaimed }: { order: OrderDetail; onClose: () => void; onClaimed: (order: OrderDetail) => void }) {
  const types = useAsync(() => api.specialDiscounts(), 'special-discounts');
  const active = (types.data ?? []).filter((t) => t.isActive);
  const [code, setCode] = useState<string | null>(null);
  const [holderName, setHolderName] = useState('');
  const [holderIdNumber, setHolderIdNumber] = useState('');
  const [holderTin, setHolderTin] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const chosen = code ?? active[0]?.code ?? null;
  const ready = chosen !== null && holderName.trim() !== '' && holderIdNumber.trim() !== '';
  const input = 'h-12 rounded-xl border border-outline-variant bg-white px-3 text-[15px] text-on-surface outline-none focus:border-brand';

  const apply = async () => {
    setBusy(true);
    setError(null);
    try {
      onClaimed(await api.setSpecial(order.summary.number, { code: chosen, holderName, holderIdNumber, holderTin }));
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  return (
    <Overlay onClose={onClose} className="items-center justify-center">
      <div className="flex w-[440px] max-w-[calc(100%-1.5rem)] flex-col gap-4 rounded-2xl bg-white p-6 shadow-2xl">
        <h2 className="font-serif text-[20px] text-on-surface">Statutory discount</h2>
        {types.error && <Banner icon="error">{types.error}</Banner>}
        {types.data && active.length === 0 && <Banner icon="info">No discount types are set up. Add them under Maintenance → Discounts.</Banner>}
        <div className="flex flex-wrap gap-2">
          {active.map((t) => (
            <Chip key={t.code} active={t.code === chosen} onClick={() => setCode(t.code)}>
              {t.code} · {t.percent}%
            </Chip>
          ))}
        </div>
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          Name on the ID
          <input value={holderName} onChange={(e) => setHolderName(e.target.value)} className={input} autoFocus />
        </label>
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          ID number
          <input value={holderIdNumber} onChange={(e) => setHolderIdNumber(e.target.value)} className={input} />
        </label>
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          TIN (optional)
          <input value={holderTin} onChange={(e) => setHolderTin(e.target.value)} className={input} />
        </label>
        {error && <Banner icon="error">{error}</Banner>}
        <div className="flex gap-3">
          <button type="button" onClick={onClose} className="h-12 flex-1 rounded-xl border border-outline-variant text-[14px] font-medium text-on-surface">
            Cancel
          </button>
          <button
            type="button"
            disabled={!ready || busy}
            onClick={() => void apply()}
            className="h-12 flex-1 rounded-xl bg-brand text-[14px] font-semibold text-white disabled:opacity-50"
          >
            Apply
          </button>
        </div>
      </div>
    </Overlay>
  );
}

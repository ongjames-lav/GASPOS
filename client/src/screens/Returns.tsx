import { useState } from 'react';
import { api, ApiError, errorMessage } from '../api';
import { formatMoney, dateOnly } from '../format';
import { AppHeader } from '../components/AppHeader';
import { Overlay } from '../components/Overlay';
import { Icon, Banner, Spinner, EmptyState, QuantityStepper, Segmented } from '../components/ui';
import type { ResolutionChannel, ReturnClaim, ReturnSource } from '../types';

const REASONS = [
  'Defective (Driver / Flicker)',
  'Wrong item delivered',
  'Changed mind',
  'Damaged in transit',
];

const RESOLUTIONS: { value: ResolutionChannel; label: string; icon: string }[] = [
  { value: 'StoreCredit', label: 'Store credit', icon: 'loyalty' },
  { value: 'CashRefund', label: 'Cash refund', icon: 'payments' },
  { value: 'OriginalMethod', label: 'Original method', icon: 'credit_card' },
];

interface LineChoice {
  checked: boolean;
  quantity: number;
  reason: string;
}

export function Returns() {
  const [receiptInput, setReceiptInput] = useState('REC-2024-8492');
  const [source, setSource] = useState<ReturnSource | null>(null);
  const [loading, setLoading] = useState(false);
  const [lookupError, setLookupError] = useState<string | null>(null);

  const [selection, setSelection] = useState<Record<number, LineChoice>>({});
  const [resolution, setResolution] = useState<ResolutionChannel>('StoreCredit');
  const [notes, setNotes] = useState('');

  const [claim, setClaim] = useState<ReturnClaim | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);

  const [pinOpen, setPinOpen] = useState(false);
  const [pin, setPin] = useState('');
  const [pinError, setPinError] = useState<string | null>(null);
  const [approving, setApproving] = useState(false);

  const lookup = async (value: string) => {
    if (!value.trim()) return;

    setLoading(true);
    setLookupError(null);
    setClaim(null);
    setSubmitError(null);

    try {
      const found = await api.receipt(value.trim());
      setSource(found);

      const initial: Record<number, LineChoice> = {};
      for (const line of found.lines) {
        initial[line.orderLineId] = { checked: false, quantity: 1, reason: REASONS[0] };
      }
      setSelection(initial);
    } catch (caught) {
      setSource(null);
      setLookupError(
        caught instanceof ApiError && caught.status === 404
          ? 'No receipt found for that reference.'
          : errorMessage(caught),
      );
    } finally {
      setLoading(false);
    }
  };

  const picked = (source?.lines ?? []).filter((line) => selection[line.orderLineId]?.checked);

  const gross = picked.reduce(
    (total, line) => total + (selection[line.orderLineId]?.quantity ?? 0) * line.unitPrice,
    0,
  );
  const tradePercent = source?.tradeDiscountPercent ?? 0;
  const reversal = Math.round(gross * tradePercent) / 100;
  const refund = Math.round((gross - reversal) * 100) / 100;

  const update = (orderLineId: number, patch: Partial<LineChoice>) => {
    setSelection((current) => ({
      ...current,
      [orderLineId]: { ...current[orderLineId], ...patch },
    }));
  };

  const submit = async () => {
    if (!source || picked.length === 0) return;

    setSubmitting(true);
    setSubmitError(null);

    try {
      const created = await api.createReturn({
        orderNumber: source.orderNumber,
        lines: picked.map((line) => ({
          orderLineId: line.orderLineId,
          quantity: selection[line.orderLineId].quantity,
          reason: selection[line.orderLineId].reason,
        })),
        resolution,
        inspectionNotes: notes.trim(),
      });

      setClaim(created);
      setPinOpen(true);
    } catch (caught) {
      setSubmitError(errorMessage(caught));
    } finally {
      setSubmitting(false);
    }
  };

  const approve = async () => {
    if (!claim) return;

    setApproving(true);
    setPinError(null);

    try {
      const approved = await api.approveReturn(claim.number, pin);
      setClaim(approved);
      setPinOpen(false);
      setPin('');
    } catch (caught) {
      setPinError(errorMessage(caught));
    } finally {
      setApproving(false);
    }
  };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />

      <main className="mx-auto flex w-full max-w-[1100px] flex-1 flex-col gap-4 px-6 py-5">
        <div>
          <h1 className="font-serif text-[24px] text-on-surface">Returns & exchanges</h1>
          <p className="text-[13px] text-outline">
            Look up a receipt, log the bench-test inspection and raise the refund claim.
          </p>
        </div>

        <div className="flex items-center gap-2">
          <div className="flex h-14 flex-1 items-center gap-2 rounded-xl bg-white px-4 shadow-sm">
            <Icon name="qr_code_scanner" className="text-[22px] text-outline" />
            <input
              value={receiptInput}
              onChange={(event) => setReceiptInput(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === 'Enter') void lookup(receiptInput);
              }}
              placeholder="Receipt or QR reference, e.g. REC-2024-8492"
              aria-label="Receipt reference"
              className="min-w-0 flex-1 border-0 bg-transparent text-[15px] outline-none placeholder:text-outline"
            />
          </div>

          <button
            type="button"
            onClick={() => void lookup(receiptInput)}
            disabled={loading}
            className="flex h-14 items-center gap-2 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white shadow-action hover:bg-brand-dark disabled:opacity-60"
          >
            <Icon name={loading ? 'sync' : 'manage_search'} className={`text-[20px] ${loading ? 'animate-spin' : ''}`} />
            Lookup receipt
          </button>
        </div>

        {lookupError && <Banner icon="error">{lookupError}</Banner>}

        {!source && !loading && !lookupError && (
          <EmptyState
            icon="receipt_long"
            title="Scan or type a receipt reference"
            hint="Seeded example: REC-2024-8492, issued to Arch. Sofia Ramos five days ago and inside the seven-day window."
          />
        )}

        {source && (
          <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
            <div className="flex flex-col gap-3 lg:col-span-7">
              <div className="rounded-[20px] bg-white p-5 shadow-tile sm:p-8">
                <div className="flex items-start justify-between">
                  <div>
                    <div className="flex items-center gap-2">
                      <Icon name="verified" className="text-[18px] text-brand" />
                      <span className="text-[14px] font-semibold text-on-surface">{source.receiptNumber}</span>
                    </div>
                    <div className="mt-0.5 text-[12px] text-outline">
                      Issued {dateOnly(source.issuedAt)} • {source.customerName}
                      {source.tradeDiscountPercent > 0 ? ` (${source.tradeDiscountPercent}% trade)` : ''}
                    </div>
                    <div className="text-[12px] text-outline">
                      {source.branchName} · Transaction {source.orderNumber}
                    </div>
                  </div>

                  <span
                    className={`flex items-center gap-1.5 rounded-full px-3 py-1.5 text-[11px] font-semibold ${
                      source.eligible ? 'bg-brand-tint text-brand' : 'bg-error-container text-error'
                    }`}
                  >
                    <Icon name="schedule" className="text-[14px]" />
                    {source.eligible
                      ? `Eligible: ${source.daysRemaining} day${source.daysRemaining === 1 ? '' : 's'} remaining`
                      : 'Outside the 7-day policy'}
                  </span>
                </div>
              </div>

              <div className="flex flex-col gap-2">
                <div className="flex items-center justify-between">
                  <span className="text-[12px] font-semibold text-outline">
                    Select items for return
                  </span>
                  <span className="text-[12px] text-outline">{picked.length} of {source.lines.length} selected</span>
                </div>

                {source.lines.map((line) => {
                  const choice = selection[line.orderLineId];
                  const eligible = line.purchasedQuantity - line.alreadyReturnedQuantity;
                  const disabled = eligible <= 0 || !source.eligible;

                  return (
                    <div
                      key={line.orderLineId}
                      className={`rounded-2xl bg-white p-3.5 shadow-tile transition-opacity ${
                        disabled ? 'opacity-50' : ''
                      } ${choice?.checked ? 'ring-1 ring-brand/40' : ''}`}
                    >
                      <div className="flex items-start gap-3">
                        <button
                          type="button"
                          disabled={disabled}
                          onClick={() => update(line.orderLineId, { checked: !choice?.checked })}
                          aria-pressed={choice?.checked}
                          aria-label={`Select ${line.name}`}
                          className={`mt-0.5 flex h-6 w-6 flex-shrink-0 items-center justify-center rounded-md border transition-colors ${
                            choice?.checked
                              ? 'border-brand bg-brand text-white'
                              : 'border-outline-variant bg-white text-transparent'
                          }`}
                        >
                          <Icon name="check" className="text-[16px]" />
                        </button>

                        <div className="min-w-0 flex-1">
                          <div className="flex items-baseline justify-between gap-2">
                            <span className="truncate text-[14px] font-semibold text-on-surface">{line.name}</span>
                            <span className="tnum text-[14px] font-semibold text-on-surface">
                              {formatMoney(line.unitPrice)}
                            </span>
                          </div>
                          <div className="text-[12px] text-outline">
                            SKU: {line.sku} • {line.details}
                          </div>
                          <div className="text-[11px] text-outline">
                            Purchased {line.purchasedQuantity}
                            {line.alreadyReturnedQuantity > 0
                              ? ` • ${line.alreadyReturnedQuantity} already returned`
                              : ''}
                          </div>

                          {choice?.checked && eligible > 0 && (
                            <div className="mt-2.5 flex flex-col gap-2">
                              <div className="flex items-center gap-2">
                                <span className="text-[12px] text-outline">Qty to return</span>
                                <QuantityStepper
                                  value={choice.quantity}
                                  min={1}
                                  compact
                                  onChange={(next) =>
                                    update(line.orderLineId, { quantity: Math.min(eligible, next) })
                                  }
                                />
                                <span className="text-[11px] text-outline">of {eligible}</span>
                              </div>

                              <div className="flex flex-wrap gap-1.5">
                                {REASONS.map((reason) => (
                                  <button
                                    key={reason}
                                    type="button"
                                    onClick={() => update(line.orderLineId, { reason })}
                                    aria-pressed={choice.reason === reason}
                                    className={`rounded-lg px-2.5 py-1.5 text-[11px] font-medium transition-colors ${
                                      choice.reason === reason
                                        ? 'bg-brand-tint text-brand'
                                        : 'bg-surface-container text-on-surface-variant hover:bg-surface-container-high'
                                    }`}
                                  >
                                    {reason}
                                  </button>
                                ))}
                              </div>
                            </div>
                          )}

                          {eligible <= 0 && (
                            <div className="mt-1 text-[11px] font-medium text-error">Fully returned</div>
                          )}
                        </div>
                      </div>
                    </div>
                  );
                })}
              </div>
            </div>

            <div className="flex flex-col gap-3 lg:col-span-5">
              <div className="rounded-[20px] bg-white p-5 shadow-tile sm:p-8">
                <div className="mb-2 flex items-center justify-between">
                  <h2 className="font-serif text-[18px] text-on-surface">Return assessment</h2>
                  {claim && (
                    <span
                      className={`rounded-full px-2.5 py-1 text-[11px] font-semibold ${
                        claim.status === 'Approved'
                          ? 'bg-brand-tint text-brand'
                          : 'bg-amber-tint text-amber-warn'
                      }`}
                    >
                      {claim.status === 'Approved' ? 'Approved' : 'Pending manager PIN'}
                    </span>
                  )}
                </div>

                <div className="flex flex-col gap-1.5 text-[13px]">
                  {picked.length === 0 && <p className="text-outline">Select at least one item to assess.</p>}

                  {picked.map((line) => (
                    <div key={line.orderLineId} className="flex justify-between gap-2">
                      <span className="truncate text-on-surface-variant">
                        {selection[line.orderLineId].quantity}× {line.name}
                      </span>
                      <span className="tnum text-on-surface">
                        {formatMoney(selection[line.orderLineId].quantity * line.unitPrice)}
                      </span>
                    </div>
                  ))}

                  {picked.length > 0 && (
                    <>
                      <div className="my-1 h-px bg-surface-container" />
                      <div className="flex justify-between text-on-surface-variant">
                        <span>Gross return value</span>
                        <span className="tnum">{formatMoney(gross)}</span>
                      </div>
                      <div className="flex justify-between text-brand">
                        <span>Discount reversal ({tradePercent}%)</span>
                        <span className="tnum">-{formatMoney(reversal)}</span>
                      </div>
                      <div className="mt-1 flex items-baseline justify-between border-t border-surface-container pt-2">
                        <span className="font-medium text-on-surface">Estimated refund</span>
                        <span className="tnum text-[20px] font-bold text-on-surface">{formatMoney(refund)}</span>
                      </div>
                    </>
                  )}
                </div>
              </div>

              <Segmented<ResolutionChannel>
                label="Resolution channel"
                value={resolution}
                onChange={setResolution}
                options={RESOLUTIONS}
              />

              <label className="flex flex-col gap-1.5">
                <span className="text-[12px] font-semibold text-outline">
                  Associate inspection notes
                </span>
                <textarea
                  value={notes}
                  onChange={(event) => setNotes(event.target.value)}
                  rows={4}
                  placeholder="Bench-test findings, packaging condition, visible damage..."
                  className="rounded-xl border border-surface-container-highest bg-white p-3 text-[13px] outline-none focus:border-brand"
                />
              </label>

              {submitError && <Banner icon="error">{submitError}</Banner>}

              {claim?.status === 'Approved' ? (
                <div className="flex flex-col items-center gap-2 rounded-[18px] bg-brand-tint p-5 text-center">
                  <Icon name="verified" className="text-[32px] text-brand" />
                  <div className="font-serif text-[18px] text-on-surface">Refund approved</div>
                  <p className="text-[13px] text-on-surface-variant">
                    {claim.number} • {formatMoney(claim.refundTotal)} via{' '}
                    {RESOLUTIONS.find((entry) => entry.value === claim.resolution)?.label}
                  </p>
                  <p className="text-[11px] text-outline">
                    Approved {claim.approvedAt ? dateOnly(claim.approvedAt) : ''} by supervisor override
                  </p>
                </div>
              ) : (
                <button
                  type="button"
                  onClick={() => (claim ? setPinOpen(true) : void submit())}
                  disabled={picked.length === 0 || submitting || !source.eligible}
                  className="flex h-16 items-center justify-between rounded-2xl bg-brand px-5 text-white shadow-action transition-colors hover:bg-brand-dark disabled:opacity-50"
                >
                  <span className="flex items-center gap-2">
                    <Icon name={submitting ? 'sync' : 'send_and_archive'} className={`text-[22px] ${submitting ? 'animate-spin' : ''}`} />
                    <span className="text-[15px] font-bold">
                      {claim ? 'Enter manager PIN' : 'Send for cashier approval'}
                    </span>
                  </span>
                  <span className="tnum text-[15px] font-bold text-brand-ink">{formatMoney(claim?.refundTotal ?? refund)}</span>
                </button>
              )}

              <p className="flex items-center gap-1.5 text-[11px] text-outline">
                <Icon name="lock" className="text-[14px]" />
                Requires a manager or cashier supervisor PIN override.
              </p>
            </div>
          </div>
        )}
      </main>

      {pinOpen && claim && (
        <Overlay onClose={() => setPinOpen(false)} className="items-center justify-center">
          <div className="w-[420px] max-w-[calc(100%-1.5rem)] overflow-hidden rounded-[20px] bg-white shadow-sheet">
            <div className="flex items-center justify-between border-b border-surface-container px-5 py-4">
              <div>
                <h2 className="font-serif text-[18px] text-on-surface">Supervisor override</h2>
                <p className="text-[12px] text-outline">
                  Approving {claim.number} • {formatMoney(claim.refundTotal)}
                </p>
              </div>
              <button
                type="button"
                onClick={() => setPinOpen(false)}
                aria-label="Close"
                className="text-outline"
              >
                <Icon name="close" className="text-[20px]" />
              </button>
            </div>

            <div className="flex flex-col gap-3 p-5">
              {pinError && <Banner icon="error">{pinError}</Banner>}

              <label className="flex flex-col gap-1.5">
                <span className="text-[12px] font-medium text-on-surface">Manager / supervisor PIN</span>
                <input
                  autoFocus
                  type="password"
                  inputMode="numeric"
                  maxLength={4}
                  value={pin}
                  onChange={(event) => setPin(event.target.value.replace(/\D/g, ''))}
                  onKeyDown={(event) => {
                    if (event.key === 'Enter' && pin.length === 4) void approve();
                  }}
                  placeholder="••••"
                  className="h-14 rounded-xl border border-surface-container-highest bg-surface-container-low px-3 text-center text-[22px] tracking-[0.4em] outline-none focus:border-brand"
                />
              </label>

              <p className="text-[11px] text-outline">Demo supervisor PIN: 9999</p>

              <button
                type="button"
                onClick={() => void approve()}
                disabled={pin.length !== 4 || approving}
                className="flex h-14 items-center justify-center gap-2 rounded-xl bg-brand text-[14px] font-semibold text-white disabled:opacity-50"
              >
                {approving && <Spinner label="" />}
                {approving ? 'Approving' : `Approve ${formatMoney(claim.refundTotal)}`}
              </button>
            </div>
          </div>
        </Overlay>
      )}
    </div>
  );
}

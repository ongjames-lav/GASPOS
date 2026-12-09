import { useEffect, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { SlipPage } from '../components/SlipPage';
import { formatMoney } from '../format';
import { Banner, Icon, Spinner } from '../components/ui';
import { useSettings } from '../state/settings';
import type { Reading } from '../types';
import { figureLines } from './Reports';

/**
 * An X-reading (a till, open or closed) or, with `z`, the end-of-day Z-reading on an 80 mm slip, headed like the invoice.
 * Opening a Z-reading counts as a print: the first is the original, every later one says REPRINT with its date and time.
 */
export function ReadingPrint({ z = false }: { z?: boolean }) {
  const { settings } = useSettings();
  const { id = '' } = useParams();
  const navigate = useNavigate();
  const x = useAsync(() => (z ? Promise.resolve(null as Reading | null) : api.report<Reading>(`readings/${id}`)), `reading:${z ? 'z' : 'x'}:${id}`);
  const [zReading, setZReading] = useState<Reading | null>(null);
  const [zError, setZError] = useState<string | null>(null);
  const counted = useRef(false);

  // Once per Z-reading: React's development double-run must not count as a second print.
  useEffect(() => {
    if (!z || counted.current) return;
    counted.current = true;
    api.printZReading(Number(id)).then(setZReading, (caught: unknown) => setZError(errorMessage(caught)));
  }, [z, id]);

  const r = z ? zReading : x.data;
  const loading = z ? !zReading && !zError : x.loading;
  const error = z ? zError : x.error;
  const when = (iso: string) =>
    new Intl.DateTimeFormat(settings.locale || undefined, { timeZone: settings.timeZone || undefined, dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));
  const day = (iso: string) => new Intl.DateTimeFormat(settings.locale || undefined, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(iso));
  const h = r?.header ?? null;

  return (
    <div className="min-h-full bg-surface-container-low print:bg-white">
      <SlipPage />

      <div className="mx-auto flex max-w-[80mm] items-center gap-2 py-4 print:hidden">
        <button type="button" onClick={() => navigate(-1)} className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm">
          <Icon name="arrow_back" className="text-[18px]" />
          Back
        </button>
        <button type="button" onClick={() => window.print()} disabled={!r} className="ml-auto flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white disabled:opacity-60">
          <Icon name="print" className="text-[18px]" />
          Print
        </button>
      </div>

      {loading && <Spinner label="Reading the till" />}
      {error && (
        <div className="mx-auto max-w-[80mm] print:hidden">
          <Banner icon="error">{error}</Banner>
        </div>
      )}

      {r && (
        <article className="mx-auto mb-8 w-[72mm] bg-white p-[4mm] font-mono text-[11px] leading-snug text-black shadow-sm print:m-0 print:w-auto print:p-0 print:shadow-none">
          <header className="flex flex-col items-center gap-0.5 text-center">
            <div className="text-[14px] font-bold uppercase">{h?.businessName ?? settings.businessName}</div>
            {r.branch && r.branch !== (h?.businessName ?? settings.businessName) && <div>{r.branch}</div>}
            {(h?.address ?? settings.address) && <div className="whitespace-pre-line uppercase">{h?.address ?? settings.address}</div>}
            {h ? (
              <>
                <div>
                  {h.vatRegistered == null ? h.taxIdLabel : h.vatRegistered ? 'VAT REG TIN' : 'NON VAT REG TIN'}: {h.taxId || '—'}
                  {h.taxId && h.vatRegistered != null && h.birBranchCode ? `-${h.birBranchCode}` : ''}
                </div>
                <div>POS MIN: {h.machineId || '—'}</div>
                <div>POS S/N: {h.serialNumber || '—'}</div>
              </>
            ) : (
              settings.taxId && (
                <div>
                  {settings.taxIdLabel || 'Tax ID'}: {settings.taxId}
                </div>
              )
            )}
            <div className="mt-2 text-[13px] font-bold">{r.kind === 'Z' ? 'Z-READING' : 'X-READING'}</div>
            {r.reprint && (
              <>
                <div className="text-[13px] font-bold">REPRINT</div>
                {r.printedAt && <div className="text-[10px]">Printed {when(r.printedAt)}</div>}
              </>
            )}
          </header>

          <Block>
            {r.zCounter !== null && <Line label="Z counter" text={String(r.zCounter).padStart(6, '0')} />}
            {r.zCounter !== null && <Line label="Reset counter" text={String(r.resetCounter).padStart(4, '0')} />}
            {r.businessDate && <Line label="Business date" text={day(r.businessDate)} />}
            {r.terminal && <Line label="Terminal" text={r.terminal} />}
            <Line label="Cashier" text={r.cashier} />
            <Line label="Opened" text={when(r.openedAt)} />
            <Line label={r.closedAt ? 'Closed' : 'Printed'} text={when(r.closedAt ?? r.generatedAt)} />
            <Line label="Beg. invoice" text={r.beginReceipt ?? '—'} />
            <Line label="End invoice" text={r.endReceipt ?? '—'} />
            <Line label="Receipts" text={String(r.figures.receipts)} />
          </Block>

          <Block>
            {figureLines(r.figures, settings.taxLabel).map(([label, value, strong]) => (
              <Line key={label} label={label} text={formatMoney(value)} strong={strong} />
            ))}
          </Block>

          {r.voidDetail && r.voidDetail.paidCount + r.voidDetail.unpaidCount > 0 && (
            <Block>
              <Line label="Void no." text={r.voidDetail.firstVoidNo === r.voidDetail.lastVoidNo ? (r.voidDetail.firstVoidNo ?? '—') : `${r.voidDetail.firstVoidNo} – ${r.voidDetail.lastVoidNo}`} />
              {r.voidDetail.paidCount > 0 && <Line label={`Paid invoices voided (${r.voidDetail.paidCount})`} text={formatMoney(r.voidDetail.paidTotal)} />}
              {r.voidDetail.refundedCash > 0 && <Line label="  Refunded in cash" text={formatMoney(r.voidDetail.refundedCash)} />}
              {r.voidDetail.refundedOther > 0 && <Line label="  Refunded by card / e-wallet" text={formatMoney(r.voidDetail.refundedOther)} />}
              {r.voidDetail.unpaidCount > 0 && <Line label={`Unpaid tickets voided (${r.voidDetail.unpaidCount})`} text={formatMoney(r.voidDetail.unpaidTotal)} />}
            </Block>
          )}

          <Block>
            {r.tenders.map((t) => (
              <Line key={t.method} label={`${t.method} (${t.count})`} text={formatMoney(t.amount)} />
            ))}
          </Block>

          <Block>
            <Line label="Opening cash" text={formatMoney(r.openingCash)} />
            <Line label="Cash in" text={formatMoney(r.cashIn)} />
            <Line label="Cash out" text={formatMoney(-r.cashOut || 0)} />
            <Line label="Cash refunds" text={formatMoney(-r.cashRefunds || 0)} />
            {(r.voidDetail?.refundedCash ?? 0) > 0 && (
              <>
                <Line label="Cash refunded on voids" text={formatMoney(r.voidDetail!.refundedCash)} />
                <div className="text-[10px]">Voided sales are not counted in the sales or the cash sales, so this refund does not reduce the expected cash again.</div>
              </>
            )}
            {r.deposits > 0 && <Line label="Advance deposits (not sales yet)" text={formatMoney(r.deposits)} />}
            <Line label="Expected cash" text={formatMoney(r.expectedCash)} strong />
            {r.actualCash !== null && <Line label="Counted cash" text={formatMoney(r.actualCash)} />}
            {r.variance !== null && <Line label="Short / over" text={formatMoney(r.variance)} strong />}
          </Block>

          {r.kind === 'Z' && (
            <Block>
              <Line label="Prev. accum. sales" text={formatMoney(r.previousAccumulated)} />
              <Line label="Pres. accum. sales" text={formatMoney(r.presentAccumulated)} strong />
              {(r.manualInvoiceFrom || r.manualInvoiceTo) && (
                <Line label="Manual invoices" text={`${r.manualInvoiceFrom ?? ''} - ${r.manualInvoiceTo ?? ''}`} />
              )}
              {r.remarks && <Line label="Remarks" text={r.remarks} />}
            </Block>
          )}

          {h && (
            <Block>
              <div className="text-center">
                <div>PTU NO: {h.ptuNumber || '—'}</div>
                {h.ptuDateIssued && <div>DATE ISSUED: {day(h.ptuDateIssued)}</div>}
              </div>
            </Block>
          )}
        </article>
      )}
    </div>
  );
}

function Block({ children }: { children: ReactNode }) {
  return <div className="mt-2 flex flex-col border-t border-dashed border-black pt-2">{children}</div>;
}

function Line({ label, text, strong }: { label: string; text: string; strong?: boolean }) {
  return (
    <div className={`flex justify-between gap-2 ${strong ? 'font-bold' : ''}`}>
      <span className="flex-shrink-0">{label}</span>
      <span className="min-w-0 break-words text-right">{text}</span>
    </div>
  );
}

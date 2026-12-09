import { useEffect, useRef } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { QRCodeSVG } from 'qrcode.react';
import { api } from '../api';
import { useAsync } from '../hooks';
import { SlipPage, NotValidForInputTax } from '../components/SlipPage';
import { dayAndTime } from '../format';
import { Banner, Icon, Spinner } from '../components/ui';
import { useSettings } from '../state/settings';
import type { TransferDetail } from '../types';
import { STATUS } from './Transfers';

const Rule = () => <div className="my-1.5 border-t border-dashed border-black" />;

const Pair = ({ label, value, bold = false }: { label: string; value: string; bold?: boolean }) => (
  <div className={`flex justify-between gap-2 ${bold ? 'text-[13px] font-bold' : ''}`}>
    <span className="flex-shrink-0">{label}</span>
    <span className="min-w-0 break-words text-right">{value}</span>
  </div>
);

/**
 * The stock transfer slip on 80 mm paper. Its QR carries the transfer number: the receiving branch scans it to open the transfer
 * instead of typing, so the wrong one cannot be picked. An internal document, not a BIR receipt.
 */
export function TransferSlip() {
  const { id = '' } = useParams();
  const navigate = useNavigate();
  const { settings } = useSettings();
  const { data, error } = useAsync<TransferDetail>(() => api.transfer(Number(id)), `transfer-slip:${id}`);
  const printed = useRef(false);

  useEffect(() => {
    if (data && !printed.current) {
      printed.current = true;
      window.setTimeout(() => window.print(), 400);
    }
  }, [data]);

  const stamp = (iso: string | null) =>
    iso ? new Intl.DateTimeFormat(settings.locale || undefined, { timeZone: settings.timeZone || undefined, dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso)) : '—';

  return (
    <div className="min-h-full bg-surface-container-low print:bg-white">
      <SlipPage />
      <div className="mx-auto flex max-w-[80mm] items-center gap-2 py-4 print:hidden">
        <button type="button" onClick={() => navigate(-1)} className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm">
          <Icon name="arrow_back" className="text-[18px]" />
          Back
        </button>
        <button type="button" onClick={() => window.print()} disabled={!data} className="ml-auto flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white disabled:opacity-60">
          <Icon name="print" className="text-[18px]" />
          Print
        </button>
      </div>
      {!data && !error && <Spinner label="Loading the transfer" />}
      {error && (
        <div className="mx-auto max-w-[80mm] print:hidden">
          <Banner icon="error">{error}</Banner>
        </div>
      )}
      {data && (
        <article className="mx-auto mb-8 w-[72mm] bg-white p-[4mm] font-mono text-[11px] leading-snug text-black shadow-sm print:m-0 print:w-auto print:p-0 print:shadow-none">
          <header className="flex flex-col items-center gap-0.5 text-center">
            <div className="text-[13px] font-bold uppercase">{settings.businessName}</div>
            <div className="mt-1 text-[13px] font-bold">STOCK TRANSFER</div>
            <div className="text-[12px] font-bold">{data.row.number}</div>
          </header>
          <div className="my-2 flex justify-center">
            <QRCodeSVG value={data.row.number} size={120} level="M" />
          </div>
          <div className="text-center text-[10px]">Scan to open this transfer</div>
          <Rule />
          <Pair label="From" value={data.row.from} />
          <Pair label="To" value={data.row.to} />
          <Pair label="Status" value={STATUS[data.row.status].label} bold />
          <Pair label="Sent" value={stamp(data.row.sentAt)} />
          <Pair label="Out for delivery" value={stamp(data.row.dispatchedAt)} />
          <Pair label="Received" value={stamp(data.row.receivedAt)} />
          {data.reference && <Pair label="Reference" value={data.reference} />}
          <Rule />
          <Pair label="Item" value="Qty" bold />
          {data.lines.map((l) => (
            <div key={l.id} className="mb-1">
              <div>{l.name}</div>
              {(l.label || l.sku) && <div className="text-[10px]">{[l.sku, l.label].filter(Boolean).join(' • ')}</div>}
              <Pair label={`Sent`} value={String(l.sent)} />
              {l.received !== null && <Pair label="Received" value={`${l.received}${l.received !== l.sent ? ` (${l.reason ?? 'difference'})` : ''}`} />}
            </div>
          ))}
          <Pair label="Total units" value={String(data.row.units)} bold />
          {data.notes && (
            <>
              <Rule />
              <div className="whitespace-pre-line">{data.notes}</div>
            </>
          )}
          <Rule />
          <div className="mt-6 border-t border-black pt-0.5 text-center text-[10px]">Sent by{data.sentBy ? `: ${data.sentBy}` : ''}</div>
          <div className="mt-6 border-t border-black pt-0.5 text-center text-[10px]">Received by (name and signature)</div>
          <div className="mt-3 text-center text-[10px]">Internal document. Not an invoice or a BIR receipt.</div>
          <div className="mt-1 text-center text-[10px]">Printed {dayAndTime(new Date().toISOString())}</div>
          <NotValidForInputTax />
        </article>
      )}
    </div>
  );
}

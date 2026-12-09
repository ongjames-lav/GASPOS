import { useEffect, useRef } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { SlipPage, NotValidForInputTax } from '../components/SlipPage';
import { formatMoney } from '../format';
import { useSettings } from '../state/settings';
import { Banner, Icon, Spinner } from '../components/ui';
import type { DrReceipt } from '../types';

const Rule = () => <div className="my-1.5 border-t border-dashed border-black" />;

const Pair = ({ label, value, bold = false }: { label: string; value: string; bold?: boolean }) => (
  <div className={`flex justify-between gap-2 ${bold ? 'text-[13px] font-bold' : ''}`}>
    <span className="flex-shrink-0">{label}</span>
    <span className="min-w-0 break-words text-right">{value}</span>
  </div>
);

/** The delivery receipt on an 80 mm slip. Not an invoice: no PTU, no VAT split. Opens the print dialog as soon as it loads. */
export function DrReceiptPage() {
  const { number = '' } = useParams();
  const navigate = useNavigate();
  const { data, error } = useAsync<DrReceipt>(() => api.dr(number), `dr:${number}`);
  const printed = useRef(false);

  useEffect(() => {
    if (data && !printed.current) {
      printed.current = true;
      window.setTimeout(() => window.print(), 300);
    }
  }, [data]);

  return (
    <div className="min-h-full bg-surface-container-low print:bg-white">
      <SlipPage />
      <div className="mx-auto flex max-w-[80mm] flex-col gap-2 py-4 print:hidden">
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => navigate(-1)} className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm">
            <Icon name="arrow_back" className="text-[18px]" />
            Back
          </button>
          <button
            type="button"
            onClick={() => window.print()}
            disabled={!data}
            className="ml-auto flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white disabled:opacity-60"
          >
            <Icon name="print" className="text-[18px]" />
            Print
          </button>
        </div>
      </div>
      {!data && !error && <Spinner label="Loading delivery receipt" />}
      {error && (
        <div className="mx-auto max-w-[80mm] print:hidden">
          <Banner icon="error">{error}</Banner>
        </div>
      )}
      {data && <DrSlip receipt={data} />}
    </div>
  );
}

function DrSlip({ receipt: r }: { receipt: DrReceipt }) {
  const { settings } = useSettings();
  const stamp = new Intl.DateTimeFormat(settings.locale || undefined, { timeZone: settings.timeZone || undefined, dateStyle: 'medium', timeStyle: 'short' }).format(new Date(r.issuedAt));
  return (
    <article className="mx-auto mb-8 w-[72mm] bg-white p-[4mm] font-mono text-[11px] leading-snug text-black shadow-sm print:m-0 print:w-auto print:p-0 print:shadow-none">
      <header className="flex flex-col items-center gap-0.5 text-center">
        <div className="text-[13px] font-bold uppercase">{r.businessName}</div>
        {r.branch && <div className="uppercase">{r.branch}</div>}
        {r.address && <div className="whitespace-pre-line uppercase">{r.address}</div>}
        {r.phone && <div>{r.phone}</div>}
        {r.taxId && (
          <div>
            {r.taxIdLabel}: {r.taxId}
          </div>
        )}
      </header>
      <Rule />
      <div className="text-center text-[13px] font-bold uppercase">Delivery Receipt</div>
      <div className="text-center text-[12px] font-bold">NO. {r.number}</div>
      {r.status === 'Cancelled' && <div className="text-center text-[13px] font-bold">CANCELLED</div>}
      <Rule />
      <Pair label="Date/Time" value={stamp} />
      <Pair label="Issued by" value={r.issuedBy} />
      <Pair label="Customer" value={r.customer} />
      {r.customerAddress && <div className="text-right">{r.customerAddress}</div>}
      {r.reference && <Pair label="Reference" value={r.reference} />}
      {r.card && <Pair label="Member card" value={`•• ${r.card}`} />}
      {r.pointsBalance !== null && <Pair label="Points balance" value={String(r.pointsBalance)} />}
      <Rule />
      <Pair label="Item" value="Amount" bold />
      {r.items.map((item, index) => (
        <div key={index} className="mb-1">
          <div>{item.name}</div>
          {item.options && <div className="text-[10px]">{item.options}</div>}
          <Pair label={`${item.quantity} × ${formatMoney(item.unitPrice)}`} value={formatMoney(item.lineTotal)} />
        </div>
      ))}
      <Rule />
      <Pair label="Subtotal" value={formatMoney(r.subtotal)} />
      {r.discount > 0 && <Pair label="Less: Discount" value={formatMoney(r.discount)} />}
      <Pair label="Total value" value={formatMoney(r.total)} bold />
      {r.notes && (
        <>
          <Rule />
          <div className="whitespace-pre-line">{r.notes}</div>
        </>
      )}
      <Rule />
      <div className="text-center font-bold">THIS IS NOT AN INVOICE</div>
      <div className="text-center">An invoice will be issued upon billing.</div>
      {r.invoice && <div className="mt-1 text-center">Billed on SI {r.invoice}</div>}
      <div className="mt-6 border-t border-black pt-0.5 text-center text-[10px]">Received by (name and signature)</div>
      {r.footer && <div className="mt-2 whitespace-pre-line text-center">{r.footer}</div>}
      <NotValidForInputTax />
    </article>
  );
}

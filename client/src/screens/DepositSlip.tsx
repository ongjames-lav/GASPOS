import { useEffect, useRef } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { SlipPage, NotValidForInputTax } from '../components/SlipPage';
import { formatMoney } from '../format';
import { Banner, Icon, Spinner } from '../components/ui';
import { useSettings } from '../state/settings';

/**
 * The slip for a deposit on an advance order, on an 80 mm roll. It is not an invoice: the sales invoice is printed when
 * the order is paid in full. The print dialog opens as soon as it loads.
 */
export function DepositSlip() {
  const { settings } = useSettings();
  const { number = '' } = useParams();
  const navigate = useNavigate();
  const { data: slip, loading, error } = useAsync(() => api.depositSlip(number), number);
  const printed = useRef(false);

  useEffect(() => {
    if (slip && !printed.current) {
      printed.current = true;
      window.setTimeout(() => window.print(), 300);
    }
  }, [slip]);

  const stamp = (iso: string) =>
    new Intl.DateTimeFormat(settings.locale || undefined, { timeZone: settings.timeZone || undefined, dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));

  return (
    <div className="min-h-full bg-surface-container-low print:bg-white">
      <SlipPage />

      <div className="mx-auto flex max-w-[80mm] items-center gap-2 py-4 print:hidden">
        <button type="button" onClick={() => navigate(-1)} className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm">
          <Icon name="arrow_back" className="text-[18px]" />
          Back
        </button>
        <button type="button" onClick={() => window.print()} disabled={!slip} className="ml-auto flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white disabled:opacity-60">
          <Icon name="print" className="text-[18px]" />
          Print
        </button>
      </div>

      {loading && <Spinner label="Loading the deposit slip" />}
      {error && (
        <div className="mx-auto max-w-[80mm] print:hidden">
          <Banner icon="error">{error}</Banner>
        </div>
      )}

      {slip && (
        <article className="mx-auto mb-8 w-[72mm] bg-white p-[4mm] font-mono text-[11px] leading-snug text-black shadow-sm print:m-0 print:w-auto print:p-0 print:shadow-none">
          <header className="flex flex-col items-center gap-0.5 text-center">
            <div className="text-[13px] font-bold uppercase">{slip.businessName}</div>
            <div>{slip.branch}</div>
            {slip.address && <div className="whitespace-pre-line uppercase">{slip.address}</div>}
            {slip.phone && <div>{slip.phone}</div>}
            {slip.taxId && (
              <div>
                {slip.taxIdLabel}: {slip.taxId}
              </div>
            )}
          </header>

          <Rule />
          <div className="text-center text-[13px] font-bold uppercase">Deposit slip</div>
          <div className="text-center text-[10px] font-bold uppercase">Not an invoice</div>
          <Rule />

          <Pair label="Order" value={slip.order} />
          <Pair label="Customer" value={slip.customer} />
          <Pair label="Printed" value={stamp(slip.printedAt)} />
          <Rule />

          {slip.lines.map((line, index) => (
            <div key={index} className="mb-1">
              <div className="break-words">{line.name}</div>
              {line.details && <div className="break-words text-[10px]">{line.details}</div>}
              <Pair label={`  × ${line.quantity}`} value={line.waiting > 0 ? `${line.waiting} waiting for stock` : 'in stock'} />
            </div>
          ))}
          <Rule />

          <Pair label="Order total" value={formatMoney(slip.total)} />
          {slip.payments.map((p, index) => (
            <Pair key={index} label={`${p.no ? `DP-${String(p.no).padStart(6, '0')} ` : ''}${stamp(p.at)} ${p.method}`} value={formatMoney(p.amount)} />
          ))}
          <Pair label="Paid so far" value={formatMoney(slip.paid)} bold />
          <Pair label="Balance" value={formatMoney(slip.balance)} bold />
          <Rule />

          <footer className="text-center">
            <div>A sales invoice is issued when this order is paid in full.</div>
            <div className="mt-1">Keep this slip. Present it when you collect.</div>
          </footer>
          <NotValidForInputTax />
        </article>
      )}
    </div>
  );
}

function Pair({ label, value, bold = false }: { label: string; value: string; bold?: boolean }) {
  const long = value.length > 18;
  return (
    <div className={`flex ${long ? 'flex-col' : 'justify-between gap-2'} ${bold ? 'text-[13px] font-bold' : ''}`}>
      <span className="whitespace-pre-wrap">{label}</span>
      <span className={`tnum ${long ? 'break-words' : 'whitespace-nowrap text-right'}`}>{value}</span>
    </div>
  );
}

function Rule() {
  return <div className="my-1.5 border-t border-dashed border-black" />;
}

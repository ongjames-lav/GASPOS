import { useEffect, useRef, useState } from 'react';
import { useLocation, useNavigate, useParams } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { SlipPage } from '../components/SlipPage';
import { formatMoney } from '../format';
import { InvoiceSlip } from '../components/InvoiceSlip';
import { Banner, Icon, Spinner } from '../components/ui';
import type { Invoice as InvoiceData } from '../types';

/**
 * A paid order's sales invoice on an 80 mm slip. Opening it counts as a print: the first is the original, every later
 * one is marked REPRINT with its date and time (RMO 24-2023). The print dialog opens as soon as it loads.
 */
export function Invoice() {
  const { number = '' } = useParams();
  const navigate = useNavigate();
  const { state } = useLocation() as { state: { stockWarnings?: string[] } | null };
  const [invoice, setInvoice] = useState<InvoiceData | null>(null);
  const [error, setError] = useState<string | null>(null);
  const requested = useRef<string | null>(null);
  const printed = useRef(false);

  // Once per invoice: React's development double-run must not count as a second print.
  useEffect(() => {
    if (requested.current === number) return;
    requested.current = number;
    api.printInvoice(number).then(setInvoice, (caught: unknown) => setError(errorMessage(caught)));
  }, [number]);

  useEffect(() => {
    if (invoice && !printed.current) {
      printed.current = true;
      window.setTimeout(() => window.print(), 300);
    }
  }, [invoice]);

  return (
    <div className="min-h-full bg-surface-container-low print:bg-white">
      <SlipPage />

      <div className="mx-auto flex max-w-[80mm] flex-col gap-2 py-4 print:hidden">
        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={() => navigate(-1)}
            className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm"
          >
            <Icon name="arrow_back" className="text-[18px]" />
            Back
          </button>
          <button
            type="button"
            onClick={() => window.print()}
            disabled={!invoice}
            className="ml-auto flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white disabled:opacity-60"
          >
            <Icon name="print" className="text-[18px]" />
            Print
          </button>
        </div>
        {invoice && invoice.change > 0 && !invoice.reprint && (
          <div className="tnum rounded-xl bg-white px-4 py-3 text-[15px] font-semibold text-on-surface shadow-sm">Change {formatMoney(invoice.change)}</div>
        )}
        {state?.stockWarnings?.map((warning) => (
          <Banner key={warning} icon="warning" tone="warn">
            {warning}
          </Banner>
        ))}
        {invoice && !invoice.valid && (
          <Banner icon="warning" tone="warn">
            The business tax ID or this terminal's PTU and machine number is not set, so this prints as not a valid sales invoice. Set them under Maintenance → Invoice.
          </Banner>
        )}
      </div>

      {!invoice && !error && <Spinner label="Loading invoice" />}
      {error && (
        <div className="mx-auto max-w-[80mm] print:hidden">
          <Banner icon="error">{error}</Banner>
        </div>
      )}
      {invoice && <InvoiceSlip invoice={invoice} />}
    </div>
  );
}

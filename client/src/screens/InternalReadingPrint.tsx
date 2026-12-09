import type { ReactNode } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { SlipPage, NotValidForInputTax } from '../components/SlipPage';
import { saveRowsAsCsv } from '../csv';
import { formatMoney } from '../format';
import { Banner, Icon, Spinner } from '../components/ui';
import { useSettings } from '../state/settings';
import type { InternalShiftReading } from '../types';
import { figureLines } from './Reports';

type Docs = 'both' | 'si' | 'dr';

const DOCS: { value: Docs; label: string; title: string }[] = [
  { value: 'both', label: 'SI and DR', title: 'SALES INVOICES + DELIVERY RECEIPTS' },
  { value: 'si', label: 'SI only', title: 'SALES INVOICES ONLY' },
  { value: 'dr', label: 'DR only', title: 'DELIVERY RECEIPTS ONLY' },
];

/**
 * An internal X-reading (a till, open or closed) on an 80 mm slip, laid out like the BIR one: it starts afresh with each
 * till session. Sales invoices, delivery receipts or both. It is not a BIR reading and never moves a BIR counter.
 */
export function InternalReadingPrint() {
  const { settings } = useSettings();
  const { id = '' } = useParams();
  const navigate = useNavigate();
  const [search, setSearch] = useSearchParams();
  const docs: Docs = search.get('docs') === 'si' ? 'si' : search.get('docs') === 'dr' ? 'dr' : 'both';
  const { data, loading, error } = useAsync<InternalShiftReading>(() => api.internalShiftReading(Number(id), docs), `internal-reading:${id}:${docs}`);
  const when = (iso: string) =>
    new Intl.DateTimeFormat(settings.locale || undefined, { timeZone: settings.timeZone || undefined, dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));

  const exportCsv = () => {
    if (!data) return;
    const { si, dr } = data;
    const rows: (string | number)[][] = [
      ['Reading', `${si.kind === 'Z' ? 'Z' : 'X'} (internal)`, ''],
      ['Documents', DOCS.find((d) => d.value === docs)!.label, ''],
      ['Cashier', si.cashier, ''],
      ['Opened', when(si.openedAt), ''],
      [si.closedAt ? 'Closed' : 'Printed', when(si.closedAt ?? si.generatedAt), ''],
    ];
    if (docs !== 'dr') {
      rows.push(['Sales invoices', 'Receipts', si.figures.receipts], ...figureLines(si.figures, settings.taxLabel).map(([label, value]): (string | number)[] => [label, '', value]));
      rows.push(...si.tenders.map((t): (string | number)[] => [`Collected: ${t.method}`, t.count, t.amount]));
      rows.push(['Opening cash', '', si.openingCash], ['Cash in', '', si.cashIn], ['Cash out', '', -si.cashOut], ['Cash refunds', '', -si.cashRefunds], ['Expected cash', '', si.expectedCash]);
      if (si.actualCash !== null) rows.push(['Counted cash', '', si.actualCash], ['Short / over', '', si.variance ?? 0]);
    }
    if (docs !== 'si') {
      rows.push(
        ['Delivery receipts issued', dr.issuedCount, dr.issuedValue],
        ['Billed in this reading', dr.billedCount, dr.billedValue],
        ['Issued and still open', dr.openCount, dr.openValue],
        ['Cancelled', dr.cancelledCount, dr.cancelledValue],
        ['Open now, from any day', dr.outstandingCount, dr.outstandingValue],
      );
    }
    if (docs === 'both') rows.push(['Invoices plus deliveries not yet billed', '', data.combinedValue]);
    saveRowsAsCsv(`internal-${si.kind === 'Z' ? 'z' : 'x'}-reading-${id}-${docs}`, ['Line', 'Count', 'Amount'], rows);
  };

  return (
    <div className="min-h-full bg-surface-container-low print:bg-white">
      <SlipPage />

      <div className="mx-auto flex max-w-[80mm] flex-col gap-2 py-4 print:hidden">
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => navigate(-1)} className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm">
            <Icon name="arrow_back" className="text-[18px]" />
            Back
          </button>
          <button type="button" onClick={exportCsv} disabled={!data} className="ml-auto flex h-12 items-center gap-2 rounded-xl bg-white px-3 text-[13px] font-medium text-brand shadow-sm disabled:opacity-60">
            <Icon name="download" className="text-[18px]" />
            Excel
          </button>
          <button type="button" onClick={() => window.print()} disabled={!data} className="flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white disabled:opacity-60">
            <Icon name="print" className="text-[18px]" />
            Print
          </button>
        </div>
        <div className="flex gap-1 rounded-2xl bg-surface-container p-1" role="tablist">
          {DOCS.map((d) => (
            <button
              key={d.value}
              type="button"
              role="tab"
              aria-selected={docs === d.value}
              onClick={() => setSearch(d.value === 'both' ? {} : { docs: d.value }, { replace: true })}
              className={`h-11 flex-1 rounded-xl text-[13px] ${docs === d.value ? 'bg-white font-semibold text-on-surface shadow-sm' : 'text-on-surface-variant'}`}
            >
              {d.label}
            </button>
          ))}
        </div>
      </div>

      {loading && !data && <Spinner label="Reading the till" />}
      {error && (
        <div className="mx-auto max-w-[80mm] print:hidden">
          <Banner icon="error">{error}</Banner>
        </div>
      )}

      {data && <Slip data={data} docs={docs} when={when} />}
    </div>
  );
}

function Slip({ data, docs, when }: { data: InternalShiftReading; docs: Docs; when: (iso: string) => string }) {
  const { settings } = useSettings();
  const { si: r, dr } = data;
  return (
    <article className="mx-auto mb-8 w-[72mm] bg-white p-[4mm] font-mono text-[11px] leading-snug text-black shadow-sm print:m-0 print:w-auto print:p-0 print:shadow-none">
      <header className="flex flex-col items-center gap-0.5 text-center">
        <div className="text-[14px] font-bold">{settings.businessName}</div>
        <div>{r.branch}</div>
        {settings.address && <div className="whitespace-pre-line">{settings.address}</div>}
        <div className="mt-2 text-[13px] font-bold">{r.kind === 'Z' ? 'Z-READING' : 'X-READING'} (INTERNAL)</div>
        <div className="text-[10px] font-bold">{DOCS.find((d) => d.value === docs)!.title}</div>
        <div className="text-[10px]">Not a BIR reading</div>
      </header>

      <Block>
        {r.terminal && <Line label="Terminal" text={r.terminal} />}
        <Line label="Cashier" text={r.cashier} />
        <Line label="Opened" text={when(r.openedAt)} />
        <Line label={r.closedAt ? 'Closed' : 'Printed'} text={when(r.closedAt ?? r.generatedAt)} />
        {docs !== 'dr' && (
          <>
            <Line label="Beg. receipt" text={r.beginReceipt ?? '—'} />
            <Line label="End receipt" text={r.endReceipt ?? '—'} />
            <Line label="Receipts" text={String(r.figures.receipts)} />
          </>
        )}
        {docs !== 'si' && (
          <>
            <Line label="First DR" text={dr.firstNumber ?? '—'} />
            <Line label="Last DR" text={dr.lastNumber ?? '—'} />
            <Line label="DRs issued" text={String(dr.issuedCount)} />
          </>
        )}
      </Block>

      {docs !== 'dr' && (
        <>
          <Block>
            <Heading text="SALES INVOICES" />
            {figureLines(r.figures, settings.taxLabel).map(([label, value, strong]) => (
              <Line key={label} label={label} text={formatMoney(value)} strong={strong} />
            ))}
          </Block>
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
            {r.deposits > 0 && <Line label="Advance deposits (not sales yet)" text={formatMoney(r.deposits)} />}
            <Line label="Expected cash" text={formatMoney(r.expectedCash)} strong />
            {r.actualCash !== null && <Line label="Counted cash" text={formatMoney(r.actualCash)} />}
            {r.variance !== null && <Line label="Short / over" text={formatMoney(r.variance)} strong />}
          </Block>
        </>
      )}

      {docs !== 'si' && (
        <Block>
          <Heading text="DELIVERY RECEIPTS (NOT SALES)" />
          <Line label={`Issued (${dr.issuedCount})`} text={formatMoney(dr.issuedValue)} strong />
          <Line label={`Billed (${dr.billedCount})`} text={formatMoney(dr.billedValue)} />
          <Line label={`Still open (${dr.openCount})`} text={formatMoney(dr.openValue)} />
          <Line label={`Cancelled (${dr.cancelledCount})`} text={formatMoney(dr.cancelledValue)} />
          <Line label={`Open now, any day (${dr.outstandingCount})`} text={formatMoney(dr.outstandingValue)} />
          {dr.outstandingCount > 0 && <Line label="Oldest open" text={`${dr.outstandingOldestDays} day${dr.outstandingOldestDays === 1 ? '' : 's'}`} />}
        </Block>
      )}

      {docs === 'both' && (
        <Block>
          <Line label="SI sales + DR not yet billed" text={formatMoney(data.combinedValue)} strong />
          <div className="text-[10px]">Billed DRs are already in the SI sales.</div>
        </Block>
      )}
      <NotValidForInputTax />
    </article>
  );
}

function Block({ children }: { children: ReactNode }) {
  return <div className="mt-2 flex flex-col border-t border-dashed border-black pt-2">{children}</div>;
}

const Heading = ({ text }: { text: string }) => <div className="mb-0.5 text-center font-bold">{text}</div>;

function Line({ label, text, strong }: { label: string; text: string; strong?: boolean }) {
  return (
    <div className={`flex justify-between gap-2 ${strong ? 'font-bold' : ''}`}>
      <span className="flex-shrink-0">{label}</span>
      <span className="min-w-0 break-words text-right">{text}</span>
    </div>
  );
}

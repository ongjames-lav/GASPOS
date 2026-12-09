import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { saveRowsAsCsv } from '../csv';
import { savePeriod, savedPeriod } from '../period';
import { clockTime, dateOnly, formatMoney } from '../format';
import { AppHeader } from '../components/AppHeader';
import { Banner, EmptyState, Icon, Segmented, Spinner } from '../components/ui';
import { useSettings } from '../state/settings';
import type { DocumentRow, ShiftRow } from '../types';

type Tab = 'register' | 'reading';
type Type = 'all' | 'si' | 'dr';

const dateField = 'h-12 rounded-xl bg-white px-3 text-[14px] text-on-surface shadow-sm outline-none';

/** Sales invoices and delivery receipts side by side, for the manager. Internal: it changes no BIR report or reading. */
export function InternalReports() {
  const { settings } = useSettings();
  const today = new Intl.DateTimeFormat('en-CA', { timeZone: settings.timeZone || undefined }).format(new Date());
  const [tab, setTab] = useState<Tab>('reading');
  const [from, setFrom] = useState(savedPeriod()?.from ?? today);
  const [to, setTo] = useState(savedPeriod()?.to ?? today);
  const [type, setType] = useState<Type>('all');
  const range = { from, to: to < from ? from : to };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto flex w-full max-w-[1180px] flex-1 flex-col gap-4 px-6 py-5">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <h1 className="font-serif text-[24px] text-on-surface">Internal reports</h1>
            <p className="text-[13px] text-outline">Sales invoices and delivery receipts. Not a BIR reading; the BIR reports stay under Reports.</p>
          </div>
          <div className="flex items-center gap-2">
            <input type="date" value={from} max={today} onChange={(e) => {
                if (!e.target.value) return;
                setFrom(e.target.value);
                savePeriod(e.target.value, to);
              }} aria-label="From" className={dateField} />
            <span className="text-outline">to</span>
            <input type="date" value={to} max={today} onChange={(e) => {
                if (!e.target.value) return;
                setTo(e.target.value);
                savePeriod(from, e.target.value);
              }} aria-label="To" className={dateField} />
          </div>
        </div>

        <div className="w-full max-w-[420px]">
          <Segmented<Tab>
            value={tab}
            onChange={setTab}
            options={[
              { value: 'reading', label: 'X and Z readings' },
              { value: 'register', label: 'Document register' },
            ]}
          />
        </div>

        {tab === 'reading' ? <Reading range={range} /> : <Register range={range} type={type} onType={setType} />}
      </main>
    </div>
  );
}

function Reading({ range }: { range: { from: string; to: string } }) {
  const { settings } = useSettings();
  const navigate = useNavigate();
  const { data, error, loading } = useAsync<ShiftRow[]>(() => api.internalShifts(range), `internal-shifts:${range.from}:${range.to}`);
  const when = (iso: string) =>
    new Intl.DateTimeFormat(settings.locale || undefined, { timeZone: settings.timeZone || undefined, dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));

  return (
    <>
      <p className="text-[13px] text-outline">
        One X-reading for each till session, as under Reports. Choose SI, DR or both when you open it.
      </p>
      {error && <Banner icon="error">{error}</Banner>}
      {loading && !data && <Spinner label="Loading the tills" />}
      {data && data.length === 0 && <EmptyState icon="receipt" title="No tills in this period" />}
      {data && data.length > 0 && (
        <div className="flex flex-col gap-1 rounded-[18px] bg-white p-2 shadow-tile">
          {data.map((shift) => (
            <button
              key={shift.id}
              type="button"
              onClick={() => navigate(`/internal/reading/${shift.id}`)}
              className="flex h-14 items-center gap-4 rounded-xl px-3 text-left text-[14px] hover:bg-surface-container-low"
            >
              <span className={`w-24 flex-shrink-0 font-semibold ${shift.status === 'Open' ? 'text-brand' : 'text-on-surface'}`}>
                X-reading
              </span>
              <span className="w-48 flex-shrink-0 truncate text-on-surface">{shift.cashier}</span>
              <span className="tnum flex-1 truncate text-on-surface-variant">
                {when(shift.openedAt)} – {shift.closedAt ? when(shift.closedAt) : 'still open'}
              </span>
              <Icon name="chevron_right" className="text-[20px] text-outline" />
            </button>
          ))}
        </div>
      )}
    </>
  );
}

function Register({ range, type, onType }: { range: { from: string; to: string }; type: Type; onType: (t: Type) => void }) {
  const { data, error, loading } = useAsync<DocumentRow[]>(() => api.documents({ ...range, type }), `documents:${range.from}:${range.to}:${type}`);
  const sum = (kind: 'SI' | 'DR') => {
    const rows = (data ?? []).filter((r) => r.type === kind && r.status !== 'Cancelled');
    return { count: rows.length, amount: rows.reduce((total, r) => total + r.amount, 0) };
  };
  const si = sum('SI');
  const dr = sum('DR');

  return (
    <>
      <div className="flex items-center justify-between gap-3">
        <div className="w-full max-w-[360px]">
          <Segmented<Type>
            value={type}
            onChange={onType}
            options={[
              { value: 'all', label: 'Both' },
              { value: 'si', label: 'SI only' },
              { value: 'dr', label: 'DR only' },
            ]}
          />
        </div>
        <div className="flex items-center gap-3">
          <span className="tnum text-[13px] text-on-surface-variant">
            {type !== 'dr' && `SI ${si.count} • ${formatMoney(si.amount)}`}
            {type === 'all' && '   '}
            {type !== 'si' && `DR ${dr.count} • ${formatMoney(dr.amount)}`}
          </span>
          <ExportButton
            disabled={!data || data.length === 0}
            onClick={() =>
              saveRowsAsCsv(
                `documents-${type}-${range.from}_${range.to}`,
                ['Type', 'Number', 'Date and time', 'Customer', 'Cashier', 'Lines', 'Quantity', 'Amount', 'Payment', 'Status', 'Related'],
                (data ?? []).map((r) => [r.type, r.number, `${dateOnly(r.at)} ${clockTime(r.at)}`, r.customer, r.cashier, r.lines, r.quantity, r.amount, r.payment, r.status, r.related ?? '']),
              )
            }
          />
        </div>
      </div>
      {error && <Banner icon="error">{error}</Banner>}
      {loading && !data && <Spinner label="Loading" />}
      {data && data.length === 0 && <EmptyState icon="receipt_long" title="No documents in the period" />}
      <div className="flex flex-col gap-2">
        {data?.map((r) => (
          <div key={`${r.type}${r.number}`} className="grid grid-cols-[48px_minmax(0,1fr)_auto] items-center gap-3 rounded-2xl bg-white px-4 py-3 text-[14px] shadow-tile sm:grid-cols-[56px_minmax(0,1.4fr)_minmax(0,1.2fr)_120px_120px_120px]">
            <span className={`rounded-full px-2 py-1 text-center text-[11px] font-semibold ${r.type === 'SI' ? 'bg-brand-tint text-brand' : 'bg-surface-container text-on-surface-variant'}`}>{r.type}</span>
            <span className="min-w-0">
              <span className="block truncate font-medium text-on-surface">{r.number}</span>
              <span className="block truncate text-[12px] text-outline">
                {r.customer} • {r.cashier} • {dateOnly(r.at)} {clockTime(r.at)}
              </span>
              <span className="block truncate text-[12px] text-on-surface-variant sm:hidden">
                {r.status} • {r.payment}
              </span>
            </span>
            <span className="hidden min-w-0 truncate text-[13px] text-on-surface-variant sm:block">
              {r.lines} line{r.lines === 1 ? '' : 's'}, {r.quantity} item{r.quantity === 1 ? '' : 's'}
              {r.related ? ` • ${r.type === 'SI' ? 'from' : 'billed on SI'} ${r.related}` : ''}
            </span>
            <span className="hidden text-[13px] text-on-surface-variant sm:block">{r.status}</span>
            <span className="hidden text-[13px] text-on-surface-variant sm:block">{r.payment}</span>
            <span className="tnum text-right font-semibold text-on-surface">{formatMoney(r.amount)}</span>
          </div>
        ))}
      </div>
    </>
  );
}

function ExportButton({ onClick, disabled = false }: { onClick: () => void; disabled?: boolean }) {
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      className="flex h-11 items-center gap-2 rounded-xl bg-white px-4 text-[13px] font-medium text-brand shadow-sm hover:bg-brand-tint disabled:opacity-50"
    >
      <Icon name="download" className="text-[18px]" />
      Excel (CSV)
    </button>
  );
}

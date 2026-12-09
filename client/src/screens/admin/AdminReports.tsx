import { useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { api } from '../../api';
import { useAsync } from '../../hooks';
import { useSettings } from '../../state/settings';
import { formatMoney } from '../../format';
import { savePeriod, savedPeriod } from '../../period';
import { AdminPage } from '../../components/AdminPage';
import { BarChart } from '../../components/BarChart';
import { RowScroll, fieldClass } from '../../components/FormPage';
import { Banner, Icon, Spinner } from '../../components/ui';
import type { Overview } from '../../types';
import { useBranchChoice } from './shared';
import { setBranch, useScope } from './business';

const row = 'grid items-center gap-2 rounded-xl bg-surface-container-low px-3 py-2 text-[14px] tnum';
const METRICS: { key: 'netSales' | 'receipts' | 'average' | 'discount' | 'returns' | 'voids'; label: string; money: boolean; lowerIsBetter?: boolean }[] = [
  { key: 'netSales', label: 'Net sales', money: true },
  { key: 'receipts', label: 'Receipts', money: false },
  { key: 'average', label: 'Average sale', money: true },
  { key: 'discount', label: 'Discounts', money: true, lowerIsBetter: true },
  { key: 'returns', label: 'Returns', money: true, lowerIsBetter: true },
  { key: 'voids', label: 'Voids', money: false, lowerIsBetter: true },
];

/** Quick periods for the date range, as ISO dates in the business's own time zone. */
function presets(today: string) {
  const day = 86_400_000;
  const iso = (ms: number) => new Date(ms).toISOString().slice(0, 10);
  const t = Date.parse(today);
  return [
    { label: 'Today', from: today, to: today },
    { label: 'Yesterday', from: iso(t - day), to: iso(t - day) },
    { label: 'Last 7 days', from: iso(t - 6 * day), to: today },
    { label: 'This month', from: `${today.slice(0, 8)}01`, to: today },
  ];
}

/** The same number of days straight before from..to, as ISO dates. */
function previousPeriod(from: string, to: string) {
  const day = 86_400_000;
  const f = Date.parse(from);
  const length = Math.round((Date.parse(to) - f) / day) + 1;
  const iso = (ms: number) => new Date(ms).toISOString().slice(0, 10);
  return { from: iso(f - length * day), to: iso(f - day) };
}

function change(now: number, before: number) {
  if (before === 0) return now === 0 ? null : 100;
  return Math.round(((now - before) / Math.abs(before)) * 100);
}

const cols = 'grid-cols-[minmax(0,1.4fr)_70px_repeat(5,minmax(0,1fr))]';

/** The top-level picture across branches: the headline figures, then a chart for each question a head office asks. */
export function AdminReports() {
  const { settings } = useSettings();
  const [params] = useSearchParams();
  const today = new Intl.DateTimeFormat('en-CA', { timeZone: settings.timeZone || undefined }).format(new Date());
  const saved = savedPeriod();
  const [from, setFrom] = useState(saved?.from ?? today);
  const [to, setTo] = useState(saved?.to ?? saved?.from ?? today);
  const { branches } = useBranchChoice('reports.allbranches');
  const { business, branch } = useScope();
  // At head office with separate businesses the choices are the businesses, not this database's branches.
  const tenants = useAsync(() => api.hqTenants(), 'hq-tenants');
  const businesses = tenants.data?.filter((t) => !t.isHq) ?? null;

  // A branch card's shortcut arrives as ?branch=<id>.
  const preset = useRef(false);
  useEffect(() => {
    const wanted = Number(params.get('branch'));
    if (!preset.current && wanted && branches.some((b) => b.id === wanted)) {
      preset.current = true;
      setBranch(wanted);
    }
  }, [params, branches]);

  const period = (next: { from?: string; to?: string }) => {
    const f = next.from ?? from;
    const t = next.to ?? to;
    setFrom(f);
    setTo(t);
    savePeriod(f, t);
  };

  const overview = useAsync(() => api.adminOverview(from, to, branch ?? undefined, business ?? undefined), `admin-overview:${from}:${to}:${branch}:${business}`, { keepPrevious: true });
  const top = useAsync(() => api.adminTopProducts(from, to, branch ?? undefined, business ?? undefined), `admin-top:${from}:${to}:${branch}:${business}`, { keepPrevious: true });
  const prev = previousPeriod(from, to);
  const before = useAsync(() => api.adminOverview(prev.from, prev.to, branch ?? undefined, business ?? undefined), `admin-overview:${prev.from}:${prev.to}:${branch}:${business}`, { keepPrevious: true });
  // The comparison always lists every branch, whatever the filter above is set to.
  const everyone = useAsync(() => api.adminOverview(from, to), `admin-overview:${from}:${to}:null:null`, { keepPrevious: true });
  const [picked, setPicked] = useState<string[]>([]);
  const stock = useAsync(() => api.adminStock(), 'admin-stock');
  const o = overview.data;
  const shownStock = (stock.data ?? []).filter((s) => (businesses ? business === null || s.code === business : branch === null || s.branchId === branch));

  const day = (iso: string) => new Intl.DateTimeFormat(settings.locale || undefined, { day: 'numeric', month: 'short', timeZone: 'UTC' }).format(new Date(iso));
  const empty = !!o && o.totals.receipts === 0;

  return (
    <AdminPage title="Reports across branches" pickBusiness pickBranch="reports.allbranches" allBranches allLabel="All businesses">
      <div className="flex flex-wrap items-end gap-3 rounded-[18px] bg-white p-4 shadow-tile">
        <div className="flex w-full flex-wrap gap-2">
          {presets(today).map((p) => {
            const on = p.from === from && p.to === to;
            return (
              <button
                key={p.label}
                type="button"
                aria-pressed={on}
                onClick={() => period({ from: p.from, to: p.to })}
                className={`h-10 rounded-full px-4 text-[13px] font-medium ${on ? 'bg-brand text-white' : 'bg-surface-container-low text-on-surface-variant hover:bg-surface-container'}`}
              >
                {p.label}
              </button>
            );
          })}
        </div>
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          From
          <input type="date" value={from} max={to} onChange={(e) => period({ from: e.target.value })} className={`${fieldClass} tnum`} />
        </label>
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          To
          <input type="date" value={to} min={from} onChange={(e) => period({ to: e.target.value })} className={`${fieldClass} tnum`} />
        </label>
      </div>

      {overview.error && <Banner icon="error">{overview.error}</Banner>}
      {overview.loading && !o && <Spinner label="Loading the figures" />}
      {!!o?.unavailable?.length && (
        <Banner icon="warning" tone="warn">
          Not included, could not be reached just now: {o.unavailable.join(', ')}.
        </Banner>
      )}
      {empty && (
        <Banner icon="info" tone="warn">
          No sales in this period. Pick other dates to see the charts.
        </Banner>
      )}

      {o && (
        <>
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-3">
            <Kpi icon="payments" label="Net sales" value={formatMoney(o.totals.netSales)} delta={before.data ? change(o.totals.netSales, before.data.totals.netSales) : null} strong />
            <Kpi icon="receipt_long" label="Receipts" value={String(o.totals.receipts)} delta={before.data ? change(o.totals.receipts, before.data.totals.receipts) : null} />
            <Kpi icon="shopping_bag" label="Average sale" value={formatMoney(o.totals.average)} />
            <Kpi icon="sell" label="Discounts" value={formatMoney(o.totals.discount)} />
            <Kpi icon="assignment_return" label="Returns" value={formatMoney(o.totals.returns)} />
            <Kpi icon="block" label="Voids" value={String(o.totals.voids)} />
          </div>

          <BarChart title="Sales per day" columns format={formatMoney} bars={o.days.map((d) => ({ label: day(d.date), value: d.sales, note: `${d.receipts} receipts` }))} />

          <div className="grid grid-cols-1 gap-4 xl:grid-cols-2">
            {(businesses ? business === null : branch === null) && (
              <BarChart title="Net sales by branch" format={formatMoney} bars={[...o.branches].sort((a, b) => b.netSales - a.netSales).map((b) => ({ label: b.name, value: b.netSales, note: `${b.receipts} receipts` }))} />
            )}
            <BarChart title="Paid by" format={formatMoney} bars={o.tenders.map((t) => ({ label: t.method, value: t.amount, note: `${t.count} payments` }))} />
            <BarChart title="Sales by category" format={formatMoney} bars={o.categories.slice(0, 8).map((c) => ({ label: c.category, value: c.amount, note: `${c.quantity} units` }))} />
            <BarChart title="Best sellers" format={formatMoney} bars={(top.data ?? []).slice(0, 8).map((p) => ({ label: p.name, value: p.amount, note: `${p.quantity} sold` }))} />
            {shownStock.length > 1 && (
              <BarChart title="Products out of stock or running low" format={(n) => `${n}`} bars={shownStock.map((s) => ({ label: s.name, value: s.outOfStock + s.low, note: `${s.outOfStock} out, ${s.low} low` }))} />
            )}
            {shownStock.length > 1 && <BarChart title="Units on hand" format={(n) => `${n}`} bars={shownStock.map((s) => ({ label: s.name, value: s.units }))} />}
          </div>

          {everyone.data && everyone.data.branches.length > 1 && (
            <Compare rows={everyone.data.branches} picked={picked} onPick={setPicked} />
          )}

          <section className="flex flex-col gap-2 rounded-[18px] bg-white p-5 shadow-tile">
            <h2 className="flex items-center gap-2 font-serif text-[18px] text-on-surface">
              <Icon name="table_chart" className="text-[20px] text-outline" />
              The figures by branch
            </h2>
            <RowScroll min="min-w-[900px]">
              <div className={`${row} ${cols} !bg-transparent py-0 text-[12px] font-medium text-outline`}>
                <span>Branch</span>
                <span className="text-right">Receipts</span>
                <span className="text-right">Gross</span>
                <span className="text-right">Discount</span>
                <span className="text-right">Sales</span>
                <span className="text-right">Returns</span>
                <span className="text-right">Net</span>
              </div>
              {[...o.branches, ...(o.branches.length > 1 ? [o.totals] : [])].map((r, i, all) => (
                <div key={r.name} className={`${row} ${cols} ${i === all.length - 1 && o.branches.length > 1 ? 'font-semibold' : ''}`}>
                  <span className="truncate">{r.name}</span>
                  <span className="text-right">{r.receipts}</span>
                  <span className="text-right">{formatMoney(r.gross)}</span>
                  <span className="text-right">{formatMoney(r.discount)}</span>
                  <span className="text-right">{formatMoney(r.sales)}</span>
                  <span className="text-right">{formatMoney(r.returns)}</span>
                  <span className="text-right">{formatMoney(r.netSales)}</span>
                </div>
              ))}
            </RowScroll>
          </section>
        </>
      )}
    </AdminPage>
  );
}

function Kpi({ icon, label, value, delta = null, strong = false }: { icon: string; label: string; value: string; delta?: number | null; strong?: boolean }) {
  return (
    <div className={`flex flex-col gap-2 rounded-2xl p-4 shadow-tile ${strong ? 'bg-brand text-white' : 'bg-white'}`}>
      <Icon name={icon} className={`text-[22px] ${strong ? 'text-white/80' : 'text-brand'}`} />
      <span className="tnum text-[clamp(20px,2vw,26px)] font-bold leading-tight [overflow-wrap:anywhere]">{value}</span>
      <span className={`text-[12px] ${strong ? 'text-white/80' : 'text-outline'}`}>
        {label}
        {delta !== null && (
          <span className={`ml-2 font-semibold ${strong ? 'text-white' : delta >= 0 ? 'text-brand' : 'text-amber-warn'}`}>
            {delta >= 0 ? '+' : ''}
            {delta}% vs before
          </span>
        )}
      </span>
    </div>
  );
}

/** Pick two or more branches (or businesses) and read them side by side; the best figure in each row is marked. */
function Compare({ rows, picked, onPick }: { rows: Overview['branches']; picked: string[]; onPick: (names: string[]) => void }) {
  const chosen = rows.filter((r) => picked.includes(r.name));
  const shown = chosen.length >= 2 ? chosen : rows;
  const toggle = (name: string) => onPick(picked.includes(name) ? picked.filter((n) => n !== name) : [...picked, name]);
  const template = { gridTemplateColumns: `minmax(0,1.2fr) repeat(${shown.length}, minmax(0,1fr))` };
  return (
    <section className="flex flex-col gap-3 rounded-[18px] bg-white p-5 shadow-tile">
      <h2 className="flex items-center gap-2 font-serif text-[18px] text-on-surface">
        <Icon name="compare_arrows" className="text-[20px] text-outline" />
        Compare branches
      </h2>
      <div className="flex flex-wrap gap-2">
        {rows.map((r) => (
          <button
            key={r.name}
            type="button"
            aria-pressed={picked.includes(r.name)}
            onClick={() => toggle(r.name)}
            className={`h-11 rounded-full px-4 text-[13px] font-medium ${picked.includes(r.name) ? 'bg-brand text-white' : 'bg-surface-container-low text-on-surface-variant hover:bg-surface-container'}`}
          >
            {r.name}
          </button>
        ))}
      </div>
      <p className="text-[12px] text-outline">{chosen.length >= 2 ? `Comparing ${chosen.length} of ${rows.length}.` : 'Pick two or more to compare; all are shown until then.'}</p>
      <RowScroll min="min-w-[560px]">
        <div className="grid items-center gap-2 px-3 text-[12px] font-medium text-outline" style={template}>
          <span />
          {shown.map((r) => (
            <span key={r.name} className="truncate text-right">
              {r.name}
            </span>
          ))}
        </div>
        {METRICS.map((m) => {
          const values = shown.map((r) => r[m.key]);
          const best = m.lowerIsBetter ? Math.min(...values) : Math.max(...values);
          return (
            <div key={m.key} className={`${row} mt-1`} style={template}>
              <span className="text-on-surface-variant">{m.label}</span>
              {shown.map((r, i) => (
                <span key={r.name} className={`text-right ${values[i] === best && new Set(values).size > 1 ? 'font-bold text-brand' : ''}`}>
                  {m.money ? formatMoney(values[i]) : values[i]}
                </span>
              ))}
            </div>
          );
        })}
      </RowScroll>
      <BarChart title="Net sales" format={formatMoney} bars={[...shown].sort((a, b) => b.netSales - a.netSales).map((r) => ({ label: r.name, value: r.netSales, note: `${r.receipts} receipts` }))} />
    </section>
  );
}

import { Link } from 'react-router-dom';
import { api } from '../api';
import { AppHeader } from '../components/AppHeader';
import { Banner, Icon, Spinner } from '../components/ui';
import { clockTime, formatMoney } from '../format';
import { useAsync } from '../hooks';
import { useAuth } from '../state/auth';

const panel = 'rounded-[20px] border border-outline-variant/40 bg-white p-5 shadow-sm sm:p-7';
const action = 'flex min-h-11 items-center gap-2 rounded-xl bg-surface-container-low px-3 py-2 text-sm font-medium text-on-surface hover:text-brand';

export function Dashboard() {
  const { data, error, loading, refresh } = useAsync(() => api.dashboard(), 'station-overview');
  const { can } = useAuth();
  const register = can('register.use') || can('counter.use');
  const reconcile = can('audit.view') || can('till.manage');

  return <div className="min-h-full bg-surface">
    <AppHeader />
    <main className="mx-auto grid w-full max-w-[1180px] gap-4 px-4 py-5 sm:px-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-balance font-serif text-[26px] leading-none text-on-surface">Station overview</h1>
          {data && <p className="mt-2 text-sm text-outline">{data.branch} · Updated {clockTime(data.at)}</p>}
        </div>
        <div className="flex flex-wrap gap-2">
          {register && <Link to="/register" className="flex min-h-11 items-center gap-2 rounded-xl bg-brand px-4 text-sm font-semibold text-white">
            <Icon name="point_of_sale" /> Open register
          </Link>}
          <button type="button" onClick={() => void refresh()} className={action}><Icon name="refresh" /> Refresh</button>
        </div>
      </div>
      {error && <Banner icon="error">{error}</Banner>}
      {loading && !data && <Spinner label="Loading station overview" />}
      {data && <>
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
          {[
            { title: 'Sales today', value: formatMoney(data.sales), description: `${data.transactions} completed sales` },
            { title: 'Fuel dispensed today', value: `${data.liters.toLocaleString(undefined, { minimumFractionDigits: 3 })} L`, description: `${data.activePumps} active pump positions` },
            { title: 'Unassigned fuel', value: String(data.pendingCount), description: `${formatMoney(data.pendingAmount)} awaiting checkout` },
            { title: 'Till status', value: data.openTill ? 'Open' : 'Closed',
              description: data.openTill ? `${data.openTill.cashier} · ${clockTime(data.openTill.openedAt)}` : data.zReadingDone ? 'Z-reading completed' : 'No open till' },
          ].map((card) => <section key={card.title} className={panel}>
            <h2 className="text-sm font-medium text-outline">{card.title}</h2>
            <p className="tnum mt-1 break-words text-2xl font-semibold">{card.value}</p>
            <p className="mt-1 text-sm text-outline">{card.description}</p>
          </section>)}
        </div>
        <div className="grid gap-4 lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
          <section className={panel}>
            <h2 className="mb-3 text-balance font-serif text-xl">Dispensed by fuel grade</h2>
            {data.fuelByGrade.length ? <div className="overflow-auto">
              <table className="w-full text-left text-sm">
                <thead className="text-outline"><tr><th className="pb-2">Grade</th><th className="pb-2 text-right">Liters</th><th className="pb-2 text-right">Dispenser amount</th></tr></thead>
                <tbody>{data.fuelByGrade.map((row) => <tr key={row.grade} className="border-t border-outline-variant/40">
                  <td className="py-2 font-medium">{row.grade}</td>
                  <td className="tnum py-2 text-right">{row.liters.toFixed(3)}</td>
                  <td className="tnum py-2 text-right">{formatMoney(row.amount)}</td>
                </tr>)}</tbody>
              </table>
            </div> : <p className="text-sm text-outline">
              {data.activePumps ? 'Fuel recorded today appears here.' : 'Set up fuel grades and pump positions in Maintenance.'}
            </p>}
            {!data.activePumps && can('products.manage') && <Link to="/maintenance/fuel" className="mt-3 inline-flex text-sm font-medium text-brand underline">Set up fuel grades</Link>}
          </section>
          <section className={panel}>
            <h2 className="mb-3 text-balance font-serif text-xl">Last closed shift</h2>
            {data.lastShift ? <dl className="grid gap-2 text-sm">
              <div className="flex justify-between gap-2"><dt>Cash variance</dt><dd className="tnum font-medium">{formatMoney(data.lastShift.variance ?? 0)}</dd></div>
              <div className="flex justify-between gap-2"><dt>Pump meters with a difference</dt><dd className="tnum font-medium">{data.meterDifferences}</dd></div>
            </dl> : <p className="text-sm text-outline">Closed-shift readings appear here after the first shift closes.</p>}
            {reconcile && <Link to="/reports/fuel-reconciliation" className="mt-3 inline-flex text-sm font-medium text-brand underline">View fuel reconciliation</Link>}
          </section>
        </div>
        <div className="flex flex-wrap gap-2">
          {can('till.manage') && <Link className={action} to="/shifts"><Icon name="payments" /> Till &amp; shifts</Link>}
          {can('audit.view') && <Link className={action} to="/reports/bir"><Icon name="receipt_long" /> BIR sales summary</Link>}
          {can('staff.manage') && <Link className={action} to="/maintenance/users"><Icon name="badge" /> Station users</Link>}
        </div>
      </>}
    </main>
  </div>;
}

import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { AppHeader } from '../components/AppHeader';
import { Banner, EmptyState, Icon, Spinner } from '../components/ui';
import { formatMoney } from '../format';

export function Customers() {
  const [params, setParams] = useSearchParams();
  const [search, setSearch] = useState(params.get('q') ?? '');
  const term = search.trim();
  const list = useAsync(() => api.customers(undefined, term), `invoice-customers:${term}`);
  const selectedId = Number(params.get('id')) || null;
  const selected = list.data?.find((customer) => customer.id === selectedId) ?? list.data?.[0];
  const details = useAsync(() => selected ? api.customer(selected.id) : Promise.resolve(null), `customer:${selected?.id ?? ''}`, { keepPrevious: false });
  const customer = details.data;

  return <div className="flex min-h-full flex-col bg-surface">
    <AppHeader />
    <main className="mx-auto grid w-full max-w-[1180px] gap-4 px-4 py-5 sm:px-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-balance font-serif text-2xl">Invoice customers</h1>
        <Link to="/customers/new" className="flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-sm font-semibold text-white">
          <Icon name="person_add" /> Add customer
        </Link>
      </div>
      <label className="flex h-12 items-center gap-2 rounded-xl border border-outline-variant/50 bg-white px-3">
        <Icon name="search" className="text-outline" />
        <input className="min-w-0 flex-1 bg-transparent" type="search" value={search}
          placeholder="Search name, company, mobile or TIN" aria-label="Search invoice customers"
          onChange={(event) => setSearch(event.target.value)} />
      </label>
      {list.error && <Banner icon="error">{list.error}</Banner>}
      {list.loading && !list.data && <Spinner label="Loading invoice customers" />}
      {list.data?.length === 0 && <EmptyState icon="person_search" title={term ? 'No matching customers' : 'No saved customers'}
        hint={term ? 'Try a different search.' : 'Add a customer when you need to save their details for future invoices.'} />}
      <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
        {!!list.data?.length && <div className="grid gap-2">
          {list.data.map((row) => <button type="button" key={row.id} aria-pressed={row.id === selected?.id}
            className={row.id === selected?.id ? 'rounded-xl border border-brand bg-brand-tint p-3 text-left' : 'rounded-xl border border-outline-variant/40 bg-white p-3 text-left hover:border-brand'}
            onClick={() => setParams({ id: String(row.id) }, { replace: true })}>
            <span className="block truncate font-medium">{row.name}</span>
            <span className="block truncate text-sm text-outline">{[row.company, row.mobile].filter(Boolean).join(' · ')}</span>
          </button>)}
        </div>}
        {details.error && <Banner icon="error">{details.error}</Banner>}
        {selected && details.loading && <Spinner label="Loading customer details" />}
        {customer && <section className="grid gap-6 rounded-[20px] bg-white p-5 shadow-tile sm:p-8">
          <div className="flex justify-between gap-3">
            <h2 className="text-balance font-serif text-xl">{customer.summary.name}</h2>
            <Link className="shrink-0 rounded-lg bg-brand-tint px-3 py-2 text-sm font-medium text-brand"
              to={`/customers/${customer.summary.id}/edit`}>Edit details</Link>
          </div>
          <dl className="grid gap-x-4 gap-y-3 text-sm sm:grid-cols-2">
            {[
              ['Company', customer.summary.company], ['TIN', customer.tin], ['Mobile', customer.summary.mobile],
              ['Email', customer.summary.email], ['Billing address', customer.address],
            ].map(([label, value]) => <div key={label} className="min-w-0">
              <dt className="text-outline">{label}</dt><dd className="break-words font-medium">{value || '—'}</dd>
            </div>)}
          </dl>
          {customer.recentOrders.some((sale) => sale.status === 'Completed') && <div className="grid gap-2 border-t border-outline-variant/40 pt-3">
            <h3 className="font-semibold">Recent invoices</h3>
            {customer.recentOrders.filter((sale) => sale.status === 'Completed').map((sale) =>
              <Link key={sale.number} to={`/invoice/${encodeURIComponent(sale.number)}`}
                className="flex justify-between gap-3 rounded-lg bg-surface-container-low px-3 py-2 text-sm hover:text-brand">
                <span>{sale.number}</span><span className="tnum font-medium">{formatMoney(sale.money.total)}</span>
              </Link>)}
          </div>}
        </section>}
      </div>
    </main>
  </div>;
}

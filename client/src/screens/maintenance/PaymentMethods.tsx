import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Card, actionClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, Icon, Spinner } from '../../components/ui';
import type { TenderSetup } from '../../types';

const ASKS: { key: 'askReference' | 'askBank' | 'askDate'; label: string }[] = [
  { key: 'askReference', label: 'Transaction reference #' },
  { key: 'askBank', label: 'Bank / card' },
  { key: 'askDate', label: 'Date' },
];

/** Card, GCash and Maya plus any way to pay the business adds: whether the till offers each, and which details the cashier must enter when one is used. */
export function PaymentMethods() {
  const loaded = useAsync(() => api.tenders(), 'tenders');
  return (
    <MaintenancePage title="Payment methods">
      {loaded.data ? <Form initial={loaded.data} /> : loaded.error ? <Banner icon="error">{loaded.error}</Banner> : <Spinner />}
    </MaintenancePage>
  );
}

function Form({ initial }: { initial: TenderSetup[] }) {
  const [rows, setRows] = useState(initial);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const set = (index: number, change: Partial<TenderSetup>) =>
    setRows((current) => current.map((r, i) => (i === index ? { ...r, ...change } : r)));
  const add = () => setRows((current) => [...current, { id: null, method: 'Other', name: '', enabled: true, askReference: true, askBank: false, askDate: true }]);
  const remove = (index: number) => setRows((current) => current.filter((_, i) => i !== index));

  const save = async () => {
    setError(null);
    setNotice(null);
    try {
      setRows(await api.saveTenders(rows.map((r) => ({ ...r, name: r.name?.trim() ?? null }))));
      setNotice('Saved.');
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  const box = 'h-5 w-5 accent-brand';
  return (
    <Card>
      {error && <Banner icon="error">{error}</Banner>}
      {notice && (
        <Banner tone="info" icon="check_circle" onDismiss={() => setNotice(null)}>
          {notice}
        </Banner>
      )}
      <div className="overflow-x-auto">
      <div className="grid min-w-[780px] grid-cols-[minmax(0,1fr)_repeat(4,140px)_48px] items-center gap-y-1 text-[14px] text-on-surface">
        <span />
        <span className="text-center text-[12px] font-medium text-outline">Offered</span>
        {ASKS.map((a) => (
          <span key={a.key} className="text-center text-[12px] font-medium text-outline">
            {a.label}
          </span>
        ))}
        <span />
        {rows.map((r, index) => {
          const label = r.name || 'new method';
          return (
            <div key={r.id ?? `${r.method}-${index}`} className="contents">
              {r.method === 'Other' ? (
                <input
                  value={r.name ?? ''}
                  onChange={(e) => set(index, { name: e.target.value })}
                  maxLength={40}
                  placeholder="Name, e.g. Bank transfer"
                  aria-label="Payment method name"
                  className="mr-3 h-12 min-w-0 rounded-xl border border-outline-variant bg-white px-3 text-[15px] font-medium text-on-surface outline-none focus:border-brand"
                />
              ) : (
                <span className="flex h-12 items-center font-medium">{r.method}</span>
              )}
              <label className="flex h-12 items-center justify-center">
                <input type="checkbox" checked={r.enabled} onChange={(e) => set(index, { enabled: e.target.checked })} aria-label={`Offer ${label}`} className={box} />
              </label>
              {ASKS.map((a) => (
                <label key={a.key} className="flex h-12 items-center justify-center">
                  <input
                    type="checkbox"
                    checked={r[a.key]}
                    disabled={!r.enabled}
                    onChange={(e) => set(index, { [a.key]: e.target.checked })}
                    aria-label={`${label}: ask for ${a.label}`}
                    className={`${box} disabled:opacity-40`}
                  />
                </label>
              ))}
              {r.method === 'Other' ? (
                <button type="button" onClick={() => remove(index)} aria-label={`Remove ${label}`} className="flex h-12 w-12 items-center justify-center rounded-xl text-outline hover:bg-surface-container-low">
                  <Icon name="close" className="text-[20px]" />
                </button>
              ) : (
                <span />
              )}
            </div>
          );
        })}
      </div>
      </div>
      <div className="flex items-center justify-between">
        <button type="button" onClick={add} className="flex h-12 items-center gap-2 rounded-xl px-3 text-[14px] font-semibold text-brand hover:bg-surface-container-low">
          <Icon name="add" className="text-[20px]" />
          Add payment method
        </button>
        <button type="button" onClick={() => void save()} className={actionClass}>
          Save
        </button>
      </div>
    </Card>
  );
}

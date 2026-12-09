import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Card, RowLabels, actionClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner } from '../../components/ui';
import type { TaxClass } from '../../types';

/** The tax rates products can use; the business default applies to a product with none chosen. */
export function Tax() {
  return (
    <MaintenancePage title="Tax classes">
      <Card>
        <TaxClassEditor />
      </Card>
    </MaintenancePage>
  );
}

/** Each tax class's name and rate (entered as a percentage, stored as a fraction). */
function TaxClassEditor() {
  const classes = useAsync<TaxClass[]>(() => api.taxClasses(), 'tax-classes');
  const [error, setError] = useState<string | null>(null);

  const save = async (tax: TaxClass, name: string, percent: string, zeroRated: boolean) => {
    setError(null);
    try {
      await api.updateTaxClass(tax.id, name, Number(percent) / 100, zeroRated);
      classes.reload();
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  return (
    <div className="flex flex-col gap-2">
      <div className="text-[12px] text-outline">Tax classes (a new order uses the rate in force when its lines are written)</div>
      {error && <Banner icon="error">{error}</Banner>}
      <RowLabels first="Name" second="Rate %" />
      {classes.data?.map((tax) => (
        <TaxClassRow key={`${tax.id}:${tax.rate}:${tax.name}:${tax.zeroRated}`} tax={tax} onSave={save} />
      ))}
    </div>
  );
}

function TaxClassRow({ tax, onSave }: { tax: TaxClass; onSave: (tax: TaxClass, name: string, percent: string, zeroRated: boolean) => Promise<void> }) {
  const [name, setName] = useState(tax.name);
  const [zeroRated, setZeroRated] = useState(tax.zeroRated);
  const [percent, setPercent] = useState(String(Math.round(tax.rate * 10000) / 100));
  const input = 'h-11 rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';

  return (
    <div className="grid grid-cols-[1fr_96px_auto_auto] items-center gap-2">
      <input value={name} onChange={(e) => setName(e.target.value)} aria-label="Tax class name" className={input} />
      <input value={percent} onChange={(e) => setPercent(e.target.value)} inputMode="decimal" aria-label="Rate in percent" className={`tnum ${input}`} />
      {Number(percent) === 0 ? (
        <label className="flex items-center gap-1.5 text-[13px] text-on-surface">
          <input type="checkbox" checked={zeroRated} onChange={(e) => setZeroRated(e.target.checked)} className="h-5 w-5 accent-brand" />
          Zero-rated
        </label>
      ) : (
        <span />
      )}
      <button type="button" onClick={() => void onSave(tax, name, percent, zeroRated)} className={actionClass}>
        Save %
      </button>
    </div>
  );
}


import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Card, Field, actionClass, fieldClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, Spinner } from '../../components/ui';
import { formatMoney } from '../../format';
import type { Loyalty as LoyaltySettings } from '../../types';

/** Whether customers earn points, how much they spend for one, and what one is worth when they pay with it. */
export function Loyalty() {
  const loaded = useAsync(() => api.loyalty(), 'loyalty');
  return (
    <MaintenancePage title="Loyalty points">
      {loaded.data ? <LoyaltyForm initial={loaded.data} /> : loaded.error ? <Banner icon="error">{loaded.error}</Banner> : <Spinner />}
    </MaintenancePage>
  );
}

function LoyaltyForm({ initial }: { initial: LoyaltySettings }) {
  const [enabled, setEnabled] = useState(initial.pointsEnabled);
  const [spend, setSpend] = useState(String(initial.spendPerPoint));
  const [value, setValue] = useState(String(initial.pointValue));
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const save = async () => {
    setError(null);
    setNotice(null);
    try {
      await api.saveLoyalty({ pointsEnabled: enabled, spendPerPoint: Number(spend), pointValue: Number(value) });
      setNotice('Saved.');
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  return (
    <Card>
      {error && <Banner icon="error">{error}</Banner>}
      {notice && (
        <Banner tone="info" icon="check_circle" onDismiss={() => setNotice(null)}>
          {notice}
        </Banner>
      )}
      <label className="flex items-center gap-3 text-[14px] text-on-surface">
        <input type="checkbox" checked={enabled} onChange={(e) => setEnabled(e.target.checked)} className="h-5 w-5 accent-brand" />
        Customers earn points
      </label>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Field label="Spend for 1 point" hint={`${formatMoney(Number(spend) * 10 || 0)} earns 10 points`}>
          <input type="number" min={0.01} step="0.01" inputMode="decimal" value={spend} onChange={(e) => setSpend(e.target.value)} className={`${fieldClass} tnum`} />
        </Field>
        <Field label="1 point is worth" hint={`100 points pay ${formatMoney(Number(value) * 100 || 0)}`}>
          <input type="number" min={0.01} step="0.01" inputMode="decimal" value={value} onChange={(e) => setValue(e.target.value)} className={`${fieldClass} tnum`} />
        </Field>
      </div>
      <div className="flex justify-end">
        <button type="button" onClick={() => void save()} className={actionClass}>
          Save
        </button>
      </div>
    </Card>
  );
}

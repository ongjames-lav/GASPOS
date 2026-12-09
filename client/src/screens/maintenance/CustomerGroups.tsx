import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Card, actionClass, fieldClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner } from '../../components/ui';
import { useAuth } from '../../state/auth';
import type { CustomerGroup } from '../../types';

/**
 * Customer groups (trade, contractor, Gold ...): each has a default discount on the whole order. Renaming and the
 * default discount need settings.manage; the groups' special prices are on Products > Prices.
 */
export function CustomerGroups() {
  const { can } = useAuth();
  const canEditGroups = can('settings.manage');
  const groups = useAsync<CustomerGroup[]>(() => api.customerGroups(), 'customer-groups');
  const [error, setError] = useState<string | null>(null);
  const [newName, setNewName] = useState('');

  const run = async (work: () => Promise<unknown>) => {
    setError(null);
    try {
      await work();
      groups.reload();
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  return (
    <MaintenancePage title="Customer groups">
      <Card>
        {error && <Banner icon="error">{error}</Banner>}
        <div className="grid grid-cols-[minmax(0,1fr)_112px_auto] gap-2 text-[12px] font-medium text-outline" aria-hidden="true">
          <span>Group</span>
          <span>Order discount %</span>
          <span />
        </div>
        {groups.data?.map((g) => (
          <GroupRow
            key={`${g.id}:${g.name}:${g.defaultDiscountPercent}`}
            group={g}
            canEdit={canEditGroups}
            onSave={(name, percent) => run(() => api.updateCustomerGroup(g.id, name, percent, g.sort))}
          />
        ))}
        {canEditGroups && (
          <div className="grid grid-cols-[minmax(0,1fr)_auto] items-end gap-2 border-t border-surface-container pt-3">
            <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
              New group
              <input value={newName} onChange={(e) => setNewName(e.target.value)} className={fieldClass} />
            </label>
            <button
              type="button"
              disabled={!newName.trim()}
              onClick={() =>
                void run(async () => {
                  await api.createCustomerGroup(newName.trim(), 0, (groups.data?.length ?? 0) + 1);
                  setNewName('');
                })
              }
              className={`${actionClass} disabled:opacity-50`}
            >
              Add group
            </button>
          </div>
        )}
      </Card>

    </MaintenancePage>
  );
}

function GroupRow({
  group,
  canEdit,
  onSave,
}: {
  group: CustomerGroup;
  canEdit: boolean;
  onSave: (name: string, percent: number) => Promise<void>;
}) {
  const [name, setName] = useState(group.name);
  const [percent, setPercent] = useState(String(group.defaultDiscountPercent));
  const changed = name !== group.name || Number(percent) !== group.defaultDiscountPercent;

  return (
    <div className="grid grid-cols-[minmax(0,1fr)_112px_auto] items-center gap-2">
      {canEdit ? (
        <>
          <input value={name} onChange={(e) => setName(e.target.value)} aria-label="Group name" className={fieldClass} />
          <input
            value={percent}
            onChange={(e) => setPercent(e.target.value)}
            inputMode="decimal"
            aria-label={`${group.name} order discount percent`}
            className={`${fieldClass} tnum text-right`}
          />
        </>
      ) : (
        <>
          <span className="px-3 text-[14px] text-on-surface">{group.name}</span>
          <span className="tnum px-3 text-right text-[14px] text-on-surface">{group.defaultDiscountPercent}%</span>
        </>
      )}
      <span className="flex gap-1">
        {canEdit && (
          <button type="button" disabled={!changed} onClick={() => void onSave(name, Number(percent))} className={`${actionClass} disabled:opacity-50`}>
            Save
          </button>
        )}
      </span>
    </div>
  );
}

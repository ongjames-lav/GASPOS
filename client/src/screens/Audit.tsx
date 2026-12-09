import { useState } from 'react';
import { api } from '../api';
import { useAsync } from '../hooks';
import { dayAndTime } from '../format';
import { AppHeader } from '../components/AppHeader';
import { Chip, Spinner, EmptyState, Banner } from '../components/ui';
import type { AuditEvent } from '../types';

/** The entity types this app's writes log under — not an exhaustive enum, just what exists today. */
const ENTITY_TYPES = ['Session', 'Shift', 'CashMovement', 'ZReading', 'Payment', 'FuelDelivery', 'FuelGrade', 'FuelPosition', 'ReturnRequest', 'Order', 'Settings'];
const LABELS: Record<string, string> = {
  Session: 'Sign-ins', CashMovement: 'Cash movements', ZReading: 'Z-readings', ReturnRequest: 'Refunds',
  Order: 'Transactions', FuelDelivery: 'Fuel dispensing', FuelGrade: 'Fuel grades', FuelPosition: 'Pump positions',
};
const activityLabel = (action: string) => action.replace(/Order(?=[A-Z]|$)/g, 'Transaction').replace(/([a-z])([A-Z])/g, '$1 $2');
const PAGE_SIZE = 50;

/**
 * Manager-only: an append-only record of sensitive writes — shift opens, cash movements,
 * Z-readings, payments, return approvals. The server enforces the Manager check; this screen
 * is reachable only because the nav only offers it to one.
 */
export function Audit() {
  const [entityType, setEntityType] = useState<string | null>(null);
  const [page, setPage] = useState(1);

  const result = useAsync(
    () => api.audit({ entityType: entityType ?? undefined, page, pageSize: PAGE_SIZE }),
    `${entityType ?? 'all'}:${page}`,
  );

  const data = result.data;
  const pages = data ? Math.max(1, Math.ceil(data.total / PAGE_SIZE)) : 1;

  const chooseEntity = (value: string | null) => {
    setEntityType(value);
    setPage(1);
  };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />

      <main className="mx-auto w-full max-w-[1280px] flex flex-1 flex-col gap-4 px-6 py-5">
        <div>
          <h1 className="font-serif text-[24px] text-on-surface">Audit log</h1>
          <p className="text-[13px] text-outline">
            {data ? `${data.total} event${data.total === 1 ? '' : 's'}` : 'Loading'}
          </p>
        </div>

        <div className="flex gap-2 overflow-x-auto pb-1">
          <Chip active={entityType === null} onClick={() => chooseEntity(null)}>
            All
          </Chip>
          {ENTITY_TYPES.map((type) => (
            <Chip key={type} active={entityType === type} onClick={() => chooseEntity(type)}>
              {LABELS[type] ?? type}
            </Chip>
          ))}
        </div>

        {result.error && <Banner icon="error">{result.error}</Banner>}
        {result.loading && <Spinner label="Loading the audit log" />}

        {data && data.items.length === 0 && (
          <EmptyState icon="history" title="Nothing here yet" hint="Sensitive writes will appear as they happen." />
        )}

        {data && data.items.length > 0 && (
          <div className="flex flex-col gap-2 rounded-2xl bg-white p-2 shadow-tile">
            {data.items.map((event) => (
              <AuditRow key={event.id} event={event} />
            ))}
          </div>
        )}

        {pages > 1 && (
          <div className="flex items-center justify-between pt-2 text-[13px] text-on-surface-variant">
            <button
              type="button"
              disabled={page <= 1}
              onClick={() => setPage((value) => value - 1)}
              className="h-10 rounded-xl px-3 font-medium text-on-surface hover:bg-surface-container disabled:opacity-30"
            >
              Previous
            </button>
            <span className="tnum">
              Page {page} of {pages}
            </span>
            <button
              type="button"
              disabled={page >= pages}
              onClick={() => setPage((value) => value + 1)}
              className="h-10 rounded-xl px-3 font-medium text-on-surface hover:bg-surface-container disabled:opacity-30"
            >
              Next
            </button>
          </div>
        )}
      </main>
    </div>
  );
}

/** Pretty-prints a stored JSON value; anything that is not JSON is shown as it is. */
function pretty(json: string): string {
  try {
    return JSON.stringify(JSON.parse(json), null, 2);
  } catch {
    return json;
  }
}

/** A row opens to show the values involved: what the record held before and after (RMO 24-2023 activity log). */
function AuditRow({ event }: { event: AuditEvent }) {
  const values: [string, string][] = [];
  if (event.oldValuesJson) values.push(['Before', event.oldValuesJson]);
  if (event.newValuesJson) values.push(['After', event.newValuesJson]);

  const summary = (
    <div className="flex items-center gap-4 text-[13px]">
      <span className="tnum w-36 flex-shrink-0 text-outline">{dayAndTime(event.createdAt)}</span>
      <span className="w-40 flex-shrink-0 truncate font-medium text-on-surface">
        {event.actorName ?? (event.actorAssociateId ? `Staff #${event.actorAssociateId}` : 'System')}
      </span>
      <span className="w-44 flex-shrink-0 truncate text-on-surface-variant">{activityLabel(event.action)}</span>
      <span className="w-32 flex-shrink-0 truncate text-outline">
        {LABELS[event.entityType] ?? event.entityType}
        {event.entityId ? ` #${event.entityId}` : ''}
      </span>
      <span className="min-w-0 flex-1 truncate text-outline">{event.reason ?? ''}</span>
    </div>
  );

  if (values.length === 0) return <div className="rounded-xl px-3 py-2.5 hover:bg-surface-container-low">{summary}</div>;

  return (
    <details className="rounded-xl hover:bg-surface-container-low">
      <summary className="cursor-pointer list-none px-3 py-2.5">{summary}</summary>
      <div className="grid grid-cols-1 gap-2 px-3 pb-3 md:grid-cols-2">
        {values.map(([label, json]) => (
          <div key={label}>
            <div className="text-[12px] font-medium text-outline">{label}</div>
            <pre className="overflow-x-auto rounded-lg bg-surface-container-low p-2 text-[12px] text-on-surface">{pretty(json)}</pre>
          </div>
        ))}
      </div>
    </details>
  );
}

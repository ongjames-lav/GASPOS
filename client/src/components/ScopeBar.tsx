import { useState } from 'react';
import { api } from '../api';
import { useAsync } from '../hooks';
import { useAuth } from '../state/auth';
import { isDirty, setBranch, setBusiness, useScope, useScopeInAddress } from '../screens/admin/business';
import { ConfirmDialog } from './ConfirmDialog';
import { DialogShell } from './TillDialogs';
import { Icon } from './ui';

const control = 'flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-tile hover:bg-surface-container-low';

/**
 * Where head office is working, the same on every page: the business (when separate businesses are on) and the branch inside it.
 * <paramref name="branchPermission"/> turns the branch choice on and names the permission that lets a person pick any branch;
 * <paramref name="allBranches"/> adds an "all branches" choice (reports).
 */
export function ScopeBar({ allLabel = 'Head office', branchPermission, allBranches = false }: { allLabel?: string; branchPermission?: string; allBranches?: boolean }) {
  useScopeInAddress();
  const { associate, can } = useAuth();
  const scope = useScope();
  const tenants = useAsync(() => api.hqTenants(), 'hq-tenants');
  const businesses = tenants.data?.filter((t) => !t.isHq) ?? [];
  const multi = businesses.length > 0;
  const inside = useAsync(() => (branchPermission ? api.adminBranches() : Promise.resolve([])), `scope-branches:${scope.business}:${branchPermission ?? ''}`);
  const own = associate?.branchId ?? 0;
  const branches = (inside.data ?? []).filter((b) => !branchPermission || can(branchPermission) || b.id === own);
  const showBranch = !!branchPermission && branches.length > 1 && !(multi && allBranches);
  const [open, setOpen] = useState(false);
  const [asking, setAsking] = useState<string | null | undefined>(undefined);

  const current = businesses.find((t) => t.code === scope.business);
  const label = scope.business ? (current?.businessName ?? current?.name ?? scope.business) : allLabel;

  const pick = (code: string | null) => {
    setOpen(false);
    if (code === scope.business) return;
    if (isDirty()) setAsking(code);
    else setBusiness(code);
  };

  if (!multi && !showBranch) return null;
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center gap-2">
        {multi && (
          <button type="button" onClick={() => setOpen(true)} className={`${control} min-w-[240px] max-w-full`} aria-haspopup="dialog" aria-label={`Working on ${label}. Change`}>
            <Icon name="domain" className="text-[20px] text-outline" />
            <span className="min-w-0 flex-1 truncate text-left" title={label}>
              <span className="mr-1.5 text-[12px] font-normal text-outline">Working on</span>
              {label}
            </span>
            <Icon name="unfold_more" className="text-[20px] text-outline" />
          </button>
        )}
        {showBranch && (
          <label className={`${control} min-w-[200px] max-w-full`}>
            <Icon name="store" className="text-[20px] text-outline" />
            <span className="sr-only">Branch</span>
            <select
              value={scope.branch ?? (allBranches ? '' : (branches[0]?.id ?? ''))}
              onChange={(e) => setBranch(e.target.value === '' ? null : Number(e.target.value))}
              className="min-w-0 flex-1 border-0 bg-transparent text-[14px] outline-none"
            >
              {allBranches && <option value="">All branches</option>}
              {branches.map((b) => (
                <option key={b.id} value={b.id}>
                  {b.name}
                </option>
              ))}
            </select>
          </label>
        )}
      </div>
      {multi && scope.business && (
        <p className="flex items-center gap-2 rounded-xl bg-brand-tint px-3 py-2 text-[13px] text-brand">
          <Icon name="edit_note" className="text-[18px]" />
          Changes here are made in {label}'s own records, and logged there as head office.
        </p>
      )}

      {open && (
        <BusinessList
          allLabel={allLabel}
          current={scope.business}
          items={businesses.map((t) => ({ code: t.code, name: t.businessName ?? t.name, host: t.host, closed: !t.isActive, down: !t.available }))}
          onPick={pick}
          onClose={() => setOpen(false)}
        />
      )}
      {asking !== undefined && (
        <ConfirmDialog
          title="Leave unsaved changes?"
          message="You have changes that are not saved. Switching business discards them."
          confirmLabel="Switch anyway"
          tone="danger"
          onCancel={() => setAsking(undefined)}
          onConfirm={() => {
            setBusiness(asking);
            setAsking(undefined);
          }}
        />
      )}
    </div>
  );
}

function BusinessList({
  allLabel,
  current,
  items,
  onPick,
  onClose,
}: {
  allLabel: string;
  current: string | null;
  items: { code: string; name: string; host: string; closed: boolean; down: boolean }[];
  onPick: (code: string | null) => void;
  onClose: () => void;
}) {
  const [term, setTerm] = useState('');
  const shown = items.filter((i) => `${i.name} ${i.code} ${i.host}`.toLowerCase().includes(term.trim().toLowerCase()));
  const row = (active: boolean) =>
    `flex min-h-12 w-full items-center gap-3 rounded-xl px-3 py-2 text-left hover:bg-surface-container-low disabled:opacity-50 ${active ? 'bg-brand-tint' : ''}`;
  return (
    <DialogShell
      title="Working on"
      onClose={onClose}
      width="w-[460px]"
      footer={
        <button type="button" onClick={onClose} className="h-[52px] w-full rounded-xl bg-surface-container-low text-[15px] font-semibold text-on-surface">
          Close
        </button>
      }
    >
      {items.length > 6 && (
        <input
          autoFocus
          value={term}
          onChange={(e) => setTerm(e.target.value)}
          placeholder="Find a business"
          aria-label="Find a business"
          className="h-12 rounded-xl bg-surface-container-low px-3 text-[15px] outline-none"
        />
      )}
      <div className="flex max-h-[50vh] flex-col gap-1 overflow-y-auto" role="listbox" aria-label="Business">
        {term.trim() === '' && (
          <button type="button" role="option" aria-selected={current === null} onClick={() => onPick(null)} className={row(current === null)}>
            <Icon name="apartment" className="text-[20px] text-outline" />
            <span className="flex-1 font-medium text-on-surface">{allLabel}</span>
            {current === null && <Icon name="check" className="text-[20px] text-brand" />}
          </button>
        )}
        {shown.map((i) => (
          <button key={i.code} type="button" role="option" aria-selected={current === i.code} disabled={i.down} onClick={() => onPick(i.code)} className={row(current === i.code)}>
            <Icon name="store" className="text-[20px] text-outline" />
            <span className="min-w-0 flex-1">
              <span className="block truncate font-medium text-on-surface">{i.name}</span>
              <span className="block truncate text-[12px] text-outline">{i.down ? 'Could not be reached just now' : i.closed ? `${i.host} · closed` : i.host}</span>
            </span>
            {current === i.code && <Icon name="check" className="text-[20px] text-brand" />}
          </button>
        ))}
        {shown.length === 0 && <p className="px-3 py-4 text-[14px] text-outline">No business matches.</p>}
      </div>
    </DialogShell>
  );
}

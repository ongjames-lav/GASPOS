import { Suspense, lazy, useState } from 'react';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { useAuth } from '../../state/auth';
import { AdminPage } from '../../components/AdminPage';
import { useBusiness } from './business';
import { Field, actionClass, fieldClass } from '../../components/FormPage';
import { DialogShell } from '../../components/TillDialogs';
import { Banner, Icon, Spinner } from '../../components/ui';
import type { AdminBranch, AdminBranchInput } from '../../types';

// The map and its library load only when this dialog is opened.
const GeoPicker = lazy(() => import('../../components/GeoPicker'));

const BLANK: AdminBranchInput = {
  code: '', name: '', city: '', terminalCode: '', pickupPoint: '', address: '', planWidth: 0, planHeight: 0, isActive: true, footerText: null, birBranchCode: '00000',
  geoEnabled: false, geoLat: null, geoLng: null, geoRadiusM: 150,
};

/** Every branch as a card: its state at a glance, and a shortcut to its prices, stock levels and reports. */
export function Branches() {
  const { can } = useAuth();
  const [business] = useBusiness();
  const loaded = useAsync(() => api.adminBranches(), `admin-branches:${business}`);
  const [editing, setEditing] = useState<{ id: number | null; input: AdminBranchInput } | null>(null);
  const manage = can('branches.manage');
  const branches = loaded.data ?? [];
  const open = branches.filter((b) => b.isActive).length;
  const staff = branches.reduce((sum, b) => sum + b.staff, 0);

  return (
    <AdminPage
      title="Stations and access"
      actions={
        manage && (
          <button type="button" onClick={() => setEditing({ id: null, input: BLANK })} className="flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white">
            <Icon name="add" className="text-[20px]" />
            Add station
          </button>
        )
      }
    >
      {loaded.error && <Banner icon="error">{loaded.error}</Banner>}
      {loaded.loading && !loaded.data && <Spinner label="Loading stations" />}
      {loaded.data && (
        <>
          <div className="grid grid-cols-3 gap-3">
            <Stat icon="local_gas_station" label="Stations" value={branches.length} />
            <Stat icon="check_circle" label="Open" value={open} />
            <Stat icon="badge" label="Staff" value={staff} />
          </div>
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2 2xl:grid-cols-3">
            {branches.map((b) => (
              <BranchCard key={b.id} branch={b} canEdit={manage} onEdit={() => setEditing({ id: b.id, input: inputOf(b) })} />
            ))}
          </div>
        </>
      )}
      {editing && (
        <BranchDialog
          initial={editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            loaded.reload();
          }}
        />
      )}
    </AdminPage>
  );
}

const inputOf = (b: AdminBranch): AdminBranchInput => ({
  code: b.code, name: b.name, city: b.city, terminalCode: b.terminalCode, pickupPoint: b.pickupPoint, address: b.address,
  planWidth: b.planWidth, planHeight: b.planHeight, isActive: b.isActive, footerText: b.footerText, birBranchCode: b.birBranchCode,
  geoEnabled: b.geoEnabled, geoLat: b.geoLat, geoLng: b.geoLng, geoRadiusM: b.geoRadiusM,
});

function Stat({ icon, label, value }: { icon: string; label: string; value: number }) {
  return (
    <div className="flex items-center gap-3 rounded-2xl bg-white p-4 shadow-tile">
      <span className="flex h-11 w-11 flex-shrink-0 items-center justify-center rounded-xl bg-brand-tint text-brand">
        <Icon name={icon} className="text-[22px]" />
      </span>
      <span className="min-w-0">
        <span className="tnum block text-[22px] font-bold leading-tight text-on-surface">{value}</span>
        <span className="block truncate text-[12px] text-outline">{label}</span>
      </span>
    </div>
  );
}

function BranchCard({ branch: b, canEdit, onEdit }: { branch: AdminBranch; canEdit: boolean; onEdit: () => void }) {
  const ready = b.ptuNumber !== '' && b.machineId !== '';

  return (
    <article className={`flex flex-col gap-4 rounded-[20px] bg-white p-5 shadow-tile ${b.isActive ? '' : 'opacity-70'}`}>
      <div className="flex items-start gap-3">
        <span className="flex h-14 w-14 flex-shrink-0 items-center justify-center rounded-2xl bg-brand-tint font-serif text-[18px] font-bold text-brand">{b.code.slice(0, 3)}</span>
        <div className="min-w-0 flex-1">
          <h2 className="truncate font-serif text-[19px] leading-tight text-on-surface">{b.name}</h2>
          <p className="truncate text-[13px] text-outline">{[b.city, b.address].filter(Boolean).join(' · ') || 'No address yet'}</p>
        </div>
        <span className={`flex-shrink-0 rounded-full px-3 py-1 text-[12px] font-semibold ${b.isActive ? 'bg-brand-tint text-brand' : 'bg-surface-container text-outline'}`}>
          {b.isActive ? 'Open' : 'Closed'}
        </span>
      </div>

      <div className="grid grid-cols-2 gap-2 text-[13px]">
        <Fact icon="badge" text={`${b.staff} staff`} />
        <Fact icon="point_of_sale" text={b.terminalCode || 'No terminal code'} />
        <span className={`col-span-2 flex items-center gap-2 rounded-xl px-3 py-2 ${ready ? 'bg-surface-container-low text-on-surface-variant' : 'bg-amber-tint text-amber-warn'}`}>
          <Icon name={ready ? 'verified' : 'warning'} className="text-[18px]" />
          {ready ? 'Invoice details complete (PTU and machine number)' : 'PTU or machine number missing: invoices print as not valid'}
        </span>
        {b.footerText && <Fact icon="notes" text="Own invoice footer" wide />}
      </div>

      <div className="mt-auto flex flex-wrap gap-2">
        {canEdit && (
          <button type="button" onClick={onEdit} className="ml-auto flex h-11 items-center gap-1.5 rounded-xl px-3 text-[13px] font-semibold text-brand hover:bg-brand-tint">
            <Icon name="edit" className="text-[18px]" />
            Edit
          </button>
        )}
      </div>
    </article>
  );
}

function Fact({ icon, text, wide = false }: { icon: string; text: string; wide?: boolean }) {
  return (
    <span className={`flex items-center gap-2 rounded-xl bg-surface-container-low px-3 py-2 text-on-surface-variant ${wide ? 'col-span-2' : ''}`}>
      <Icon name={icon} className="text-[18px] text-outline" />
      <span className="truncate">{text}</span>
    </span>
  );
}

function BranchDialog({ initial, onClose, onSaved }: { initial: { id: number | null; input: AdminBranchInput }; onClose: () => void; onSaved: () => void }) {
  const { can } = useAuth();
  const [input, setInput] = useState(initial.input);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (change: Partial<AdminBranchInput>) => setInput((current) => ({ ...current, ...change }));

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      if (initial.id === null) await api.createBranch(input);
      else await api.updateBranch(initial.id, input);
      onSaved();
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  return (
    <DialogShell
      title={initial.id === null ? 'Add station' : 'Edit station'}
      onClose={onClose}
      error={error}
      width="w-[720px]"
      footer={
        <button type="button" disabled={busy || input.code.trim() === '' || input.name.trim() === ''} onClick={() => void save()} className="h-[52px] w-full rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50">
          Save
        </button>
      }
    >
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Field label="Station code">
          <input value={input.code} onChange={(e) => set({ code: e.target.value })} maxLength={32} className={fieldClass} />
        </Field>
        <Field label="Name">
          <input value={input.name} onChange={(e) => set({ name: e.target.value })} maxLength={120} className={fieldClass} />
        </Field>
        <Field label="City">
          <input value={input.city} onChange={(e) => set({ city: e.target.value })} maxLength={60} className={fieldClass} />
        </Field>
        <Field label="Terminal code">
          <input value={input.terminalCode} onChange={(e) => set({ terminalCode: e.target.value })} maxLength={32} className={fieldClass} />
        </Field>
        <Field label="Address on the invoice" hint="Blank uses the business address.">
          <input value={input.address} onChange={(e) => set({ address: e.target.value })} maxLength={250} className={fieldClass} />
        </Field>
        <Field label="BIR branch code" hint="5 digits after the TIN on the invoice, for example 00000.">
          <input value={input.birBranchCode} onChange={(e) => set({ birBranchCode: e.target.value })} inputMode="numeric" maxLength={5} className={`${fieldClass} tnum`} />
        </Field>
      </div>
      <Field label="Station invoice footer" hint={can('invoice.branch.manage') ? 'Blank uses the business footer.' : 'Your role may not change this.'}>
        <input
          value={input.footerText ?? ''}
          disabled={!can('invoice.branch.manage')}
          onChange={(e) => set({ footerText: e.target.value })}
          maxLength={300}
          className={`${fieldClass} disabled:opacity-60`}
        />
      </Field>
      <Suspense fallback={<Spinner label="Loading the map" />}>
        <GeoPicker
          value={{ enabled: input.geoEnabled, lat: input.geoLat, lng: input.geoLng, radius: input.geoRadiusM }}
          onChange={(c) =>
            set({
              ...(c.enabled !== undefined && { geoEnabled: c.enabled }),
              ...(c.lat !== undefined && { geoLat: c.lat }),
              ...(c.lng !== undefined && { geoLng: c.lng }),
              ...(c.radius !== undefined && { geoRadiusM: c.radius }),
            })
          }
        />
      </Suspense>
      <label className="flex h-11 items-center justify-between text-[14px] text-on-surface">
        Open (staff can sign in and sell)
        <input type="checkbox" checked={input.isActive} onChange={(e) => set({ isActive: e.target.checked })} className="h-5 w-5 accent-brand" />
      </label>
      <button type="button" onClick={onClose} className={actionClass}>
        Cancel
      </button>
    </DialogShell>
  );
}

import { useState, Suspense, lazy } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { AdminPage } from '../../components/AdminPage';
import { Field, actionClass, fieldClass } from '../../components/FormPage';
import { DialogShell } from '../../components/TillDialogs';
import { LicenseSeatPicker, LicenseSummary } from '../../components/LicenseSeatPicker';
import { Banner, Icon, Spinner } from '../../components/ui';
import { useAuth } from '../../state/auth';
import { scopeSearch, setBusiness as scopeTo } from './business';
import type { PublishResult, TenantInput, TenantProfile, TenantRow } from '../../types';

// The map and its library load only when a profile is opened.
const GeoPicker = lazy(() => import('../../components/GeoPicker'));

const BLANK: TenantInput = {
  code: '', name: '', host: '', businessName: '', taxId: '', vatRegistered: true, birBranchCode: '00000', adminUsername: '', adminPassword: '',
};

const SHORTCUTS = [
  { label: 'Products', to: '/products', permission: 'products.manage' },
  { label: 'Prices', to: '/admin/prices', permission: 'pricing.manage|pricing.manage.own' },
  { label: 'Stock levels', to: '/admin/stock-levels', permission: 'stocklevels.manage' },
  { label: 'Branches', to: '/admin/branches', permission: 'admin.view|branches.manage' },
  { label: 'Reports', to: '/admin/reports', permission: 'reports.allbranches' },
];

/** Each branch as its own business: its own database, name, TIN and invoices. Head office adds one, sets up its profile, or closes it. */
export function Businesses() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const loaded = useAsync(() => api.hqTenants(), 'hq-tenants');
  const [adding, setAdding] = useState(false);
  const [configuring, setConfiguring] = useState<TenantRow | null>(null);
  const [licensing, setLicensing] = useState<TenantRow | null>(null);
  const [created, setCreated] = useState<{ code: string; host: string; adminUsername: string; adminPin: string } | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reviewing, setReviewing] = useState(false);
  const [published, setPublished] = useState<PublishResult[] | null>(null);
  const off = loaded.error !== null && /not found|404/i.test(loaded.error);

  const close = async (t: TenantRow) => {
    setError(null);
    try {
      await api.hqSetActive(t.code, !t.isActive);
      loaded.reload();
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  return (
    <AdminPage
      title="Businesses"
      actions={
        !off && (
          <>
          <button type="button" onClick={() => setReviewing(true)} className="flex h-12 items-center gap-2 rounded-xl bg-surface-container-low px-4 text-[14px] font-semibold text-on-surface hover:bg-surface-container">
            <Icon name="cloud_upload" className="text-[20px] text-outline" />
            Publish catalogue
          </button>
          <button type="button" onClick={() => setAdding(true)} className="flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white">
            <Icon name="add" className="text-[20px]" />
            Add business
          </button>
          </>
        )
      }
    >
      {off && (
        <Banner icon="info" tone="warn">
          Separate businesses are not switched on for this installation. They need the multi-business setting on the server (Tenancy:Mode = multi).
        </Banner>
      )}
      {!off && loaded.error && <Banner icon="error">{loaded.error}</Banner>}
      {error && (
        <Banner icon="error" onDismiss={() => setError(null)}>
          {error}
        </Banner>
      )}
      {published && (
        <Banner tone="info" icon="cloud_done" onDismiss={() => setPublished(null)}>
          {published.length === 0
            ? 'No open businesses to publish to.'
            : published.map((r) => (r.ok ? `${r.name}: ${r.created} added, ${r.updated} refreshed` : `${r.name}: failed (${r.error})`)).join(' · ')}
        </Banner>
      )}
      {created && (
        <Banner tone="info" icon="check_circle" onDismiss={() => setCreated(null)}>
          {created.code} is ready at {created.host}. The first admin is <strong>{created.adminUsername}</strong> with the password you set; the quick PIN is{' '}
          <strong className="tnum">{created.adminPin}</strong>. Note it now: it is not shown again.
        </Banner>
      )}
      {loaded.loading && !loaded.data && <Spinner label="Loading the businesses" />}
      <div className="grid grid-cols-1 gap-4 xl:grid-cols-2 2xl:grid-cols-3">
        {loaded.data?.map((t) => (
          <article key={t.code} className={`flex flex-col gap-3 rounded-[20px] bg-white p-5 shadow-tile ${t.isActive ? '' : 'opacity-70'}`}>
            <div className="flex items-start gap-3">
              <span className="flex h-14 w-14 flex-shrink-0 items-center justify-center rounded-2xl bg-brand-tint font-serif text-[18px] font-bold uppercase text-brand">{t.code.slice(0, 3)}</span>
              <div className="min-w-0 flex-1">
                <h2 className="font-serif text-[19px] leading-tight text-on-surface [overflow-wrap:anywhere]">{t.businessName ?? t.name}</h2>
                <p className="text-[13px] text-outline [overflow-wrap:anywhere]">{t.host}</p>
              </div>
              <span className={`flex-shrink-0 rounded-full px-3 py-1 text-[12px] font-semibold ${t.isHq ? 'bg-surface-container text-on-surface-variant' : t.isActive ? 'bg-brand-tint text-brand' : 'bg-surface-container text-outline'}`}>
                {t.isHq ? 'Head office' : t.isActive ? 'Open' : 'Closed'}
              </span>
            </div>
            <div className="grid grid-cols-2 gap-2 text-[13px]">
              <span className="rounded-xl bg-surface-container-low px-3 py-2 text-on-surface-variant">TIN {t.taxId || 'not set'}</span>
              <span className="rounded-xl bg-surface-container-low px-3 py-2 text-on-surface-variant">{t.vatRegistered === null ? '—' : t.vatRegistered ? 'VAT registered' : 'Non-VAT'}</span>
              {!t.available && (
                <span className="col-span-2 flex items-center gap-2 rounded-xl bg-amber-tint px-3 py-2 text-amber-warn">
                  <Icon name="warning" className="text-[18px]" />
                  Could not reach this business's database just now
                </span>
              )}
            </div>
            <div className="flex flex-wrap gap-1.5" aria-label={`Open ${t.businessName ?? t.name}`}>
              {SHORTCUTS.filter((s) => s.permission.split('|').some(can)).map((s) => (
                <button
                  key={s.to}
                  type="button"
                  disabled={!t.available}
                  onClick={() => {
                    scopeTo(t.isHq ? null : t.code);
                    navigate(`${s.to}${scopeSearch({ business: t.isHq ? null : t.code, branch: null })}`);
                  }}
                  className="h-10 rounded-full bg-surface-container-low px-3.5 text-[13px] font-medium text-on-surface-variant hover:bg-brand-tint hover:text-brand disabled:opacity-50"
                >
                  {s.label}
                </button>
              ))}
            </div>
            <div className="mt-auto flex gap-2">
              <button type="button" disabled={!t.available} onClick={() => setConfiguring(t)} className="flex h-11 items-center gap-1.5 rounded-xl bg-surface-container-low px-3 text-[13px] font-medium text-on-surface hover:bg-surface-container disabled:opacity-50">
                <Icon name="tune" className="text-[18px] text-outline" />
                Profile
              </button>
              <button type="button" disabled={!t.available} onClick={() => setLicensing(t)} className="flex h-11 items-center gap-1.5 rounded-xl bg-surface-container-low px-3 text-[13px] font-medium text-on-surface hover:bg-surface-container disabled:opacity-50">
                <Icon name="verified_user" className="text-[18px] text-outline" />
                Licensing
              </button>
              {!t.isHq && (
                <button type="button" onClick={() => void close(t)} className="ml-auto h-11 rounded-xl px-3 text-[13px] font-semibold text-on-surface-variant hover:bg-surface-container-low">
                  {t.isActive ? 'Close' : 'Open again'}
                </button>
              )}
            </div>
          </article>
        ))}
      </div>
      {reviewing && (
        <PublishDialog
          onClose={() => setReviewing(false)}
          onDone={(results) => {
            setReviewing(false);
            setPublished(results);
          }}
        />
      )}
      {adding && (
        <AddDialog
          onClose={() => setAdding(false)}
          onCreated={(result) => {
            setAdding(false);
            setCreated(result);
            loaded.reload();
          }}
        />
      )}
      {configuring && (
        <ProfileDialog
          tenant={configuring}
          onClose={() => setConfiguring(null)}
          onSaved={() => {
            setConfiguring(null);
            loaded.reload();
          }}
        />
      )}
      {licensing && <LicensingDialog tenant={licensing} onClose={() => setLicensing(null)} />}
    </AdminPage>
  );
}

function LicensingDialog({ tenant, onClose }: { tenant: TenantRow; onClose: () => void }) {
  const settings = useAsync(() => api.hqLicensing(tenant.code), tenant.code);
  const [clientId, setClientId] = useState('');
  const [enforce, setEnforce] = useState<boolean | null>(null);
  const [busy, setBusy] = useState(false);
  const [savingSeat, setSavingSeat] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const data = settings.data;
  const mapping = data?.clientId ?? clientId.trim();
  const mode = enforce ?? data?.enforce ?? false;

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.hqSaveLicensing(tenant.code, mapping, mode);
      settings.reload();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <DialogShell title={`${tenant.name} employee licensing`} onClose={onClose} footer={<button type="button" onClick={onClose} className={actionClass}>Done</button>}>
      <div className="grid gap-4">
        {(error || settings.error) && <Banner icon="error">{error || settings.error}</Banner>}
        {settings.loading && <Spinner label="Loading licensing settings" />}
        {data && (
          <>
            <Field label="Portal client document ID">
              <input value={mapping} onChange={(event) => setClientId(event.target.value)} disabled={!!data.clientId || busy} className={fieldClass} />
            </Field>
            <Field label="License enforcement">
              <select value={mode ? 'enforce' : 'report'} onChange={(event) => setEnforce(event.target.value === 'enforce')} disabled={!data.clientId || busy} className={fieldClass}>
                <option value="report">Report only</option>
                <option value="enforce">Require active employee licenses</option>
              </select>
            </Field>
            <button type="button" className={actionClass} disabled={busy || !mapping || (!!data.clientId && mode === data.enforce)} onClick={() => void save()}>
              {busy ? 'Saving…' : data.clientId ? 'Save enforcement' : 'Connect portal client'}
            </button>
            {data.clientId && data.firstAdmin && (
              <div className="grid gap-3 border-t border-outline-variant/30 pt-4">
                <p className="text-[14px] font-semibold">First administrator · {data.firstAdmin.username}</p>
                <LicenseSummary license={data.firstAdmin.license} />
                {data.firstAdmin.license.assignmentRejected && <Banner icon="info" tone="warn">The last assignment was rejected by the portal.</Banner>}
                {data.firstAdmin.license.pending ? (
                  <button type="button" className={actionClass} onClick={settings.reload}>Refresh license status</button>
                ) : savingSeat ? (
                  <LicenseSeatPicker
                    load={() => api.hqLicenseSeats(tenant.code)}
                    assign={(seatId) => api.hqAssignFirstAdmin(tenant.code, seatId)}
                    onAssigned={() => { setSavingSeat(false); settings.reload(); }}
                  />
                ) : (
                  <button type="button" className={actionClass} onClick={() => setSavingSeat(true)}>
                    {data.firstAdmin.license.seatCode ? 'Replace Admin seat' : 'Assign Admin seat'}
                  </button>
                )}
              </div>
            )}
          </>
        )}
      </div>
    </DialogShell>
  );
}

function AddDialog({ onClose, onCreated }: { onClose: () => void; onCreated: (r: { code: string; host: string; adminUsername: string; adminPin: string }) => void }) {
  const [input, setInput] = useState(BLANK);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (change: Partial<TenantInput>) => setInput((current) => ({ ...current, ...change }));
  const ready = input.code && input.name && input.host && input.businessName && input.adminUsername && input.adminPassword.length >= 8;

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      onCreated(await api.hqCreateTenant(input));
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  return (
    <DialogShell
      title="Add a business"
      onClose={onClose}
      error={error}
      width="w-[560px]"
      footer={
        <button type="button" disabled={busy || !ready} onClick={() => void save()} className="h-[52px] w-full rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50">
          {busy ? 'Creating its database…' : 'Create business'}
        </button>
      }
    >
      <p className="text-[13px] text-outline">This creates the business's own database, its first branch and its first admin.</p>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Field label="Code" hint="Letters and digits, for example bgc.">
          <input value={input.code} onChange={(e) => set({ code: e.target.value.toLowerCase() })} maxLength={20} className={fieldClass} />
        </Field>
        <Field label="Address" hint="Without http://, for example bgc.point7ven.online.">
          <input value={input.host} onChange={(e) => set({ host: e.target.value.toLowerCase() })} className={fieldClass} />
        </Field>
        <Field label="Business name" hint="Printed on its invoices.">
          <input value={input.businessName} onChange={(e) => set({ businessName: e.target.value })} className={fieldClass} />
        </Field>
        <Field label="Branch name">
          <input value={input.name} onChange={(e) => set({ name: e.target.value })} className={fieldClass} />
        </Field>
        <Field label="TIN (9 digits)">
          <input value={input.taxId} onChange={(e) => set({ taxId: e.target.value })} inputMode="numeric" className={`${fieldClass} tnum`} />
        </Field>
        <Field label="BIR branch code" hint="5 digits, for example 00000.">
          <input value={input.birBranchCode} onChange={(e) => set({ birBranchCode: e.target.value })} inputMode="numeric" maxLength={5} className={`${fieldClass} tnum`} />
        </Field>
        <Field label="Admin username">
          <input value={input.adminUsername} onChange={(e) => set({ adminUsername: e.target.value })} autoCapitalize="none" className={fieldClass} />
        </Field>
        <Field label="Admin password" hint="At least 8 characters.">
          <input type="password" value={input.adminPassword} onChange={(e) => set({ adminPassword: e.target.value })} autoComplete="new-password" className={fieldClass} />
        </Field>
      </div>
      <label className="flex h-11 items-center justify-between text-[14px] text-on-surface">
        VAT-registered (invoices say VAT REG TIN)
        <input type="checkbox" checked={input.vatRegistered} onChange={(e) => set({ vatRegistered: e.target.checked })} className="h-5 w-5 accent-brand" />
      </label>
    </DialogShell>
  );
}

function ProfileDialog({ tenant, onClose, onSaved }: { tenant: TenantRow; onClose: () => void; onSaved: () => void }) {
  const loaded = useAsync(() => api.hqProfile(tenant.code), `hq-profile:${tenant.code}`);
  const [draft, setDraft] = useState<TenantProfile | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const profile = draft ?? loaded.data;

  const setSettings = (change: Partial<TenantProfile['settings']>) => profile && setDraft({ ...profile, settings: { ...profile.settings, ...change } });
  const setBranch = (change: Partial<TenantProfile['branch']>) => profile && setDraft({ ...profile, branch: { ...profile.branch, ...change } });

  const save = async () => {
    if (!profile) return;
    setBusy(true);
    setError(null);
    try {
      await api.hqSaveProfile(tenant.code, profile);
      onSaved();
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  return (
    <DialogShell
      title={`${tenant.businessName ?? tenant.name}: profile`}
      onClose={onClose}
      error={error ?? loaded.error}
      width="w-[640px]"
      footer={
        <button type="button" disabled={busy || !draft} onClick={() => void save()} className="h-[52px] w-full rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50">
          Save
        </button>
      }
    >
      {!profile && <Spinner label="Loading the profile" />}
      {profile && (
        <>
          <h3 className="text-[11px] font-semibold uppercase tracking-wide text-outline">Business</h3>
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <Field label="Business name">
              <input value={profile.settings.businessName} onChange={(e) => setSettings({ businessName: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="TIN">
              <input value={profile.settings.taxId} onChange={(e) => setSettings({ taxId: e.target.value })} inputMode="numeric" className={`${fieldClass} tnum`} />
            </Field>
            <Field label="Address">
              <input value={profile.settings.address} onChange={(e) => setSettings({ address: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="Phone">
              <input value={profile.settings.phone} onChange={(e) => setSettings({ phone: e.target.value })} className={fieldClass} />
            </Field>
          </div>
          <label className="flex h-11 items-center justify-between text-[14px] text-on-surface">
            VAT-registered (invoices say VAT REG TIN)
            <input type="checkbox" checked={profile.settings.vatRegistered} onChange={(e) => setSettings({ vatRegistered: e.target.checked })} className="h-5 w-5 accent-brand" />
          </label>
          <Field label="Sign out after being idle (minutes)" hint="0 means never. Not applied on the Register or the counter.">
            <input
              type="number"
              inputMode="numeric"
              min={0}
              max={480}
              value={profile.settings.idleTimeoutMinutes}
              onChange={(e) => setSettings({ idleTimeoutMinutes: Math.max(0, Math.min(480, Math.floor(Number(e.target.value) || 0))) })}
              className={`${fieldClass} tnum max-w-[160px]`}
            />
          </Field>
          <label className="flex min-h-11 items-center justify-between gap-3 text-[14px] text-on-surface">
            This business may edit its own products and lists (publishing overwrites items with the same SKU or name)
            <input type="checkbox" checked={profile.branchEditsCatalogue} onChange={(e) => setDraft({ ...profile, branchEditsCatalogue: e.target.checked })} className="h-5 w-5 flex-shrink-0 accent-brand" />
          </label>
          <h3 className="text-[11px] font-semibold uppercase tracking-wide text-outline">Branch and terminal</h3>
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <Field label="Branch name">
              <input value={profile.branch.name} onChange={(e) => setBranch({ name: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="Address on the invoice" hint="Blank uses the business address.">
              <input value={profile.branch.address} onChange={(e) => setBranch({ address: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="Terminal code">
              <input value={profile.branch.terminalCode} onChange={(e) => setBranch({ terminalCode: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="BIR branch code">
              <input value={profile.branch.birBranchCode} onChange={(e) => setBranch({ birBranchCode: e.target.value })} inputMode="numeric" maxLength={5} className={`${fieldClass} tnum`} />
            </Field>
            <Field label="PTU number">
              <input value={profile.branch.ptuNumber} onChange={(e) => setBranch({ ptuNumber: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="PTU date issued">
              <input type="date" value={profile.branch.ptuDateIssued ?? ''} onChange={(e) => setBranch({ ptuDateIssued: e.target.value || null })} className={`${fieldClass} tnum`} />
            </Field>
            <Field label="POS MIN">
              <input value={profile.branch.machineId} onChange={(e) => setBranch({ machineId: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="POS serial number">
              <input value={profile.branch.serialNumber} onChange={(e) => setBranch({ serialNumber: e.target.value })} className={fieldClass} />
            </Field>
          </div>
          <h3 className="text-[11px] font-semibold uppercase tracking-wide text-outline">Sign-in area</h3>
          <Suspense fallback={<Spinner label="Loading the map" />}>
            <GeoPicker
              value={{ enabled: profile.branch.geoEnabled, lat: profile.branch.geoLat, lng: profile.branch.geoLng, radius: profile.branch.geoRadiusM }}
              onChange={(c) =>
                setBranch({
                  ...(c.enabled !== undefined && { geoEnabled: c.enabled }),
                  ...(c.lat !== undefined && { geoLat: c.lat }),
                  ...(c.lng !== undefined && { geoLng: c.lng }),
                  ...(c.radius !== undefined && { geoRadiusM: c.radius }),
                })
              }
            />
          </Suspense>
          <button type="button" onClick={onClose} className={actionClass}>
            Cancel
          </button>
        </>
      )}
    </DialogShell>
  );
}

/** What publishing would do, business by business, before anything is saved. */
function PublishDialog({ onClose, onDone }: { onClose: () => void; onDone: (results: PublishResult[]) => void }) {
  const preview = useAsync(() => api.hqPublish(undefined, true), 'hq-publish-preview');
  const [off, setOff] = useState<string[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const rows = preview.data ?? [];
  const changes = (r: PublishResult) => !!r.detail && (r.detail.newProducts + r.detail.changedProducts + r.detail.categoriesAdded.length + r.detail.taxClassesAdded.length + r.detail.taxClassesChanged + r.detail.groupsAdded.length + r.detail.groupsChanged > 0);
  const chosen = rows.filter((r) => r.ok && changes(r) && !off.includes(r.code));

  const confirm = async () => {
    setBusy(true);
    setError(null);
    try {
      onDone(await api.hqPublish(chosen.map((r) => r.code)));
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  return (
    <DialogShell
      title="Publish catalogue"
      onClose={onClose}
      error={error ?? preview.error}
      width="w-[720px]"
      footer={
        <button type="button" disabled={busy || chosen.length === 0} onClick={() => void confirm()} className="h-[52px] w-full rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50">
          {busy ? 'Publishing…' : chosen.length === 0 ? 'Nothing to publish' : `Publish to ${chosen.length} ${chosen.length === 1 ? 'business' : 'businesses'}`}
        </button>
      }
    >
      {preview.loading && !preview.data && <Spinner label="Checking what would change" />}
      {preview.data && rows.length === 0 && <p className="text-[14px] text-on-surface-variant">There is no open business to publish to.</p>}
      {rows.map((r) => {
        const d = r.detail;
        const any = changes(r);
        return (
          <section key={r.code} className="flex flex-col gap-2 rounded-2xl bg-surface-container-low p-4">
            <label className="flex items-center gap-3">
              <input
                type="checkbox"
                disabled={!r.ok || !any}
                checked={r.ok && any && !off.includes(r.code)}
                onChange={(e) => setOff(e.target.checked ? off.filter((c) => c !== r.code) : [...off, r.code])}
                className="h-5 w-5 flex-shrink-0 accent-brand"
              />
              <span className="font-serif text-[17px] text-on-surface">{r.name}</span>
            </label>
            {!r.ok && <p className="text-[13px] text-error">Could not be checked: {r.error}</p>}
            {r.ok && d && !any && <p className="text-[13px] text-outline">Already up to date. {d.unchangedProducts} products match.</p>}
            {r.ok && d && any && (
              <ul className="flex flex-col gap-1 text-[13px] text-on-surface-variant">
                {d.newProducts > 0 && (
                  <li>
                    <strong className="text-on-surface">{d.newProducts} new {d.newProducts === 1 ? 'product' : 'products'}</strong>
                    <span className="block text-outline">{d.newSamples.join(', ')}{d.newProducts > d.newSamples.length ? ', …' : ''}</span>
                  </li>
                )}
                {d.changedProducts > 0 && (
                  <li>
                    <strong className="text-on-surface">{d.changedProducts} {d.changedProducts === 1 ? 'product' : 'products'} updated</strong> ({d.unchangedProducts} unchanged)
                    {d.changedSamples.map((s) => (
                      <span key={s} className="block text-outline">{s}</span>
                    ))}
                    {d.changedProducts > d.changedSamples.length && <span className="block text-outline">and {d.changedProducts - d.changedSamples.length} more</span>}
                  </li>
                )}
                {d.categoriesAdded.length > 0 && <li>Categories added: {d.categoriesAdded.join(', ')}</li>}
                {(d.taxClassesAdded.length > 0 || d.taxClassesChanged > 0) && (
                  <li>
                    Tax classes: {d.taxClassesAdded.length} added{d.taxClassesAdded.length > 0 ? ` (${d.taxClassesAdded.join(', ')})` : ''}, {d.taxClassesChanged} changed
                  </li>
                )}
                {(d.groupsAdded.length > 0 || d.groupsChanged > 0) && (
                  <li>
                    Customer groups: {d.groupsAdded.length} added{d.groupsAdded.length > 0 ? ` (${d.groupsAdded.join(', ')})` : ''}, {d.groupsChanged} changed
                  </li>
                )}
              </ul>
            )}
          </section>
        );
      })}
      {rows.length > 0 && (
        <p className="text-[13px] text-outline">
          Prices, cost, minimum and maximum stock and retired products that a business already has are not changed. A new product starts at its head-office price and levels.
        </p>
      )}
    </DialogShell>
  );
}

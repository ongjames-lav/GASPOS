import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Field, fieldClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, Icon, Spinner } from '../../components/ui';
import type { PermissionDef, RoleInfo } from '../../types';

/** Pick a role on the left, choose what it may do on the right. Built-in roles can be re-permissioned; you can add your own. */
export function Roles() {
  const data = useAsync(() => api.roles(), 'roles-matrix');
  const [selectedId, setSelectedId] = useState<number | null>(null);
  // Only the roles that were changed: role id -> the permissions it should now have.
  const [edits, setEdits] = useState<Record<number, Set<string>>>({});
  const [adding, setAdding] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const permissions = data.data?.permissions ?? [];
  const stationKeys = new Set(permissions.map((permission) => permission.key));
  const roles = (data.data?.roles ?? []).filter((role) =>
    role.name !== 'Stockman' || role.staffCount > 0 || role.permissions.some((key) => stationKeys.has(key)));
  const selected = roles.find((role) => role.id === selectedId) ?? roles[0];
  const dirty = Object.keys(edits).length > 0;

  const current = (role: RoleInfo) => edits[role.id] ?? new Set(role.permissions);
  const toggle = (role: RoleInfo, key: string) => {
    const next = new Set(current(role));
    if (next.has(key)) next.delete(key);
    else next.add(key);
    setEdits((all) => ({ ...all, [role.id]: next }));
    setNotice(null);
  };

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      for (const [id, keys] of Object.entries(edits)) await api.updateRole(Number(id), { permissions: [...keys] });
      setEdits({});
      setNotice('Saved. People who are signed in get the change straight away.');
      data.reload();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <MaintenancePage
      title="Roles and permissions"
      actions={
        dirty && (
          <div className="flex items-center gap-2">
            <button type="button" disabled={busy} onClick={() => setEdits({})} className="h-12 rounded-xl px-4 text-[14px] font-medium text-on-surface-variant">
              Discard
            </button>
            <button type="button" disabled={busy} onClick={() => void save()} className="h-12 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50">
              Save changes
            </button>
          </div>
        )
      }
    >
      {error && <Banner icon="error">{error}</Banner>}
      {notice && (
        <Banner tone="info" icon="check_circle" onDismiss={() => setNotice(null)}>
          {notice}
        </Banner>
      )}
      {data.error && <Banner icon="error">{data.error}</Banner>}
      {data.loading && !data.data && <Spinner label="Loading roles" />}

      {data.data && selected && (
        <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-[250px_minmax(0,1fr)]">
          <div className="flex flex-col gap-2 rounded-[20px] bg-white p-4 shadow-tile">
            {roles.map((role) => {
              const active = role.id === selected.id;
              return (
                <button
                  key={role.id}
                  type="button"
                  aria-pressed={active}
                  onClick={() => {
                    setSelectedId(role.id);
                    setAdding(false);
                  }}
                  className={`flex items-center gap-2 rounded-xl px-3 py-2.5 text-left transition-colors ${active ? 'bg-brand-tint' : 'hover:bg-surface-container-low'}`}
                >
                  <span className="min-w-0 flex-1">
                    <span className={`block truncate text-[14px] ${active ? 'font-semibold text-brand' : 'font-medium text-on-surface'}`}>{role.name}</span>
                    <span className="block text-[12px] text-outline">
                      {role.staffCount} {role.staffCount === 1 ? 'person' : 'people'} · {permissions.filter((p) => current(role).has(p.key)).length} allowed
                    </span>
                  </span>
                  {edits[role.id] && <span className="h-2 w-2 flex-shrink-0 rounded-full bg-brand" title="Unsaved changes" />}
                </button>
              );
            })}
            <button
              type="button"
              onClick={() => setAdding(true)}
              className="mt-1 flex h-11 items-center gap-2 rounded-xl px-3 text-[14px] font-medium text-brand hover:bg-surface-container-low"
            >
              <Icon name="add" className="text-[20px]" />
              Add a role
            </button>
          </div>

          {adding ? (
            <NewRole
              roles={roles}
              onCancel={() => setAdding(false)}
              onCreated={(role) => {
                setAdding(false);
                setSelectedId(role.id);
                data.reload();
              }}
            />
          ) : (
            <RoleDetail
              key={selected.id}
              role={selected}
              permissions={permissions}
              allowed={current(selected)}
              onToggle={(key) => toggle(selected, key)}
              onChanged={() => data.reload()}
            />
          )}
        </div>
      )}
    </MaintenancePage>
  );
}

function RoleDetail({
  role,
  permissions,
  allowed,
  onToggle,
  onChanged,
}: {
  role: RoleInfo;
  permissions: PermissionDef[];
  allowed: Set<string>;
  onToggle: (key: string) => void;
  onChanged: () => void;
}) {
  const [name, setName] = useState(role.name);
  const [error, setError] = useState<string | null>(null);
  const sections = [...new Set(permissions.map((p) => p.section))];
  const fixedRole = role.name === 'SuperAdmin';

  const run = async (work: () => Promise<unknown>) => {
    setError(null);
    try {
      await work();
      onChanged();
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  return (
    <div className="flex flex-col gap-6 rounded-[20px] bg-white p-5 shadow-tile sm:p-8">
      <div className="flex items-end justify-between gap-3">
        {role.isSystem ? (
          <div>
            <h2 className="font-serif text-[20px] text-on-surface">{role.name}</h2>
            <p className="text-[13px] text-outline">
              {fixedRole ? 'Can do everything, and cannot be changed.' : 'A built-in role. You can change what it may do, not its name.'}
            </p>
          </div>
        ) : (
          <>
            <div className="w-full max-w-[260px]">
              <Field label="Role name">
                <input value={name} onChange={(event) => setName(event.target.value)} className={fieldClass} />
              </Field>
            </div>
            <div className="flex items-center gap-2">
              {name.trim() !== role.name && name.trim().length >= 2 && (
                <button type="button" onClick={() => void run(() => api.updateRole(role.id, { name: name.trim() }))} className="h-11 rounded-xl bg-surface-container-low px-4 text-[13px] font-medium text-on-surface">
                  Rename
                </button>
              )}
              <button
                type="button"
                disabled={role.staffCount > 0}
                title={role.staffCount > 0 ? 'Give the people with this role another role first' : undefined}
                onClick={() => void run(() => api.deleteRole(role.id))}
                className="h-11 rounded-xl px-4 text-[13px] font-medium text-error disabled:opacity-40"
              >
                Delete
              </button>
            </div>
          </>
        )}
      </div>

      {error && <Banner icon="error">{error}</Banner>}

      {sections.map((section) => (
        <section key={section} className="flex flex-col">
          <h3 className="mb-1 text-[15px] font-semibold text-on-surface">{section}</h3>
          {permissions
            .filter((p) => p.section === section)
            .map((permission) => {
              const locked = fixedRole || role.locked.includes(permission.key);
              return (
                <div key={permission.key} className="flex items-center justify-between gap-4 border-t border-surface-container py-3">
                  <span className="text-[14px] text-on-surface">
                    {permission.label}
                    {permission.pageOnly && <span className="ml-2 text-[12px] text-outline">Page only</span>}
                  </span>
                  <Switch
                    on={allowed.has(permission.key)}
                    disabled={locked}
                    label={`${role.name}: ${permission.label}`}
                    title={locked ? 'This role always has it' : undefined}
                    onChange={() => onToggle(permission.key)}
                  />
                </div>
              );
            })}
        </section>
      ))}
    </div>
  );
}

function Switch({ on, disabled, label, title, onChange }: { on: boolean; disabled: boolean; label: string; title?: string; onChange: () => void }) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={on}
      aria-label={label}
      title={title}
      disabled={disabled}
      onClick={onChange}
      className={`relative h-7 w-12 flex-shrink-0 rounded-full transition-colors disabled:opacity-50 ${on ? 'bg-brand' : 'bg-surface-container-highest'}`}
    >
      <span className={`absolute top-0.5 left-0.5 h-6 w-6 rounded-full bg-white shadow transition-transform ${on ? 'translate-x-5' : ''}`} />
    </button>
  );
}

function NewRole({ roles, onCancel, onCreated }: { roles: RoleInfo[]; onCancel: () => void; onCreated: (role: RoleInfo) => void }) {
  const [name, setName] = useState('');
  const [copyFrom, setCopyFrom] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const add = async () => {
    setBusy(true);
    setError(null);
    try {
      onCreated(await api.createRole(name.trim(), copyFrom ? Number(copyFrom) : undefined));
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  return (
    <div className="flex flex-col gap-6 rounded-[20px] bg-white p-5 shadow-tile sm:p-8">
      <h2 className="font-serif text-[20px] text-on-surface">Add a role</h2>
      {error && <Banner icon="error">{error}</Banner>}
      <Field label="Role name">
        <input value={name} onChange={(event) => setName(event.target.value)} autoFocus className={fieldClass} />
      </Field>
      <Field label="Start from" hint="You choose what it may do next.">
        <select value={copyFrom} onChange={(event) => setCopyFrom(event.target.value)} className={fieldClass}>
          <option value="">Nothing allowed</option>
          {roles.map((role) => (
            <option key={role.id} value={role.id}>
              A copy of {role.name}
            </option>
          ))}
        </select>
      </Field>
      <div className="flex gap-2">
        <button type="button" disabled={busy || name.trim().length < 2} onClick={() => void add()} className="h-12 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50">
          Add role
        </button>
        <button type="button" onClick={onCancel} className="h-12 rounded-xl px-4 text-[14px] font-medium text-on-surface-variant">
          Cancel
        </button>
      </div>
    </div>
  );
}

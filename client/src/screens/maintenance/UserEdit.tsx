import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Card, Field, FormPage, Line, Section, actionClass, fieldClass } from '../../components/FormPage';
import { PinEntry } from '../../components/PinEntry';
import { LicenseSeatPicker, LicenseSummary } from '../../components/LicenseSeatPicker';
import { Banner, Spinner } from '../../components/ui';
import { useAuth } from '../../state/auth';
import type { Staff } from '../../types';

const saveClass = 'flex h-12 items-center gap-2 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50';

/** /maintenance/users/new or /maintenance/users/:id: the account's details, and a new password or PIN for it. */
export function UserEdit() {
  const { can } = useAuth();
  const { id } = useParams();
  const isNew = id === 'new';
  const list = useAsync(() => api.listStaff({}), 'staff-edit');
  const member = isNew ? undefined : list.data?.find((m) => m.id === Number(id));

  if (!can('staff.manage')) {
    return (
      <FormPage maintenance title="Staff" back="/maintenance/users" backLabel="users">
        <Banner icon="lock" tone="warn">
          Only an admin can manage staff.
        </Banner>
      </FormPage>
    );
  }

  if (!isNew && !member) {
    return (
      <FormPage maintenance title="Staff" back="/maintenance/users" backLabel="users">
        {list.error ? <Banner icon="error">{list.error}</Banner> : list.loading ? <Spinner label="Loading staff" /> : <Banner icon="info">No such account.</Banner>}
      </FormPage>
    );
  }

  return <StaffForm key={id} member={member} reload={list.reload} />;
}

function StaffForm({ member, reload }: { member?: Staff; reload: () => void }) {
  const navigate = useNavigate();
  const { associate, branches } = useAuth();
  const [name, setName] = useState(member?.name ?? '');
  const [username, setUsername] = useState(member?.username ?? '');
  // A role that can manage staff or roles is an administrator's, and is not handed out from here.
  const roles = useAsync(() => api.roles(), 'roles-for-user');
  const handedOut = (roles.data?.roles ?? []).filter(
    (r) => r.name !== 'SuperAdmin' && !r.permissions.some((p) => p === 'staff.manage' || p === 'roles.manage')
      && (r.name !== 'Stockman' || member?.roleId === r.id || r.permissions.some((key) => roles.data?.permissions.some((p) => p.key === key))),
  );
  const [chosenRole, setChosenRole] = useState<number>(member?.roleId ?? 0);
  const roleId = chosenRole || handedOut[0]?.id || 0;
  const [branchId, setBranchId] = useState<number>(member?.branchId ?? branches[0]?.id ?? 0);
  const [password, setPassword] = useState('');
  const [pin, setPin] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [picking, setPicking] = useState(false);

  // Admins and the signed-in admin's own account are not edited here (the API refuses it); they only get new secrets.
  const editable = !member || (member.id !== associate?.id && handedOut.some((r) => r.id === member.roleId));
  const ready = name.trim() !== '' && branchId !== 0 && roleId !== 0 && username.trim() !== '' && (member !== undefined || (pin !== null && password.length >= 4));
  const replacement = !!member?.license && roleId !== member.roleId;

  const run = async (work: () => Promise<void>, done: string) => {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      await work();
      setNotice(done);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  const save = async () => {
    if (!member) {
      setBusy(true);
      setError(null);
      try {
        const created = await api.createStaff({ name, roleId, branchId, pin: pin!, username, password });
        navigate(created.license ? `/maintenance/users/${created.id}` : '/maintenance/users');
      } catch (caught) {
        setError(errorMessage(caught));
        setBusy(false);
      }
      return;
    }
    await run(async () => void (await api.updateStaff(member.id, { name, roleId, branchId, username })), `Saved ${name}.`);
  };

  return (
    <FormPage maintenance
      title={member ? member.name : 'New staff'}
      back="/maintenance/users"
      backLabel="users"
      actions={
        editable && (
          <button type="button" disabled={busy || !ready || replacement} onClick={() => void save()} className={saveClass}>
            {member ? 'Save changes' : 'Create account'}
          </button>
        )
      }
    >
      {error && <Banner icon="error">{error}</Banner>}
      {notice && (
        <Banner tone="info" icon="check_circle" onDismiss={() => setNotice(null)}>
          {notice}
        </Banner>
      )}

      <Card>
        {editable ? (
          <>
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <Field label="Full name">
                <input value={name} onChange={(e) => setName(e.target.value)} className={fieldClass} />
              </Field>
              <Field label="Username" hint="Letters, digits, dots, dashes or underscores.">
                <input
                  value={username}
                  onChange={(e) => setUsername(e.target.value)}
                  autoCapitalize="none"
                  autoComplete="off"
                  spellCheck={false}
                  className={fieldClass}
                />
              </Field>
              <Field label="Role">
                <select value={roleId} onChange={(e) => setChosenRole(Number(e.target.value))} disabled={member?.license?.pending} className={fieldClass}>
                  {handedOut.map((r) => (
                    <option key={r.id} value={r.id}>
                      {r.name}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="Branch">
                <select value={branchId} onChange={(e) => setBranchId(Number(e.target.value))} className={fieldClass}>
                  {branches.map((b) => (
                    <option key={b.id} value={b.id}>
                      {b.name}
                    </option>
                  ))}
                </select>
              </Field>
              {!member && (
                <Field label="Starting password" hint="4 characters or more. They can change it from their profile.">
                  <input value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="off" className={fieldClass} />
                </Field>
              )}
            </div>
            {!member && (
              <Section title="PIN for the quick checks (settings, hand-back, returns)">
                <PinEntry onChange={setPin} />
              </Section>
            )}
          </>
        ) : (
          <Section title="Account">
            <Line label="Name" value={member!.name} />
            <Line label="Username" value={member!.username} />
            <Line label="Role" value={member!.role} />
            <Line label="Branch" value={member!.branchName} />
          </Section>
        )}
      </Card>

      {member?.license && (
        <Card>
          <Section title="Employee license">
            <LicenseSummary license={member.license} />
            {member.license.assignmentRejected && <Banner icon="info" tone="warn">The last license change was rejected by the portal.</Banner>}
            {replacement && <Banner icon="info" tone="info">Choose a replacement seat to save the new role. Save other account changes separately.</Banner>}
            {member.license.pending && <button type="button" className={`${actionClass} w-fit`} onClick={reload}>Refresh license status</button>}
            {!member.license.pending && member.isActive && !picking && (
              <button type="button" className={`${actionClass} w-fit`} onClick={() => setPicking(true)}>{member.license.seatCode ? 'Replace seat' : 'Assign seat'}</button>
            )}
            {picking && !member.license.pending && member.isActive && (
              <LicenseSeatPicker
                load={api.staffLicenseSeats}
                assign={(seatId) => api.assignStaffLicense(member.id, roleId, seatId)}
                label={replacement ? 'Assign seat and change role' : 'Assign seat'}
                onAssigned={(license) => {
                  setPicking(false);
                  setNotice(license.pending ? 'License assignment is pending. Refresh to check its status.' : 'License assigned.');
                  reload();
                }}
              />
            )}
          </Section>
        </Card>
      )}

      {member && (
        <>
          <ResetPassword member={member} busy={busy} onSet={(value) => run(() => api.resetStaffPassword(member.id, value), `New password set for ${member.name}.`)} />
          <ResetPin member={member} busy={busy} onSet={(value) => run(() => api.resetStaffPin(member.id, value), `New PIN set for ${member.name}.`)} />
        </>
      )}
    </FormPage>
  );
}

function ResetPassword({ member, busy, onSet }: { member: Staff; busy: boolean; onSet: (password: string) => Promise<void> }) {
  const [password, setPassword] = useState('');

  return (
    <Card>
      <Section title="Reset password">
        <Field label="New password" hint={`4 characters or more. Tell ${member.name}; they can change it from their profile.`}>
          <input value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="off" className={fieldClass} />
        </Field>
        <button
          type="button"
          disabled={busy || password.length < 4}
          onClick={() => void onSet(password).then(() => setPassword(''))}
          className="h-12 rounded-xl bg-surface-container-low px-5 text-[14px] font-semibold text-on-surface hover:bg-surface-container disabled:opacity-50"
        >
          Set new password
        </button>
      </Section>
    </Card>
  );
}

function ResetPin({ member, busy, onSet }: { member: Staff; busy: boolean; onSet: (pin: string) => Promise<void> }) {
  const [pin, setPin] = useState<string | null>(null);
  const [round, setRound] = useState(0);

  return (
    <Card>
      <Section title={`Reset PIN for ${member.name}`}>
        <PinEntry key={round} onChange={setPin} />
        <button
          type="button"
          disabled={busy || pin === null}
          onClick={() => void onSet(pin!).then(() => setRound((n) => n + 1))}
          className="h-12 rounded-xl bg-surface-container-low px-5 text-[14px] font-semibold text-on-surface hover:bg-surface-container disabled:opacity-50"
        >
          Set new PIN
        </button>
      </Section>
    </Card>
  );
}

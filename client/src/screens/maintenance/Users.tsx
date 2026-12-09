import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { useAuth } from '../../state/auth';
import { ConfirmDialog } from '../../components/ConfirmDialog';
import { fieldClass } from '../../components/FormPage';
import { licenseLabel } from '../../components/LicenseSeatPicker';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, EmptyState, Icon, Spinner } from '../../components/ui';
import type { Staff } from '../../types';

/** Every account at every branch: add one, edit it (username, role, password, PIN) or switch it off. */
export function Users() {
  const navigate = useNavigate();
  const { associate, branches } = useAuth();
  const [branchId, setBranchId] = useState('');
  const [role, setRole] = useState('');
  const [status, setStatus] = useState('');
  const [confirming, setConfirming] = useState<Staff | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const roles = useAsync(() => api.roles(), 'roles-filter');
  const list = useAsync(
    () => api.listStaff({ branchId: branchId ? Number(branchId) : undefined, role: role || undefined, active: status === '' ? undefined : status === 'active' }),
    `${branchId}|${role}|${status}`,
  );

  const toggle = async (member: Staff) => {
    setConfirming(null);
    setActionError(null);
    try {
      await (member.isActive ? api.deactivateStaff(member.id) : api.reactivateStaff(member.id));
      list.reload();
    } catch (caught) {
      setActionError(errorMessage(caught));
    }
  };

  return (
    <MaintenancePage
      title="Users"
      actions={
        <button
          type="button"
          onClick={() => navigate('/maintenance/users/new')}
          className="flex h-12 items-center gap-2 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white hover:bg-brand-dark"
        >
          <Icon name="person_add" className="text-[20px]" />
          New user
        </button>
      }
    >
      <div className="flex gap-2">
        <select value={branchId} onChange={(e) => setBranchId(e.target.value)} aria-label="Branch" className={fieldClass}>
          <option value="">All branches</option>
          {branches.map((b) => (
            <option key={b.id} value={b.id}>
              {b.name}
            </option>
          ))}
        </select>
        <select value={role} onChange={(e) => setRole(e.target.value)} aria-label="Role" className={fieldClass}>
          <option value="">All roles</option>
          {roles.data?.roles.map((r) => (
            <option key={r.id} value={r.name}>
              {r.name}
            </option>
          ))}
        </select>
        <select value={status} onChange={(e) => setStatus(e.target.value)} aria-label="Status" className={fieldClass}>
          <option value="">Active and inactive</option>
          <option value="active">Active</option>
          <option value="inactive">Inactive</option>
        </select>
      </div>

      {actionError && (
        <Banner icon="error" onDismiss={() => setActionError(null)}>
          {actionError}
        </Banner>
      )}
      {list.error && <Banner icon="error">{list.error}</Banner>}
      {list.loading && !list.data && <Spinner label="Loading users" />}
      {list.data && list.data.length === 0 && <EmptyState icon="group" title="No users match" hint="Change the filters above." />}

      {list.data?.map((member) => {
        const isMe = member.id === associate?.id;
        return (
          <div key={member.id} className={`flex items-center gap-4 rounded-[20px] bg-white p-5 shadow-tile sm:p-6 ${member.isActive ? '' : 'opacity-60'}`}>
            <div className="min-w-0 flex-1">
              <div className="truncate text-[15px] font-semibold text-on-surface">
                {member.name}
                {isMe && <span className="ml-2 text-[12px] font-medium text-outline">(you)</span>}
              </div>
              <div className="text-[12px] text-outline">
                {member.username} • {member.role} • {member.branchName}
                {!member.isActive && ' • Inactive'}
                {member.license && ` • License ${licenseLabel(member.license)}`}
              </div>
            </div>
            <RowAction icon="edit" label="Edit" onClick={() => navigate(`/maintenance/users/${member.id}`)} />
            {!isMe && (
              <RowAction icon={member.isActive ? 'block' : 'undo'} label={member.isActive ? 'Deactivate' : 'Reactivate'} onClick={() => setConfirming(member)} />
            )}
          </div>
        );
      })}

      {confirming && (
        <ConfirmDialog
          title={confirming.isActive ? 'Deactivate this account?' : 'Reactivate this account?'}
          message={
            confirming.isActive
              ? `${confirming.name} will lose access. Their history is kept.${confirming.license ? ' Their license seat will be released.' : ''}`
              : confirming.license ? `${confirming.name} can be assigned a license again.`
                : `${confirming.name} will be able to sign in again with their current password.`
          }
          confirmLabel={confirming.isActive ? 'Deactivate' : 'Reactivate'}
          tone={confirming.isActive ? 'danger' : 'brand'}
          onConfirm={() => void toggle(confirming)}
          onCancel={() => setConfirming(null)}
        />
      )}
    </MaintenancePage>
  );
}

function RowAction({ icon, label, onClick }: { icon: string; label: string; onClick: () => void }) {
  return (
    <button
      type="button"
      onClick={onClick}
      className="flex h-12 items-center gap-1.5 rounded-xl bg-surface-container-low px-4 text-[13px] font-medium text-on-surface-variant hover:bg-surface-container"
    >
      <Icon name={icon} className="text-[18px]" />
      {label}
    </button>
  );
}

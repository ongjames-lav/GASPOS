import type { ReactNode } from 'react';
import { Navigate } from 'react-router-dom';
import { useAuth } from '../state/auth';
import { MaintenancePage } from './MaintenancePage';
import { ScopeBar } from './ScopeBar';
import { Banner } from './ui';

/** The head-office area, apart from the branch's own pages. Each entry opens by any one of its permissions ("a|b"). */
export const ADMIN_SECTIONS: { key: string; label: string; icon: string; to: string; permission: string; startsGroup?: boolean }[] = [
  { key: 'branches', label: 'Stations and access', icon: 'local_gas_station', to: '/admin/branches', permission: 'branches.manage' },
  { key: 'sessions', label: 'Active sessions', icon: 'badge', to: '/admin/sessions', permission: 'sessions.view' },
];

/** One head-office section: the sections this person may open on the left, the section's content on the right. */
export function AdminPage({
  title,
  actions,
  children,
  pickBusiness = false,
  pickBranch,
  allBranches = false,
  allLabel,
}: {
  title: string;
  actions?: ReactNode;
  children: ReactNode;
  /** Show where head office is working (the business, and the branch when pickBranch names its permission). */
  pickBusiness?: boolean;
  pickBranch?: string;
  allBranches?: boolean;
  allLabel?: string;
}) {
  return (
    <MaintenancePage title={title} actions={actions}>
      {(pickBusiness || pickBranch) && <ScopeBar allLabel={allLabel} branchPermission={pickBranch} allBranches={allBranches} />}
      {children}
    </MaintenancePage>
  );
}

/** /admin: the first section this person may open. */
export function AdminHome() {
  const { can } = useAuth();
  const first = ADMIN_SECTIONS.find((s) => s.permission.split('|').some(can));
  return first ? (
    <Navigate to={first.to} replace />
  ) : (
    <div className="mx-auto max-w-[640px] px-6 py-8">
      <Banner icon="lock" tone="warn">
        Your role does not allow any head-office section.
      </Banner>
    </div>
  );
}

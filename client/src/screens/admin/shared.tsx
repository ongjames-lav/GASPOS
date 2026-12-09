import { api } from '../../api';
import { useAsync } from '../../hooks';
import { useAuth } from '../../state/auth';
import { setBranch, useScope } from './business';

/** The branches this person may work on (all of them, or only their own), and which one is picked. */
export function useBranchChoice(allBranchesPermission: string) {
  const { associate, can } = useAuth();
  const { business, branch: picked } = useScope();
  const loaded = useAsync(() => api.adminBranches(), `admin-branches:${business}`);
  const own = associate?.branchId ?? 0;
  const branches = (loaded.data ?? []).filter((b) => can(allBranchesPermission) || b.id === own);
  const branchId = picked ?? (branches.find((b) => b.id === own) ?? branches[0])?.id ?? null;
  return { branches, branchId, setBranchId: setBranch, loading: loaded.loading, error: loaded.error };
}

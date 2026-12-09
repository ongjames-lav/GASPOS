import { Icon } from './ui';
import { useAuth } from '../state/auth';
import { AccountMenu } from './AccountMenu';
import { useSettings } from '../state/settings';
import { useNavDrawer } from './SidePanel';

export function AppHeader({ search, onSearch }: { search?: string; onSearch?: (term: string) => void }) {
  const { settings } = useSettings();
  const { setOpen: openMenu } = useNavDrawer();
  const { associate } = useAuth();

  return (
    <header className="sticky top-0 z-40 border-b border-outline-variant/50 bg-white">
      <div className="flex h-16 min-w-0 items-center gap-3 px-3 sm:px-6 md:h-[72px]">
        <button type="button" onClick={() => openMenu(true)} aria-label="Open station menu"
          className="flex size-11 shrink-0 items-center justify-center rounded-xl hover:bg-surface-container-low lg:hidden">
          <Icon name="menu" className="text-2xl" />
        </button>
        <div className="min-w-0">
          <div className="truncate text-sm font-semibold sm:text-base">{associate?.branchName || settings.businessName}</div>
        </div>
        {onSearch && (
          <div className="flex h-12 min-w-0 flex-1 items-center gap-2 rounded-xl bg-surface-container-low px-3">
            <Icon name="search" className="text-xl text-outline" />
            <input type="search" value={search ?? ''} onChange={(event) => onSearch(event.target.value)}
              placeholder="Search merchandise" aria-label="Search merchandise" className="min-w-0 flex-1 bg-transparent" />
          </div>
        )}
        <div className="ml-auto flex shrink-0 items-center gap-3">
          <span className="hidden max-w-44 truncate text-sm font-medium md:inline">{associate?.name}</span>
          <AccountMenu />
        </div>
      </div>
    </header>
  );
}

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
    <header className="sticky top-0 z-40 bg-sign text-sign-ink">
      <a href="#main" onClick={(event) => {
        event.preventDefault();
        const main = document.querySelector('main');
        main?.setAttribute('tabindex', '-1');
        main?.focus();
      }} className="absolute left-3 top-2 z-50 -translate-y-16 rounded-lg bg-white px-4 py-2 text-sm font-bold text-on-surface focus:translate-y-0">
        Skip to content
      </a>
      <div className="flex h-14 min-w-0 items-center gap-3 px-3 sm:px-6 md:h-16">
        <button type="button" onClick={() => openMenu(true)} aria-label="Open station menu"
          className="flex size-11 shrink-0 items-center justify-center rounded-xl hover:bg-sign-high lg:hidden">
          <Icon name="menu" className="text-2xl" />
        </button>
        <div className="min-w-0">
          <div className="truncate text-base font-bold tracking-wide sm:text-lg">{associate?.branchName || settings.businessName}</div>
        </div>
        {onSearch && (
          <div className="flex h-12 min-w-0 flex-1 items-center gap-2 rounded-xl bg-white px-3 text-on-surface">
            <Icon name="search" className="text-xl text-outline" />
            <input type="search" value={search ?? ''} onChange={(event) => onSearch(event.target.value)}
              placeholder="Search merchandise" aria-label="Search merchandise" className="min-w-0 flex-1 bg-transparent" />
          </div>
        )}
        <div className="ml-auto flex shrink-0 items-center gap-3">
          <span className="hidden max-w-44 truncate text-[15px] font-semibold md:inline">{associate?.name}</span>
          <AccountMenu />
        </div>
      </div>
    </header>
  );
}

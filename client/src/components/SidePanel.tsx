import { createContext, useContext, useState } from 'react';
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../state/auth';
import { arranged, groupsFor, stationHome, useNavPrefs } from './navMenu';
import type { Entry } from './navMenu';
import { Icon, SYSTEM_NAME } from './ui';


/** Screens that are a paper, a second monitor or a print: no panel around them. */
function isBare(pathname: string): boolean {
  return ['/counter/display', '/receipt/', '/invoice/', '/reading/', '/z-reading/'].some((prefix) => pathname.startsWith(prefix));
}

const COLLAPSED_KEY = 'pos.sidepanel-collapsed';

/** Below a full tablet width the side panel is a drawer: the header's menu button opens it. */
const NavDrawer = createContext<{ open: boolean; setOpen: (open: boolean) => void }>({ open: false, setOpen: () => {} });
export const useNavDrawer = () => useContext(NavDrawer);

function readCollapsed(): boolean {
  try {
    return localStorage.getItem(COLLAPSED_KEY) === '1';
  } catch {
    return false;
  }
}

/** Every signed-in page, with the panel on the left; the pages' own header holds search, the order and the profile. */
export function StaffShell() {
  const { pathname } = useLocation();
  if (isBare(pathname)) return <Outlet />;
  return <StationShell key={pathname} />;
}

function StationShell() {
  const [open, setOpen] = useState(false);

  return (
    <NavDrawer.Provider value={{ open, setOpen }}>
      <div className="flex min-h-dvh">
        <SidePanel />
        {open && <button type="button" aria-label="Close the menu" onClick={() => setOpen(false)} className="fixed inset-0 z-40 cursor-default bg-on-surface/40 lg:hidden" />}
        <div className="min-w-0 flex-1">
          <Outlet />
        </div>
      </div>
    </NavDrawer.Provider>
  );
}

function SidePanel() {
  const { can } = useAuth();
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const [collapsed, setCollapsed] = useState(readCollapsed);
  const [prefs] = useNavPrefs();
  const { open } = useNavDrawer();

  const toggle = () => {
    const next = !collapsed;
    setCollapsed(next);
    try {
      localStorage.setItem(COLLAPSED_KEY, next ? '1' : '0');
    } catch {
      // The panel still works without remembering its width.
    }
  };

  const here = (to: string) => {
    if (to === '/maintenance')
      return ['/maintenance', '/admin', '/products', '/import'].some((prefix) => pathname === prefix || pathname.startsWith(`${prefix}/`));
    return (pathname === to || pathname.startsWith(`${to}/`)) && !(to === '/reports' && pathname === '/reports/fuel-reconciliation');
  };
  // Labels show unless the person folded the panel on a wide screen; the drawer below lg always has them.
  const label = collapsed ? 'lg:hidden' : '';

  return (
    <aside
      aria-label="Pages"
      className={`fixed inset-y-0 left-0 z-50 flex h-dvh w-[280px] max-w-[85vw] flex-shrink-0 flex-col gap-1 border-r border-outline-variant/30 bg-surface-container-lowest px-3 py-4 transition-transform print:hidden lg:sticky lg:top-0 lg:z-30 lg:max-w-none lg:translate-x-0 ${
        open ? 'translate-x-0' : '-translate-x-full'
      } ${collapsed ? 'lg:w-[76px]' : 'lg:w-[216px]'}`}
    >
      <button
        type="button"
        onClick={() => navigate(stationHome(can))}
        aria-label={`${SYSTEM_NAME} home`}
        className="mb-3 flex h-12 items-center justify-center overflow-hidden"
      >
        {collapsed && <Icon name="local_gas_station" className="hidden text-[26px] text-brand lg:inline-block" />}
        <span className={`font-[family-name:var(--font-brand)] text-[26px] leading-none tracking-tight text-on-surface ${label}`}>{SYSTEM_NAME}</span>
      </button>

      {(() => {
        const groups = groupsFor(can);
        const custom = prefs.order.length > 0 || prefs.hidden.length > 0;
        const all = arranged(groups.flat(), prefs.order);
        const item = (entry: Entry) => (
          <NavLink
            key={entry.section}
            to={entry.to}
            title={entry.label}
            className={`flex h-11 items-center gap-3 rounded-xl px-3 text-[14px] transition-colors pointer-coarse:h-12 ${
              here(entry.to) ? 'bg-brand-tint font-semibold text-brand' : 'text-on-surface-variant hover:bg-surface-container-low hover:text-on-surface'
            }`}
          >
            <Icon name={entry.icon} className="flex-shrink-0 text-[22px]" filled={here(entry.to)} />
            <span className={`${label} flex-1 truncate text-left`}>{entry.label}</span>
          </NavLink>
        );

        return (
          <nav className="no-scrollbar flex min-h-0 flex-1 flex-col gap-1 overflow-y-auto">
            {custom
              ? all.filter((e) => !prefs.hidden.includes(e.section)).map(item)
              : groups.map((group, index) => (
                  <div key={index} className={`flex flex-col gap-1 ${index > 0 ? 'mt-2 border-t border-outline-variant/30 pt-3' : ''}`}>
                    {group.map(item)}
                  </div>
                ))}
          </nav>
        );
      })()}

      <NavLink
        to="/settings"
        title="Settings"
        className={`flex h-11 items-center gap-3 rounded-xl px-3 text-[14px] transition-colors pointer-coarse:h-12 ${
          here('/settings') ? 'bg-brand-tint font-semibold text-brand' : 'text-on-surface-variant hover:bg-surface-container-low hover:text-on-surface'
        }`}
      >
        <Icon name="settings" className="flex-shrink-0 text-[22px]" filled={here('/settings')} />
        <span className={`${label} flex-1 truncate text-left`}>Settings</span>
      </NavLink>

      <button
        type="button"
        onClick={toggle}
        aria-label={collapsed ? 'Expand the side panel' : 'Collapse the side panel'}
        className="hidden h-11 items-center gap-3 rounded-xl px-3 text-[13px] text-outline hover:bg-surface-container-low hover:text-on-surface lg:flex"
      >
        <Icon name={collapsed ? 'keyboard_double_arrow_right' : 'keyboard_double_arrow_left'} className="flex-shrink-0 text-[20px]" />
        {!collapsed && <span>Collapse</span>}
      </button>
    </aside>
  );
}

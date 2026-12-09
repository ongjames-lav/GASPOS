import { useEffect, useState } from 'react';
import { useAuth } from '../state/auth';

export interface Entry {
  section: string;
  label: string;
  to: string;
  icon: string;
}

export function groupsFor(can: (permission: string) => boolean): Entry[][] {
  const page = (permission: string, entry: Entry): Entry[] => (can(permission) ? [entry] : []);
  const register = ['register.use', 'counter.use'].some(can);
  return [
    [
      ...page('dashboard.view', { section: 'dashboard', label: 'Station overview', to: '/dashboard', icon: 'dashboard' }),
      ...(register ? [{ section: 'register', label: 'Fuel register', to: '/register', icon: 'point_of_sale' }] : []),
      ...page('till.manage', { section: 'shifts', label: 'Till & shifts', to: '/shifts', icon: 'payments' }),
      ...(register || can('dashboard.view') ? [{ section: 'today', label: "Today's sales", to: '/today', icon: 'receipt_long' }] : []),
    ],
    [
      ...page('customers.use', { section: 'customers', label: 'Invoice customers', to: '/customers', icon: 'person_search' }),
      ...page('returns.use', { section: 'returns', label: 'Returns & refunds', to: '/returns', icon: 'assignment_return' }),
      ...(['audit.view', 'till.manage'].some(can) ? [{ section: 'reconcile', label: 'Fuel reconciliation', to: '/reports/fuel-reconciliation', icon: 'local_gas_station' }] : []),
      ...page('audit.view', { section: 'reports', label: 'Sales & BIR reports', to: '/reports', icon: 'monitoring' }),
    ],
    [
      ...(['settings.manage', 'staff.manage', 'roles.manage', 'products.manage', 'branches.manage', 'sessions.view'].some(can)
        ? [{ section: 'maintenance', label: 'Maintenance', to: '/maintenance', icon: 'tune' }]
        : []),
    ],
  ].filter((group) => group.length > 0);
}

export function stationHome(can: (permission: string) => boolean): string {
  return can('register.use') || can('counter.use') ? '/register' : groupsFor(can)[0]?.[0]?.to ?? '/profile';
}

/** What one person chose for the menu: the order of the pages and the ones they hid. Kept in this browser, per person. */
export interface NavPrefs {
  order: string[];
  hidden: string[];
}

export const EMPTY_PREFS: NavPrefs = { order: [], hidden: [] };
const prefsKey = (associateId: number) => `pos.nav:${associateId}`;

function readPrefs(associateId: number | undefined): NavPrefs {
  if (associateId === undefined) return EMPTY_PREFS;
  try {
    const stored = JSON.parse(localStorage.getItem(prefsKey(associateId)) ?? 'null') as Partial<NavPrefs> | null;
    return { order: Array.isArray(stored?.order) ? stored.order : [], hidden: Array.isArray(stored?.hidden) ? stored.hidden : [] };
  } catch {
    return EMPTY_PREFS;
  }
}

function writePrefs(associateId: number | undefined, prefs: NavPrefs) {
  if (associateId === undefined) return;
  try {
    if (prefs.order.length === 0 && prefs.hidden.length === 0) localStorage.removeItem(prefsKey(associateId));
    else localStorage.setItem(prefsKey(associateId), JSON.stringify(prefs));
  } catch {
    // The menu still works for this visit without remembering the choice.
  }
  window.dispatchEvent(new Event(NAV_CHANGED));
}

/** Fired when someone saves a new menu order, so the open side panel follows at once. */
const NAV_CHANGED = 'pos.nav-changed';

/** The signed-in person's menu choice, and a way to save a new one (kept in this browser, per person). */
export function useNavPrefs(): [NavPrefs, (next: NavPrefs) => void] {
  const { associate } = useAuth();
  const id = associate?.id;
  const [prefs, setPrefs] = useState(() => readPrefs(id));
  useEffect(() => {
    const read = () => setPrefs(readPrefs(id));
    read();
    window.addEventListener(NAV_CHANGED, read);
    return () => window.removeEventListener(NAV_CHANGED, read);
  }, [id]);
  return [prefs, (next) => writePrefs(id, next)];
}


/** The entries in the person's order; pages they have not placed yet (a new permission or module) follow in the usual order. */
export function arranged(entries: Entry[], order: string[]): Entry[] {
  const rank = (e: Entry) => {
    const i = order.indexOf(e.section);
    return i < 0 ? order.length : i;
  };
  return entries.map((e, i) => ({ e, i })).sort((a, b) => rank(a.e) - rank(b.e) || a.i - b.i).map((x) => x.e);
}


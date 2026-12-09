import { Fragment, createElement, useEffect, useSyncExternalStore, type ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';

/**
 * Where head office is working: a business (separate-businesses mode; null = head office's own database) and a branch inside it.
 * Kept for the tab and mirrored in the address (?b=<code>&br=<id>), so a refresh or a pasted link opens the same place.
 */
const BUSINESS = 'hq-business';
const BRANCH = 'hq-branch';

type Scope = { business: string | null; branch: number | null };

function remembered(key: string): string | null {
  try {
    return sessionStorage.getItem(key);
  } catch {
    return null; // storage may be blocked; the choice then lasts until the page reloads
  }
}

function remember(key: string, value: string | null) {
  try {
    if (value) sessionStorage.setItem(key, value);
    else sessionStorage.removeItem(key);
  } catch {
    /* see above */
  }
}

// The address wins over what the tab remembers, so a shared link lands in the right place before anything loads.
const fromAddress = new URLSearchParams(typeof location === 'undefined' ? '' : location.search);
let scope: Scope = {
  business: fromAddress.get('b') || remembered(BUSINESS) || null,
  branch: Number(fromAddress.get('br') || remembered(BRANCH)) || null,
};
let dirty = false;
const listeners = new Set<() => void>();

const publish = (next: Scope) => {
  scope = next;
  remember(BUSINESS, next.business);
  remember(BRANCH, next.branch === null ? null : String(next.branch));
  listeners.forEach((listen) => listen());
};

export const getBusiness = () => scope.business;
export const getBranch = () => scope.branch;

/** Changing the business forgets the branch: branch ids belong to one business. */
export const setBusiness = (code: string | null) => publish({ business: code, branch: null });
export const setBranch = (id: number | null) => publish({ ...scope, branch: id });

/** Editors report unsaved edits here so the scope switcher can ask before leaving them behind. */
export const setDirty = (value: boolean) => {
  dirty = value;
};
export const isDirty = () => dirty;

function subscribe(listen: () => void) {
  listeners.add(listen);
  return () => listeners.delete(listen);
}

export function useScope(): Scope {
  useSyncExternalStore(subscribe, () => scope);
  return scope;
}

export const useBusiness = () => [useScope().business, setBusiness] as const;

/** Writes the current place into the address (replace, so the back button is not filled with every pick). */
export function useScopeInAddress() {
  const [params, setParams] = useSearchParams();
  const { business, branch } = useScope();
  useEffect(() => {
    const b = params.get('b');
    const br = params.get('br');
    if ((b ?? null) === business && (br ?? null) === (branch === null ? null : String(branch))) return;
    const next = new URLSearchParams(params);
    if (business) next.set('b', business);
    else next.delete('b');
    if (branch !== null) next.set('br', String(branch));
    else next.delete('br');
    setParams(next, { replace: true });
  }, [business, branch, params, setParams]);
}

/** The ?b=&br= suffix for links that stay in the same place. */
export const scopeSearch = ({ business, branch }: Scope) =>
  business ? `?b=${encodeURIComponent(business)}${branch === null ? '' : `&br=${branch}`}` : '';

/** Remounts what is inside when the business changes, so no edit or selection from one business leaks into another. */
export function Scoped({ children }: { children: ReactNode }) {
  const { business } = useScope();
  return createElement(Fragment, { key: business ?? '' }, children);
}

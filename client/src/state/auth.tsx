import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import type { ReactNode } from 'react';
import { api, ApiError, errorMessage, setCacheScope } from '../api';
import type { Associate, Branch, SessionMode } from '../types';

interface LoginFailure {
  attemptsRemaining?: number;
  retryAfterSeconds?: number | null;
  message?: string;
}

interface AuthValue {
  associate: Associate | null;
  /** 'staff' while signed out, so nothing client-only shows before a session exists. */
  mode: SessionMode;
  branches: Branch[];
  loading: boolean;
  error: string | null;
  attemptsRemaining: number | null;
  lockedForSeconds: number | null;
  signIn: (username: string, password: string) => Promise<boolean>;
  signOut: (reason?: 'idle') => Promise<void>;
  /** Hands the tablet to the client: the same session, restricted server-side. */
  enterClientMode: () => Promise<void>;
  /** Takes it back with any associate's PIN at this branch; that associate becomes the session. */
  exitClientMode: (pin: string) => Promise<boolean>;
  clearError: () => void;
  passwordSet: () => void;
  /** Whether this person's role allows something (a permission key such as 'products.manage'). */
  can: (permission: string) => boolean;
}

/**
 * Set by a successful handback, read once by the staff catalogue to show the client's lists.
 * Router state cannot carry it: the route guard's redirect replaces the Waiting screen's navigate.
 */
export const HANDBACK_KEY = 'ilaw.atbp.handback';

/** The device's position for a branch's sign-in area, or an error that says what to do. */
function currentPosition(): Promise<{ latitude: number; longitude: number; accuracyM: number }> {
  return new Promise((resolve, reject) => {
    if (!navigator.geolocation) return reject(new Error('This browser cannot give a location, so it cannot sign in at this branch.'));
    navigator.geolocation.getCurrentPosition(
      (p) => resolve({ latitude: p.coords.latitude, longitude: p.coords.longitude, accuracyM: p.coords.accuracy }),
      (e) =>
        reject(
          new Error(
            e.code === e.PERMISSION_DENIED
              ? 'Location is blocked. Allow location for this site in the browser, then sign in again.'
              : 'The device could not find its location. Move near a window or turn on GPS, then try again.',
          ),
        ),
      { enableHighAccuracy: true, timeout: 10_000, maximumAge: 0 },
    );
  });
}

/** The branch this tablet last signed in to, so the screens before sign-in can say where they are. */
const LAST_BRANCH_KEY = 'ilaw.atbp.branch';

const AuthContext = createContext<AuthValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [associate, setAssociate] = useState<Associate | null>(null);
  const [branches, setBranches] = useState<Branch[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [attemptsRemaining, setAttemptsRemaining] = useState<number | null>(null);
  const [lockedForSeconds, setLockedForSeconds] = useState<number | null>(null);

  // During render, not in an effect: child screens fetch in their own effects, which run first.
  setCacheScope(associate ? `${associate.mode}:${associate.branchId}` : null);

  useEffect(() => {
    if (!associate) return;
    try {
      localStorage.setItem(LAST_BRANCH_KEY, String(associate.branchId));
    } catch {
      // Blocked storage: the tablet just forgets its branch.
    }
  }, [associate]);

  // Restore an existing cookie session, and load branches for the sign-in selector.
  useEffect(() => {
    let cancelled = false;

    Promise.allSettled([api.me(), api.branches()]).then(([me, branchList]) => {
      if (cancelled) return;

      if (me.status === 'fulfilled') setAssociate(me.value);
      if (branchList.status === 'fulfilled') setBranches(branchList.value);

      setLoading(false);
    });

    return () => {
      cancelled = true;
    };
  }, []);

  /** Shared by every PIN entry: records the lockout details the keypad shows. */
  const pinAttempt = useCallback(async (attempt: () => Promise<Associate>) => {
    setError(null);

    try {
      const signedIn = await attempt();
      setAssociate(signedIn);
      setAttemptsRemaining(null);
      setLockedForSeconds(null);
      return true;
    } catch (caught) {
      if (caught instanceof ApiError) {
        const failure = (caught.payload ?? {}) as LoginFailure;
        setAttemptsRemaining(failure.attemptsRemaining ?? null);
        setLockedForSeconds(failure.retryAfterSeconds ?? null);
        setError(failure.message ?? caught.message);
      } else {
        setError(errorMessage(caught));
      }
      return false;
    }
  }, []);

  const signIn = useCallback(
    (username: string, password: string) =>
      pinAttempt(async () => {
        try {
          return await api.login(username, password);
        } catch (caught) {
          // A branch with a sign-in area asks for the device's position: get it (the browser asks once) and try again.
          if (!(caught instanceof ApiError) || (caught.payload as { code?: string } | null)?.code !== 'location_required') throw caught;
          return await api.login(username, password, await currentPosition());
        }
      }),
    [pinAttempt],
  );

  const exitClientMode = useCallback(
    (pin: string) =>
      pinAttempt(async () => {
        const staff = await api.staffMode(pin);
        // Before the session flips, so the catalogue the guard redirects to already sees it.
        sessionStorage.setItem(HANDBACK_KEY, '1');
        return staff;
      }),
    [pinAttempt],
  );

  const enterClientMode = useCallback(async () => {
    await api.clientMode();
    setAssociate((current) => (current ? { ...current, mode: 'client' } : current));
  }, []);

  const signOut = useCallback(async (reason?: 'idle') => {
    try {
      await api.logout(reason);
    } catch {
      // A failed sign-out still clears the local session.
    } finally {
      setAssociate(null);
    }
  }, []);

  const clearError = useCallback(() => setError(null), []);

  /** After the first password is chosen: the account no longer needs one. */
  const can = useCallback((permission: string) => associate?.permissions.includes(permission) ?? false, [associate]);

  const passwordSet = useCallback(() => setAssociate((current) => (current ? { ...current, needsPassword: false } : current)), []);

  const value = useMemo<AuthValue>(
    () => ({
      associate,
      mode: associate?.mode ?? 'staff',
      branches,
      loading,
      error,
      attemptsRemaining,
      lockedForSeconds,
      signIn,
      signOut,
      enterClientMode,
      exitClientMode,
      clearError,
      passwordSet,
      can,
    }),
    [
      associate,
      branches,
      loading,
      error,
      attemptsRemaining,
      lockedForSeconds,
      signIn,
      signOut,
      enterClientMode,
      exitClientMode,
      clearError,
      passwordSet,
      can,
    ],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthValue {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth must be used inside AuthProvider');
  return value;
}

/** This tablet's branch: the signed-in associate's, else the one it last signed in to, else none. */
export function useTabletBranch(): Branch | null {
  const { associate, branches } = useAuth();
  let remembered = Number.NaN;
  try {
    remembered = Number(localStorage.getItem(LAST_BRANCH_KEY));
  } catch {
    // Blocked storage.
  }
  const id = associate?.branchId ?? remembered;
  return branches.find((branch) => branch.id === id) ?? null;
}

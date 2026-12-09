import { useCallback, useEffect, useRef, useState } from 'react';
import { errorMessage } from './api';
import { apiUrl } from './paths';

interface AsyncState<T> {
  data: T | null;
  loading: boolean;
  error: string | null;
}

interface UseAsyncOptions {
  /** Default true: while a new key loads, the old data stays on screen. False: nothing shows until the new data is in. */
  keepPrevious?: boolean;
}

/**
 * Runs a loader and re-runs it when `key` changes. The loader itself is intentionally not
 * a dependency: callers pass a key that captures whatever the loader closes over, which
 * avoids re-fetching on every render.
 */
export function useAsync<T>(load: () => Promise<T>, key: string, { keepPrevious = true }: UseAsyncOptions = {}) {
  const [state, setState] = useState<AsyncState<T> & { key: string }>({ data: null, loading: true, error: null, key });
  const [nonce, setNonce] = useState(0);

  const loadRef = useRef(load);
  useEffect(() => {
    loadRef.current = load;
  });

  useEffect(() => {
    let cancelled = false;
    setState((previous) => ({ ...previous, loading: true, error: null, key }));

    loadRef
      .current()
      .then((data) => {
        if (!cancelled) setState({ data, loading: false, error: null, key });
      })
      .catch((error: unknown) => {
        if (!cancelled) setState({ data: null, loading: false, error: errorMessage(error), key });
      });

    return () => {
      cancelled = true;
    };
  }, [key, nonce]);

  const reload = useCallback(() => setNonce((value) => value + 1), []);

  // Re-reads without blanking the screen: the old data stays put while the request is in
  // flight, and a failed poll leaves the last good result alone. Used by screens that
  // keep themselves current in the background.
  const alive = useRef(true);
  useEffect(() => {
    alive.current = true;
    return () => {
      alive.current = false;
    };
  }, []);

  const refresh = useCallback(async () => {
    try {
      const data = await loadRef.current();
      if (alive.current) setState({ data, loading: false, error: null, key });
    } catch {
      // Best effort — the explicit reload is what reports a failure to the user.
    }
  }, []);

  // The render before the effect runs still holds the old key's data: hide it when the screen asked not to keep it.
  const stale = !keepPrevious && state.key !== key;
  return { data: stale ? null : state.data, loading: stale ? true : state.loading, error: stale ? null : state.error, reload, refresh };
}

/**
 * Listens for live changes to the signed-in associate's own orders. `onChange` receives the
 * order number that moved, or `null` after a reconnect, when anything might have moved
 * while the stream was down and the caller should re-read what it is showing.
 *
 * The browser reconnects on its own; a stream closed by a sleep or a restart is reopened
 * when the tablet wakes.
 */
export function useOrderEvents(onChange: (number: string | null) => void): void {
  const handler = useRef(onChange);
  useEffect(() => {
    handler.current = onChange;
  });

  useEffect(() => {
    let stream: EventSource | null = null;
    let opened = false;

    const connect = () => {
      stream?.close();
      stream = new EventSource(apiUrl('api/orders/stream'), { withCredentials: true });

      stream.addEventListener('open', () => {
        // The first open is the page's own load; later ones mean we missed events.
        if (opened) handler.current(null);
        opened = true;
      });

      stream.addEventListener('order', (event) => {
        handler.current((event as MessageEvent<string>).data);
      });
    };

    connect();

    const onWake = () => {
      if (document.visibilityState !== 'visible') return;
      if (stream?.readyState === EventSource.CLOSED) connect();
    };

    document.addEventListener('visibilitychange', onWake);
    window.addEventListener('online', onWake);

    return () => {
      stream?.close();
      document.removeEventListener('visibilitychange', onWake);
      window.removeEventListener('online', onWake);
    };
  }, []);
}

/** Tracks `navigator.onLine`, which is what drives the offline banner. */
export function useOnline(): boolean {
  const [online, setOnline] = useState(() => navigator.onLine);

  useEffect(() => {
    const up = () => setOnline(true);
    const down = () => setOnline(false);

    window.addEventListener('online', up);
    window.addEventListener('offline', down);

    return () => {
      window.removeEventListener('online', up);
      window.removeEventListener('offline', down);
    };
  }, []);

  return online;
}

const ACTIVITY_EVENTS = ['pointerdown', 'keydown', 'wheel', 'touchstart'] as const;

/** Fires `onIdle` after the timeout passes with no interaction. */
export function useIdleTimer(onIdle: () => void, timeoutMs: number, enabled = true): void {
  const callbackRef = useRef(onIdle);

  useEffect(() => {
    callbackRef.current = onIdle;
  }, [onIdle]);

  useEffect(() => {
    if (!enabled) return;

    let timer = window.setTimeout(() => callbackRef.current(), timeoutMs);

    const reset = () => {
      window.clearTimeout(timer);
      timer = window.setTimeout(() => callbackRef.current(), timeoutMs);
    };

    for (const event of ACTIVITY_EVENTS) {
      window.addEventListener(event, reset, { passive: true });
    }

    return () => {
      window.clearTimeout(timer);
      for (const event of ACTIVITY_EVENTS) {
        window.removeEventListener(event, reset);
      }
    };
  }, [timeoutMs, enabled]);
}

/** Persists which order the tablet is working on across reloads. */
export const ACTIVE_ORDER_KEY = 'ilaw.atbp.active-order';

/**
 * Calls <code>onChange</code> whenever the stock room's list may have changed: an event on its stream, or the tablet
 * waking. Events are only hints to read the list again.
 */
export function useStockroomFeed(onChange: () => void, enabled = true): void {
  const handler = useRef(onChange);
  useEffect(() => {
    handler.current = onChange;
  });

  useEffect(() => {
    if (!enabled) return;
    const stream = new EventSource(apiUrl('api/stockroom/stream'), { withCredentials: true });
    stream.addEventListener('stockroom', () => handler.current());
    const onWake = () => document.visibilityState === 'visible' && handler.current();
    document.addEventListener('visibilitychange', onWake);
    return () => {
      stream.close();
      document.removeEventListener('visibilitychange', onWake);
    };
  }, [enabled]);
}

/** Calls <code>onChange</code> when a stock transfer involving this branch changes status, or the tablet wakes. Events are only hints to read again. */
export function useTransferFeed(onChange: () => void, enabled = true): void {
  const handler = useRef(onChange);
  useEffect(() => {
    handler.current = onChange;
  });

  useEffect(() => {
    if (!enabled) return;
    const stream = new EventSource(apiUrl('api/transfers/stream'), { withCredentials: true });
    stream.addEventListener('transfer', () => handler.current());
    const onWake = () => document.visibilityState === 'visible' && handler.current();
    document.addEventListener('visibilitychange', onWake);
    return () => {
      stream.close();
      document.removeEventListener('visibilitychange', onWake);
    };
  }, [enabled]);
}

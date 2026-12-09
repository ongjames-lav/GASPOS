import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import type { ReactNode } from 'react';
import { api, ApiError, type SaveWishlistPayload } from '../api';
import { enqueue } from '../offline';
import { randomId } from '../paths';
import { useAuth } from './auth';
import { choiceMap, lineKey, type LineOptions } from './order';
import type { ProductDetail, WishlistLine } from '../types';

interface WishlistValue {
  lines: WishlistLine[];
  /** Bumps on every add, so the header can react to it. */
  lastAdded: { productId: number; n: number } | null;
  /** What the list comes to at today's shelf prices, for the goal bar. */
  total: number;
  add: (product: ProductDetail, options: LineOptions, quantity?: number) => void;
  setQuantity: (key: string, quantity: number) => void;
  remove: (key: string) => void;
  clear: () => void;
  /** Never throws: anything the server did not take is queued, and the list is cleared either way. */
  save: (mobile?: string, consent?: boolean) => Promise<'saved' | 'queued'>;
}

const WishlistContext = createContext<WishlistValue | null>(null);

/** The client's list lives in memory only; the spec discards it on idle and on handback. */
export function WishlistProvider({ children }: { children: ReactNode }) {
  const { mode } = useAuth();
  const [lines, setLines] = useState<WishlistLine[]>([]);
  const [lastAdded, setLastAdded] = useState<{ productId: number; n: number } | null>(null);

  const clear = useCallback(() => setLines([]), []);

  // An associate taking the tablet back must not leave an unsaved list for the next client.
  useEffect(() => {
    if (mode !== 'client') setLines([]);
  }, [mode]);

  const add = useCallback((product: ProductDetail, options: LineOptions, quantity = 1) => {
    const line: WishlistLine = {
      productId: product.id,
      sku: product.sku,
      name: product.name,
      imageUrl: product.imageUrl,
      quantity,
      unitPrice: product.promoPrice ?? product.price,
      // In the product's option order, so the same choice always makes the same key.
      options: product.options.map((option) => ({ name: option.name, value: options[option.name] ?? option.values[0] ?? '' })),
    };
    const key = lineKey(line);

    setLines((current) =>
      current.some((entry) => lineKey(entry) === key)
        ? current.map((entry) => (lineKey(entry) === key ? { ...entry, quantity: entry.quantity + quantity } : entry))
        : [...current, line],
    );
    setLastAdded((last) => ({ productId: product.id, n: (last?.n ?? 0) + 1 }));
  }, []);

  const setQuantity = useCallback((key: string, quantity: number) => {
    setLines((current) => current.map((entry) => (lineKey(entry) === key ? { ...entry, quantity } : entry)));
  }, []);

  const remove = useCallback((key: string) => {
    setLines((current) => current.filter((entry) => lineKey(entry) !== key));
  }, []);

  const save = useCallback(
    async (mobile?: string, consent = false): Promise<'saved' | 'queued'> => {
      const clientRef = randomId();
      const payload: SaveWishlistPayload = {
        clientRef,
        lines: lines.map((line) => ({
          productId: line.productId,
          quantity: line.quantity,
          options: choiceMap(line.options),
        })),
        mobile: mobile?.trim() || undefined,
        consent,
      };

      try {
        await api.saveWishlist(payload);
        return 'saved';
      } catch (error) {
        const status = error instanceof ApiError ? error.status : null;

        // Refused outright (400 and the like): a replay cannot succeed, and MyList already
        // blocks the cases it knows about, so this is only logged.
        if (status !== null && status < 500 && status !== 401 && status !== 403) {
          console.error('Wishlist rejected by the server', error);
          return 'saved';
        }

        // Offline, session lapsed, or a server error: keep it for the outbox replay.
        try {
          await enqueue({ kind: 'wishlist', key: clientRef, clientRef, payload, queuedAt: new Date().toISOString() });
        } catch (queueError) {
          console.error('Wishlist could not be queued', queueError);
        }
        return 'queued';
      } finally {
        setLines([]);
      }
    },
    [lines],
  );

  const total = useMemo(() => lines.reduce((sum, line) => sum + (line.unitPrice ?? 0) * line.quantity, 0), [lines]);

  const value = useMemo<WishlistValue>(
    () => ({ lines, lastAdded, total, add, setQuantity, remove, clear, save }),
    [lines, lastAdded, total, add, setQuantity, remove, clear, save],
  );

  return <WishlistContext.Provider value={value}>{children}</WishlistContext.Provider>;
}

export function useWishlist(): WishlistValue {
  const value = useContext(WishlistContext);
  if (!value) throw new Error('useWishlist must be used inside WishlistProvider');
  return value;
}

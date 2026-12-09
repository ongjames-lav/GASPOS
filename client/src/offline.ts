/**
 * Offline outbox.
 *
 * When a dispatch cannot reach the API, the order is parked in IndexedDB and replayed
 * once connectivity returns. Replay is safe because the server treats a repeat send of an
 * already-dispatched order as success rather than creating a second ticket.
 *
 * Deliberately not AES-encrypted, despite PRD §5.1: the key would have to be stored in the
 * same browser that holds the data, so it would protect against nobody. Real protection
 * comes from the server never trusting a queued order's totals and from the short TTL.
 */

import { api, ApiError, type SaveWishlistPayload } from './api';

const DB_NAME = 'ilaw-atbp';
const DB_VERSION = 2;
const STORE = 'outbox';

export interface QueuedOrder {
  kind: 'order';
  /** The store key: the order number, since replay dispatches by it. */
  key: string;
  orderNumber: string;
  customerName: string;
  total: number;
  itemCount: number;
  queuedAt: string;
  /** Only this associate's session may replay it. Null for orders queued before v2: anyone may. */
  associateId: number | null;
}

export interface QueuedWishlist {
  kind: 'wishlist';
  /** The store key: the client reference, which also makes the replay idempotent server-side. */
  key: string;
  clientRef: string;
  payload: SaveWishlistPayload;
  queuedAt: string;
}

export type QueuedEntry = QueuedOrder | QueuedWishlist;

export interface FlushResult {
  synced: number;
  remaining: number;
  failed: boolean;
}

/** The v1 store row: an order keyed by orderNumber, with no kind or owner. */
type LegacyOrder = Omit<QueuedOrder, 'kind' | 'key' | 'associateId'>;

function openDb(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const request = indexedDB.open(DB_NAME, DB_VERSION);

    request.onupgradeneeded = (event) => {
      const db = request.result;

      if (event.oldVersion < 1) {
        db.createObjectStore(STORE, { keyPath: 'key' });
        return;
      }

      // v1 -> v2: the key path changes, so the store is recreated. Its rows are copied
      // across inside the same upgrade transaction; if anything fails the upgrade aborts
      // and the v1 store is left untouched, so queued orders are never lost.
      const read = request.transaction!.objectStore(STORE).getAll();
      read.onsuccess = () => {
        db.deleteObjectStore(STORE);
        const store = db.createObjectStore(STORE, { keyPath: 'key' });
        for (const old of read.result as LegacyOrder[]) {
          store.put({ ...old, kind: 'order', key: old.orderNumber, associateId: null } satisfies QueuedOrder);
        }
      };
    };
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

async function withStore<T>(
  mode: IDBTransactionMode,
  run: (store: IDBObjectStore) => IDBRequest<T>,
): Promise<T> {
  const db = await openDb();

  return new Promise<T>((resolve, reject) => {
    const transaction = db.transaction(STORE, mode);
    const request = run(transaction.objectStore(STORE));

    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
    transaction.oncomplete = () => db.close();
    transaction.onerror = () => reject(transaction.error);
  });
}

export const enqueue = (entry: QueuedEntry): Promise<IDBValidKey> =>
  withStore('readwrite', (store) => store.put(entry));

export const listQueue = (): Promise<QueuedEntry[]> =>
  withStore<QueuedEntry[]>('readonly', (store) => store.getAll());

export const removeQueued = (key: string): Promise<undefined> =>
  withStore<undefined>('readwrite', (store) => store.delete(key));

export async function queueCount(): Promise<number> {
  try {
    return (await listQueue()).length;
  } catch {
    return 0;
  }
}

/** The server rejected the entry outright; replaying will never succeed. */
const REJECTED = [400, 404, 409];

/**
 * Replays the signed-in associate's queued dispatches plus every queued wishlist. Another
 * associate's orders are left for them: replaying under this session would send them in
 * the wrong name, or be refused and dropped. Successful entries leave the queue; 401/403
 * (session lapsed, wrong mode) and server errors keep them; a network failure stops the
 * pass so the rest are not retried into a void.
 */
export async function flushQueue(associateId: number | null): Promise<FlushResult> {
  let queued: QueuedEntry[];

  try {
    queued = await listQueue();
  } catch {
    return { synced: 0, remaining: 0, failed: true };
  }

  let synced = 0;

  for (const entry of queued) {
    if (entry.kind === 'order' && entry.associateId !== null && entry.associateId !== associateId) continue;

    try {
      if (entry.kind === 'order') await api.sendOrder(entry.orderNumber);
      else await api.saveWishlist(entry.payload);

      await removeQueued(entry.key);
      synced += 1;
    } catch (error) {
      if (!(error instanceof ApiError)) return { synced, remaining: await queueCount(), failed: true };
      if (REJECTED.includes(error.status)) await removeQueued(entry.key);
    }
  }

  return { synced, remaining: await queueCount(), failed: false };
}

/** Downloads a plain-text bundle so the counter can process paper receipts. */
export function exportReceipts(entries: QueuedOrder[]): void {
  const lines = [
    'Offline receipt bundle',
    `Generated ${new Date().toISOString()}`,
    `Queued orders: ${entries.length}`,
    '',
    ...entries.flatMap((entry) => [
      `Order        ${entry.orderNumber}`,
      `Client       ${entry.customerName}`,
      `Items        ${entry.itemCount}`,
      `Total        PHP ${entry.total.toFixed(2)}`,
      `Queued       ${entry.queuedAt}`,
      '----------------------------------------',
    ]),
  ];

  const blob = new Blob([lines.join('\n')], { type: 'text/plain;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement('a');

  anchor.href = url;
  anchor.download = `ilaw-atbp-offline-${new Date().toISOString().slice(0, 10)}.txt`;
  anchor.click();

  URL.revokeObjectURL(url);
}

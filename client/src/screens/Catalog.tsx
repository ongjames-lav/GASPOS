import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { api } from '../api';
import { useAsync, useOnline } from '../hooks';
import { exportReceipts, flushQueue, listQueue, removeQueued, type QueuedOrder } from '../offline';
import { maskMobile, formatMoney, formatMoneyShort, relativeTime } from '../format';
import { AppHeader } from '../components/AppHeader';
import { ProductCard } from '../components/ProductCard';
import { Overlay } from '../components/Overlay';
import { ProductSheet } from './ProductSheet';
import { Icon, Chip, Banner, EmptyState } from '../components/ui';
import { Pagination, pageOf } from '../components/Pagination';
import { claimProblem, useOrder } from '../state/order';
import { HANDBACK_KEY, useAuth } from '../state/auth';
import type { Wishlist } from '../types';

/** Only lists from this visit: older ones are found from My day or the client's record. */
const HANDBACK_WINDOW_MS = 30 * 60_000;

export function Catalog() {
  const navigate = useNavigate();
  const online = useOnline();
  const { order, error: cartError, dismissError, claim, busy, lastAdded } = useOrder();
  const { associate, can } = useAuth();
  const associateId = associate?.id ?? null;

  const [params, setParams] = useSearchParams();
  const openSku = params.get('sku');

  // The card of the product that was just added shows a check for a moment.
  const [flash, setFlash] = useState<number | null>(null);
  useEffect(() => {
    if (!lastAdded) return;
    setFlash(lastAdded.productId);
    const timer = window.setTimeout(() => setFlash(null), 1400);
    return () => window.clearTimeout(timer);
  }, [lastAdded]);
  const [category, setCategory] = useState('All');
  const [allCategories, setAllCategories] = useState(false);
  const gridTop = useRef<HTMLElement>(null);
  const [searchInput, setSearchInput] = useState('');
  const [search, setSearch] = useState('');
  const [queue, setQueue] = useState<QueuedOrder[]>([]);
  const [queueOpen, setQueueOpen] = useState(false);
  const [syncing, setSyncing] = useState(false);

  // After a handback, the client's saved lists (Waiting saves an unsaved one anonymously).
  // Read in an initialiser so StrictMode's re-run of the effect still knows it was a handback.
  const [handback] = useState(() => sessionStorage.getItem(HANDBACK_KEY) !== null);
  const [handed, setHanded] = useState<Wishlist[]>([]);
  const [claimIssue, setClaimIssue] = useState<{ text: string; orderNumber?: string } | null>(null);

  const loadHanded = useCallback(async () => {
    try {
      const lists = await api.unclaimedWishlists();
      const since = Date.now() - HANDBACK_WINDOW_MS;
      setHanded(lists.filter((list) => new Date(list.createdAt).getTime() >= since));
    } catch {
      setHanded([]);
    }
  }, []);

  useEffect(() => {
    if (!handback) return;
    sessionStorage.removeItem(HANDBACK_KEY);
    void loadHanded();
  }, [handback, loadHanded]);

  const claimAsWalkIn = async (list: Wishlist) => {
    setClaimIssue(null);
    const outcome = await claim(list.id, null);
    if (outcome.kind === 'claimed') {
      navigate('/order', { state: { skipped: outcome.skipped } });
      return;
    }
    setClaimIssue({ text: claimProblem(outcome), orderNumber: outcome.kind === 'taken' ? outcome.orderNumber : undefined });
    void loadHanded();
  };


  const { data: products, loading, error } = useAsync(
    () => api.products(category, search),
    `${category}|${search}`,
  );

  const shownPage = pageOf(products ?? [], Number(params.get('page')) || 1);

  // Chips come from the catalogue itself, biggest category first, so imported categories appear on their own.
  const everything = useAsync(() => api.products(), 'all-products');
  const categories = useMemo(() => {
    const counts = new Map<string, number>();
    for (const product of everything.data ?? []) counts.set(product.category, (counts.get(product.category) ?? 0) + 1);
    return ['All', ...[...counts.keys()].sort((a, b) => counts.get(b)! - counts.get(a)! || a.localeCompare(b))];
  }, [everything.data]);

  // Typing should not fire a request per keystroke.
  useEffect(() => {
    const timer = window.setTimeout(() => setSearch(searchInput.trim()), 220);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const refreshQueue = useCallback(async () => {
    try {
      // Wishlists replay too, but this sheet is the order outbox the counter cares about.
      setQueue((await listQueue()).filter((entry): entry is QueuedOrder => entry.kind === 'order'));
    } catch {
      setQueue([]);
    }
  }, []);

  useEffect(() => {
    void refreshQueue();
  }, [refreshQueue]);

  // Replay the outbox as soon as the tablet is back on the showroom network.
  useEffect(() => {
    if (!online) return;

    let cancelled = false;
    setSyncing(true);

    flushQueue(associateId)
      .then(() => refreshQueue())
      .finally(() => {
        if (!cancelled) setSyncing(false);
      });

    return () => {
      cancelled = true;
    };
  }, [online, associateId, refreshQueue]);

  // The page number lives in the address, so closing a fixture sheet returns to the same page.
  const change = (name: string, value: string | null) =>
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        if (value === null) next.delete(name);
        else next.set(name, value);
        return next;
      },
      { replace: true },
    );
  const openSheet = (sku: string) => change('sku', sku);
  const closeSheet = () => change('sku', null);
  const goToPage = (next: number) => {
    change('page', next === 1 ? null : String(next));
    gridTop.current?.scrollIntoView({ block: 'start' });
  };
  const chooseCategory = (entry: string) => {
    setCategory(entry);
    change('page', null);
  };

  const itemCount = order?.summary.itemCount ?? 0;
  const orderTotal = order?.summary.money.total ?? 0;

  const syncNow = async () => {
    setSyncing(true);
    await flushQueue(associateId);
    await refreshQueue();
    setSyncing(false);
  };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader
        search={searchInput}
        onSearch={(term) => {
          setSearchInput(term);
          change('page', null);
        }}
      />

      <main className="mx-auto w-full max-w-[1280px] flex-1 px-6 py-5">
        {!online && (
          <div className="mb-4 flex items-center gap-3 rounded-xl bg-amber-tint px-4 py-3 text-amber-warn">
            <Icon name="wifi_off" className="text-[20px]" />
            <div className="flex-1">
              <div className="text-[14px] font-semibold">
                You're offline. Orders will send when Wi-Fi returns.
              </div>
              <div className="text-[12px] opacity-80">
                {queue.length} order{queue.length === 1 ? '' : 's'} queued locally • Auto-sync enabled
              </div>
            </div>
            <button
              type="button"
              onClick={() => setQueueOpen(true)}
              className="flex h-10 items-center gap-1.5 rounded-lg bg-white/70 px-3 text-[13px] font-semibold"
            >
              <Icon name="sync_saved_locally" className="text-[18px]" />
              View queue ({queue.length})
            </button>
          </div>
        )}

        {cartError && (
          <div className="mb-4">
            <Banner icon="error" onDismiss={dismissError}>
              {cartError}
            </Banner>
          </div>
        )}

        {claimIssue && (
          <div className="mb-4 flex items-center gap-2">
            <div className="flex-1">
              <Banner icon="info" tone="warn" onDismiss={() => setClaimIssue(null)}>
                {claimIssue.text}
              </Banner>
            </div>
            {claimIssue.orderNumber && (
              <button
                type="button"
                // Any status: My orders shows it and offers Resume when it is still editable.
                onClick={() => navigate(`/orders/${encodeURIComponent(claimIssue.orderNumber!)}`)}
                className="h-12 rounded-xl bg-white px-4 text-[14px] font-semibold text-brand shadow-sm"
              >
                Open order {claimIssue.orderNumber}
              </button>
            )}
          </div>
        )}

        {handed.map((list) => (
          <div
            key={list.id}
            className="mb-4 flex items-center gap-3 rounded-2xl bg-brand-tint px-4 py-3 text-on-surface"
            role="status"
          >
            <Icon name="favorite" className="text-[22px] text-brand" filled />
            <div className="flex-1">
              <div className="text-[15px] font-semibold">
                {list.mobile ? `Wishlist saved for ${maskMobile(list.mobile)}` : `From client: ${list.itemCount} items`}
              </div>
              <div className="text-[12px] text-on-surface-variant">
                {list.itemCount} item{list.itemCount === 1 ? '' : 's'} • {relativeTime(list.createdAt)}
              </div>
            </div>
            {list.mobile && (
              <button
                type="button"
                onClick={() => navigate(`/customers?q=${encodeURIComponent(list.mobile!)}&wishlist=${list.id}`)}
                className="h-12 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white"
              >
                Find client
              </button>
            )}
            <button
              type="button"
              disabled={busy}
              onClick={() => void claimAsWalkIn(list)}
              className="h-12 rounded-xl bg-white px-4 text-[14px] font-semibold text-brand shadow-sm disabled:opacity-60"
            >
              Use as walk-in
            </button>
            <button
              type="button"
              onClick={() => setHanded((current) => current.filter((entry) => entry.id !== list.id))}
              aria-label="Dismiss"
              className="flex h-12 w-12 items-center justify-center rounded-xl text-outline"
            >
              <Icon name="close" className="text-[20px]" />
            </button>
          </div>
        ))}

        {can('products.manage') && (
          <button
            type="button"
            onClick={() => navigate('/import')}
            className="mb-3 flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-brand shadow-sm"
          >
            <Icon name="upload_file" className="text-[20px]" />
            Import catalogue
          </button>
        )}

        <section className="pb-4">
          {/* The ten biggest categories, then the rest on request: thirty-odd chips in a row is noise. */}
          <div className={`flex items-center gap-3 py-1 ${allCategories ? 'flex-wrap' : 'no-scrollbar overflow-x-auto'}`}>
            {(allCategories
              ? categories
              : categories.slice(0, 10).concat(categories.slice(10).filter((entry) => entry === category))
            ).map((entry) => (
              <Chip key={entry} active={entry === category} onClick={() => chooseCategory(entry)}>
                {entry}
              </Chip>
            ))}
            {categories.length > 10 && (
              <button
                type="button"
                onClick={() => setAllCategories((open) => !open)}
                aria-expanded={allCategories}
                className="h-[52px] flex-shrink-0 rounded-lg px-4 text-[14px] font-medium text-brand hover:bg-brand-tint"
              >
                {allCategories ? 'Fewer categories' : `${categories.length - 10} more`}
              </button>
            )}
          </div>
        </section>

        {loading && (
          <div role="status" aria-label="Loading catalogue" className="grid grid-cols-2 gap-4 md:grid-cols-3 lg:grid-cols-4">
            {Array.from({ length: 8 }, (_, index) => (
              <div key={index} className="aspect-[4/5] animate-pulse rounded-2xl bg-surface-container-low" />
            ))}
          </div>
        )}
        {error && <Banner icon="error">{error}</Banner>}

        {!loading && !error && products && products.length === 0 && (
          <EmptyState
            icon="search_off"
            title="No fixtures match"
            hint="Try another category or clear the search."
          />
        )}

        {products && products.length > 0 && (
          <section ref={gridTop} className="scroll-mt-24 pb-28">
            <div className="grid grid-cols-2 gap-4 md:grid-cols-3 lg:grid-cols-4">
              {shownPage.items.map((product) => (
                <ProductCard
                  key={product.id}
                  product={product}
                  onOpen={() => openSheet(product.sku)}
                  onAdd={() => openSheet(product.sku)}
                  added={flash === product.id}
                />
              ))}
            </div>
            <Pagination page={shownPage.page} total={products.length} onPage={goToPage} />
          </section>
        )}
      </main>

      <aside className="fixed right-6 bottom-6 z-40 flex flex-col items-end gap-2">
        {queue.length > 0 && (
          <button
            type="button"
            onClick={() => setQueueOpen(true)}
            className="flex h-11 items-center gap-2 rounded-full bg-amber-warn px-4 text-white shadow-lg"
          >
            <Icon name="schedule" className="text-[18px]" />
            <span className="text-[13px] font-semibold">{queue.length} Queued</span>
          </button>
        )}

        <button
          key={lastAdded?.n ?? 'order'}
          type="button"
          onClick={() => navigate('/order')}
          className={`flex h-16 items-center gap-4 rounded-xl bg-brand px-5 text-white ${lastAdded && Date.now() - lastAdded.n < 1500 ? 'animate-bump' : ''} shadow-[0_12px_28px_rgba(15,107,58,0.32)] transition-all hover:bg-brand-dark active:scale-[0.98]`}
        >
          <div className="flex h-10 w-10 flex-shrink-0 items-center justify-center rounded-xl bg-white/10">
            <Icon name="shopping_bag" className="text-[22px]" />
          </div>
          <div className="flex flex-col text-left">
            <span className="text-[16px] leading-tight font-semibold">View order</span>
            <span className="tnum text-[12px] font-medium text-brand-ink">
              {itemCount} item{itemCount === 1 ? '' : 's'} • {formatMoneyShort(orderTotal)}
            </span>
          </div>
          <Icon name="arrow_forward" className="ml-1 text-[20px] text-brand-ink" />
        </button>
      </aside>

      {openSku && <ProductSheet sku={openSku} onClose={closeSheet} />}

      {queueOpen && (
        <Overlay onClose={() => setQueueOpen(false)}>
          <div className="animate-sheet-up w-full max-w-[720px] rounded-t-[24px] bg-white p-6 shadow-[0_-8px_32px_rgba(0,0,0,0.12)]">
            <div className="mb-4 flex items-start justify-between">
              <div>
                <h2 className="font-serif text-[22px] text-on-surface">Offline order queue</h2>
                <p className="text-[13px] text-outline">
                  {queue.length === 0
                    ? 'Nothing waiting. Dispatches replay automatically when the network returns.'
                    : 'Will automatically sync once connected to Wi-Fi.'}
                </p>
              </div>
              <div className="flex items-center gap-2">
                <button
                  type="button"
                  onClick={() => void syncNow()}
                  disabled={!online || syncing || queue.length === 0}
                  className="flex h-11 items-center gap-1.5 rounded-xl bg-brand px-4 text-[13px] font-semibold text-white disabled:opacity-50"
                >
                  <Icon name="sync" className={`text-[18px] ${syncing ? 'animate-spin' : ''}`} />
                  Sync now
                </button>
                <button
                  type="button"
                  onClick={() => setQueueOpen(false)}
                  aria-label="Close queue"
                  className="flex h-11 w-11 items-center justify-center rounded-xl bg-surface-container-low text-on-surface-variant"
                >
                  <Icon name="close" className="text-[20px]" />
                </button>
              </div>
            </div>

            {queue.length === 0 ? (
              <EmptyState icon="cloud_done" title="Queue is empty" />
            ) : (
              <ul className="max-h-[46vh] space-y-2 overflow-y-auto">
                {queue.map((entry, index) => (
                  <li
                    key={entry.orderNumber}
                    className="flex items-center gap-3 rounded-2xl bg-surface-container-low p-3"
                  >
                    <span className="tnum w-6 text-[13px] font-semibold text-outline">
                      {String(index + 1).padStart(2, '0')}
                    </span>
                    <div className="min-w-0 flex-1">
                      <div className="flex items-center gap-2">
                        <span className="font-semibold text-on-surface">{entry.orderNumber}</span>
                        <span className="truncate text-[13px] text-on-surface-variant">{entry.customerName}</span>
                      </div>
                      <div className="mt-0.5 flex items-center gap-2 text-[12px] text-outline">
                        <Icon name="wifi_off" className="text-[14px]" />
                        <span>
                          Waiting for connection • Queued {relativeTime(entry.queuedAt)}
                        </span>
                      </div>
                    </div>
                    <span className="tnum text-[14px] font-semibold text-on-surface">{formatMoney(entry.total)}</span>
                    <button
                      type="button"
                      onClick={() => void removeQueued(entry.key).then(refreshQueue)}
                      className="rounded-lg px-2 py-1 text-[12px] font-medium text-error hover:bg-error-container/60"
                    >
                      Remove
                    </button>
                  </li>
                ))}
              </ul>
            )}

            <div className="mt-4 flex items-center justify-between border-t border-surface-container pt-4">
              <span className="flex items-center gap-1.5 text-[12px] text-outline">
                <Icon name="verified" className="text-[16px]" />
                Ready for dispatch when the terminal reconnects
              </span>
              <button
                type="button"
                onClick={() => exportReceipts(queue)}
                disabled={queue.length === 0}
                className="flex h-11 items-center gap-1.5 rounded-xl bg-surface-container px-4 text-[13px] font-medium text-on-surface disabled:opacity-50"
              >
                <Icon name="receipt_long" className="text-[18px] text-outline" />
                Export offline receipts
              </button>
            </div>
          </div>
        </Overlay>
      )}
    </div>
  );
}

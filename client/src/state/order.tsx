import { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { api, ApiError, errorMessage } from '../api';
import { ACTIVE_ORDER_KEY } from '../hooks';
import { enqueue } from '../offline';
import { randomId } from '../paths';
import { useAuth } from './auth';
import type {
  CartLineInput,
  Fulfillment,
  OrderDetail,
  OptionChoice,
  OrderLine,
  OrderStatus,
  ProductDetail,
} from '../types';

const EDITABLE: OrderStatus[] = ['Draft', 'Held', 'Quote'];

/** How a wishlist claim ended, in terms a screen can word itself (never raw API text). */
export type ClaimOutcome =
  | { kind: 'claimed'; skipped: number }
  | { kind: 'taken'; orderNumber: string }
  | { kind: 'expired' }
  | { kind: 'failed' };

/** Banner copy for a claim that did not produce an order. */
export function claimProblem(outcome: Exclude<ClaimOutcome, { kind: 'claimed' }>): string {
  if (outcome.kind === 'taken') return `This wishlist was already claimed as order ${outcome.orderNumber}.`;
  if (outcome.kind === 'expired') return 'This wishlist has expired.';
  return 'Could not claim this wishlist. Check the connection and try again.';
}

/** Option name to chosen value. */
export type LineOptions = Record<string, string>;

export function choiceMap(options: OptionChoice[]): LineOptions {
  return Object.fromEntries(options.map((option) => [option.name, option.value]));
}

/** Stable across saves: the server merges identical product+option combinations. */
export function lineKey(line: Pick<OrderLine, 'productId' | 'options' | 'fuelDeliveryId'>): string {
  return [line.productId, line.fuelDeliveryId ?? '', ...line.options.map((option) => `${option.name}=${option.value}`)].join('|');
}

function toInput(line: OrderLine, quantity = line.quantity): CartLineInput {
  return { productId: line.productId, quantity, options: choiceMap(line.options), fuelDeliveryId: line.fuelDeliveryId };
}

interface OrderValue {
  order: OrderDetail | null;
  busy: boolean;
  error: string | null;
  /** Only the id is read, so a catalogue tile can quick-add without a detail fetch. */
  addLine: (product: Pick<ProductDetail, 'id'>, options: LineOptions, quantity?: number, fuelDeliveryId?: number) => Promise<boolean>;
  /** The product that last went into the order, and when (ms); screens use it to acknowledge the add. */
  lastAdded: { productId: number; n: number } | null;
  changeQuantity: (key: string, quantity: number) => Promise<void>;
  removeLine: (key: string) => Promise<void>;
  attachCustomer: (customerId: number | null) => Promise<void>;
  /** Attaches a client, starting an empty draft if the tablet has no active order. */
  startForCustomer: (customerId: number, cardUid?: string) => Promise<void>;
  setFulfillment: (fulfillment: Fulfillment) => Promise<void>;
  /** Applies a coupon code (null removes it); false when the code was refused, with the reason in <code>error</code>. */
  setCoupon: (code: string | null) => Promise<boolean>;
  send: () => Promise<OrderDetail | null>;
  /** False when the server refused; the reason is on `error`. */
  hold: () => Promise<boolean>;
  /** False when the server refused; the reason is on `error`. */
  saveQuote: () => Promise<boolean>;
  cancel: () => Promise<void>;
  duplicate: () => Promise<OrderDetail | null>;
  load: (number: string) => Promise<void>;
  adopt: (order: OrderDetail) => void;
  /** Turns a client's wishlist into a new draft on this tablet, priced now by the server. */
  claim: (wishlistId: number, customerId: number | null) => Promise<ClaimOutcome>;
  reset: () => void;
  dismissError: () => void;
}

const OrderContext = createContext<OrderValue | null>(null);

export function OrderProvider({ children }: { children: ReactNode }) {
  const { associate, mode, loading: authLoading } = useAuth();
  const [order, setOrder] = useState<OrderDetail | null>(null);
  const [busy, setBusy] = useState(false);
  const [lastAdded, setLastAdded] = useState<{ productId: number; n: number } | null>(null);
  const [error, setError] = useState<string | null>(null);

  const remember = useCallback((number: string | null) => {
    if (number) localStorage.setItem(ACTIVE_ORDER_KEY, number);
    else localStorage.removeItem(ACTIVE_ORDER_KEY);
  }, []);

  const adopt = useCallback(
    (next: OrderDetail) => {
      setOrder(next);
      remember(next.summary.number);
    },
    [remember],
  );

  const reset = useCallback(() => {
    setOrder(null);
    remember(null);
    setError(null);
  }, [remember]);

  // A different person at the tablet (sign-out, idle lock, handback to another associate,
  // client mode) must not inherit the cart. The first resolved session is only recorded,
  // so a reload keeps the order restored below.
  const holder = `${associate?.id ?? ''}|${mode}`;
  const lastHolder = useRef<string | null>(null);
  useEffect(() => {
    if (authLoading) return;
    if (lastHolder.current !== null && lastHolder.current !== holder) reset();
    lastHolder.current = holder;
  }, [authLoading, holder, reset]);

  // Restore the order the tablet was on before a reload.
  useEffect(() => {
    const stored = localStorage.getItem(ACTIVE_ORDER_KEY);
    if (!stored) return;

    let cancelled = false;

    api
      .order(stored)
      .then((loaded) => {
        if (cancelled) return;
        if (EDITABLE.includes(loaded.summary.status)) setOrder(loaded);
        else localStorage.removeItem(ACTIVE_ORDER_KEY);
      })
      .catch(() => {
        if (!cancelled) localStorage.removeItem(ACTIVE_ORDER_KEY);
      });

    return () => {
      cancelled = true;
    };
  }, []);

  const run = async (action: () => Promise<void>): Promise<boolean> => {
    setBusy(true);
    setError(null);
    try {
      await action();
      return true;
    } catch (caught) {
      setError(errorMessage(caught));
      return false;
    } finally {
      setBusy(false);
    }
  };

  /** Rewrites the whole cart, which is the only mutation the API needs. */
  const replaceLines = async (lines: CartLineInput[], fulfillment?: Fulfillment) => {
    if (!order) return;

    const updated = await api.updateCart(order.summary.number, {
      customerId: order.summary.customer.id,
      fulfillment: fulfillment ?? order.summary.fulfillment,
      lines,
      couponCode: order.couponCode,
    });

    adopt(updated);
  };

  const addLine = async (product: Pick<ProductDetail, 'id'>, options: LineOptions, quantity = 1, fuelDeliveryId?: number) => {
    const ok = await run(async () => {
      const line: CartLineInput = { productId: product.id, quantity, options, fuelDeliveryId };

      if (!order) {
        const created = await api.createOrder({ clientRef: randomId(), lines: [line] });
        adopt(created);
        return;
      }

      await replaceLines([...order.lines.map((existing) => toInput(existing)), line]);
    });
    if (ok) setLastAdded({ productId: product.id, n: Date.now() });
    return ok;
  };

  const changeQuantity = async (key: string, quantity: number) => {
    if (!order) return;

    if (quantity < 1) {
      await removeLine(key);
      return;
    }

    await run(async () => {
      const lines = order.lines.map((line) => toInput(line, lineKey(line) === key ? quantity : line.quantity));
      await replaceLines(lines);
    });
  };

  const removeLine = async (key: string) => {
    if (!order) return;

    await run(async () => {
      // An emptied cart stays a draft rather than being cancelled, so the associate can
      // keep adding fixtures without the tablet losing its place.
      const lines = order.lines.filter((line) => lineKey(line) !== key).map((line) => toInput(line));
      await replaceLines(lines);
    });
  };

  const attachCustomer = async (customerId: number | null) => {
    await run(async () => {
      if (!order) return;
      const updated = await api.updateCart(order.summary.number, {
        customerId,
        fulfillment: order.summary.fulfillment,
        lines: order.lines.map((line) => toInput(line)),
        couponCode: order.couponCode,
      });
      adopt(updated);
    });
  };

  const startForCustomer = async (customerId: number, cardUid?: string) => {
    await run(async () => {
      if (!order) {
        const created = await api.createOrder({ clientRef: randomId(), customerId, lines: [], cardUid });
        adopt(created);
        return;
      }

      const updated = await api.updateCart(order.summary.number, {
        customerId,
        fulfillment: order.summary.fulfillment,
        lines: order.lines.map((line) => toInput(line)),
        couponCode: order.couponCode,
        cardUid,
      });

      adopt(updated);
    });
  };

  const setFulfillment = async (fulfillment: Fulfillment) => {
    await run(async () => {
      if (!order) return;
      const updated = await api.updateCart(order.summary.number, {
        customerId: order.summary.customer.id,
        fulfillment,
        lines: order.lines.map((line) => toInput(line)),
        couponCode: order.couponCode,
      });
      adopt(updated);
    });
  };

  const setCoupon = (code: string | null) =>
    run(async () => {
      if (!order) return;
      const updated = await api.updateCart(order.summary.number, {
        customerId: order.summary.customer.id,
        fulfillment: order.summary.fulfillment,
        lines: order.lines.map((line) => toInput(line)),
        couponCode: code,
      });
      adopt(updated);
    });

  const send = async (): Promise<OrderDetail | null> => {
    if (!order) return null;

    setBusy(true);
    setError(null);

    try {
      const sent = await api.sendOrder(order.summary.number);

      // The ticket belongs to the cashier now. Clearing the tablet stops the sent cart
      // from lingering on the badge and keeps the next fixture added out of a closed order.
      reset();

      return sent;
    } catch (caught) {
      // A 4xx is the server refusing the order: replaying will not help, so surface it.
      if (caught instanceof ApiError && caught.status >= 400 && caught.status < 500) {
        setError(caught.message);
        return null;
      }

      // Otherwise the network or server is down. Park the dispatch for replay.
      try {
        await enqueue({
          kind: 'order',
          key: order.summary.number,
          associateId: associate?.id ?? null,
          orderNumber: order.summary.number,
          customerName: order.summary.customer.name,
          total: order.summary.money.total,
          itemCount: order.summary.itemCount,
          queuedAt: new Date().toISOString(),
        });
      } catch {
        // IndexedDB unavailable (private mode); the error below still explains the state.
      }

      setError('Connection lost. This order is queued and will send when the network returns.');
      return null;
    } finally {
      setBusy(false);
    }
  };

  const hold = () =>
    run(async () => {
      if (!order) return;
      adopt(await api.holdOrder(order.summary.number));
    });

  const claim = async (wishlistId: number, customerId: number | null): Promise<ClaimOutcome> => {
    setBusy(true);
    try {
      const result = await api.claimWishlist(wishlistId, customerId);
      adopt(result.order);
      return { kind: 'claimed', skipped: result.skipped.length };
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 409) {
        // The server sends the order number for a list already claimed; none means it expired.
        const orderNumber = (caught.payload as { orderNumber?: string | null } | null)?.orderNumber;
        return orderNumber ? { kind: 'taken', orderNumber } : { kind: 'expired' };
      }
      if (caught instanceof ApiError && caught.status === 404) return { kind: 'expired' };
      return { kind: 'failed' };
    } finally {
      setBusy(false);
    }
  };

  const saveQuote = () =>
    run(async () => {
      if (!order) return;
      adopt(await api.quoteOrder(order.summary.number));
    });

  const cancel = async () => {
    await run(async () => {
      if (!order) return;
      await api.cancelOrder(order.summary.number);
      reset();
    });
  };

  const duplicate = async (): Promise<OrderDetail | null> => {
    if (!order) return null;
    let copy: OrderDetail | null = null;

    await run(async () => {
      if (!order) return;
      copy = await api.duplicateOrder(order.summary.number);
      adopt(copy);
    });

    return copy;
  };

  const load = async (number: string) => {
    await run(async () => adopt(await api.order(number)));
  };

  const dismissError = useCallback(() => setError(null), []);

  const value: OrderValue = {
    order,
    busy,
    error,
    addLine,
    lastAdded,
    changeQuantity,
    removeLine,
    attachCustomer,
    startForCustomer,
    setFulfillment,
    setCoupon,
    send,
    hold,
    saveQuote,
    cancel,
    duplicate,
    load,
    adopt,
    claim,
    reset,
    dismissError,
  };

  return <OrderContext.Provider value={value}>{children}</OrderContext.Provider>;
}

export function useOrder(): OrderValue {
  const value = useContext(OrderContext);
  if (!value) throw new Error('useOrder must be used inside OrderProvider');
  return value;
}

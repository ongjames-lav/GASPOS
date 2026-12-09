/**
 * The one place that knows the app may live under a sub-path (IIS virtual directory).
 * Callers pass 'api/x' or 'img/y' (a leading slash is optional) and get a based URL back.
 */
export const BASE = import.meta.env.BASE_URL;

const DEVICE_KEY = 'ilaw.atbp.device-id';

function withBase(path: string): string {
  return BASE.replace(/\/$/, '') + '/' + path.replace(/^\//, '');
}

/**
 * Where the API lives, read from config.js (an editable file next to index.html, so the address can
 * change on the server without a rebuild). Empty = same origin as the page (dev proxy, single site).
 * `apiPort` reuses the page's own host, which keeps the session cookie same-site when the web app
 * and the API are separate IIS sites on one machine.
 */
interface IlawConfig {
  apiBase?: string;
  apiPort?: number;
}

function apiBase(): string {
  const config = (window as unknown as { ILAW_CONFIG?: IlawConfig }).ILAW_CONFIG ?? {};
  if (config.apiBase) return config.apiBase.replace(/\/$/, '');
  if (config.apiPort) return `${location.protocol}//${location.hostname}:${config.apiPort}`;
  return '';
}

export function apiUrl(path: string): string {
  const base = apiBase();
  return base ? `${base}/${path.replace(/^\//, '')}` : withBase(path);
}

/** Server image URLs are root-relative ('/img/...') or uploaded to the API ('api/product-images/...'); absolute, protocol-relative or empty ones pass through. */
export function assetUrl(path: string): string {
  if (path.startsWith('api/')) return apiUrl(path);
  return !path || /^([a-z][a-z0-9+.-]*:|\/\/)/i.test(path) ? path : withBase(path);
}

/** An uploaded logo lives on the API ('api/settings/logo?v=…'); an older setting may still name a web image. */
export function logoSrc(path: string): string {
  return path.startsWith('api/') ? apiUrl(path) : assetUrl(path);
}

export function deviceId(): string {
  try {
    let id = localStorage.getItem(DEVICE_KEY);
    if (!id) {
      id = randomId();
      localStorage.setItem(DEVICE_KEY, id);
    }
    return id;
  } catch {
    // Blocked storage: a per-load id still lets the server count lockouts for this session.
    return (fallbackId ??= randomId());
  }
}

let fallbackId: string | undefined;

/**
 * crypto.randomUUID() only exists in a secure context (HTTPS or localhost) — a tablet opening
 * this app over plain http://<lan-ip> doesn't have one, and every caller of this app's
 * client-generated ids (device id, order/payment/wishlist clientRef) needs one anyway.
 */
export function randomId(): string {
  if (typeof crypto?.randomUUID === 'function') return crypto.randomUUID();
  if (typeof crypto?.getRandomValues === 'function') {
    const bytes = crypto.getRandomValues(new Uint8Array(16));
    bytes[6] = (bytes[6] & 0x0f) | 0x40;
    bytes[8] = (bytes[8] & 0x3f) | 0x80;
    const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, '0'));
    return `${hex.slice(0, 4).join('')}-${hex.slice(4, 6).join('')}-${hex.slice(6, 8).join('')}-${hex.slice(8, 10).join('')}-${hex.slice(10, 16).join('')}`;
  }
  return `${Date.now().toString(16)}-${Math.random().toString(16).slice(2)}`;
}

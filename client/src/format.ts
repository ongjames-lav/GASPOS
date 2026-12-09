let symbol = '';
/** The business's time zone (Maintenance -> Business profile); times show on its clock, not the computer's. */
let zone = 'Asia/Manila';

export function setBusinessZone(id: string) {
  try {
    new Intl.DateTimeFormat('en', { timeZone: id });
    zone = id;
  } catch {
    // An unknown zone keeps the previous one.
  }
}
let withDecimals = new Intl.NumberFormat('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
let withPriceDecimals = new Intl.NumberFormat('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 3 });
let withoutDecimals = new Intl.NumberFormat('en-US', { minimumFractionDigits: 0, maximumFractionDigits: 0 });

/**
 * Set once from business settings. The symbol is written by hand rather than via Intl's currency
 * style so it is exactly what the business typed (₱, $, RM...), never a code like "PHP".
 */
export function setMoneyFormat(currencySymbol: string, locale: string) {
  symbol = currencySymbol;
  try {
    withDecimals = new Intl.NumberFormat(locale, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    withPriceDecimals = new Intl.NumberFormat(locale, { minimumFractionDigits: 2, maximumFractionDigits: 3 });
    withoutDecimals = new Intl.NumberFormat(locale, { minimumFractionDigits: 0, maximumFractionDigits: 0 });
  } catch {
    // An unknown locale keeps the previous formatter.
  }
}

/** 33,750.00 with the business's symbol — summaries, breakdowns and receipts. */
export const formatMoney = (value: number): string => `${symbol}${withDecimals.format(value)}`;

export const formatUnitPrice = (value: number): string => `${symbol}${withPriceDecimals.format(value)}`;

/** 12,400 with the symbol — product tiles, where trailing zeros are noise. */
export const formatMoneyShort = (value: number): string => `${symbol}${withoutDecimals.format(value)}`;

export function relativeTime(iso: string): string {
  const then = new Date(iso).getTime();
  const minutes = Math.round((Date.now() - then) / 60_000);

  if (minutes < 1) return 'just now';
  if (minutes < 60) return `${minutes} min${minutes === 1 ? '' : 's'} ago`;

  const hours = Math.round(minutes / 60);
  if (hours < 24) return `${hours} hr${hours === 1 ? '' : 's'} ago`;

  const days = Math.round(hours / 24);
  if (days < 30) return `${days} day${days === 1 ? '' : 's'} ago`;

  return dateOnly(iso);
}

/** 22 Oct 2026 */
export const dateOnly = (iso: string): string =>
  new Date(iso).toLocaleDateString('en-PH', { day: '2-digit', month: 'short', year: 'numeric', timeZone: zone });

/** 9 Dec 2026, 9:33 AM on the business's clock; for lists that show a full timestamp. */
export const dateTime = (iso: string): string =>
  new Date(iso).toLocaleString('en-PH', { day: 'numeric', month: 'short', year: 'numeric', hour: 'numeric', minute: '2-digit', hour12: true, timeZone: zone });

/** Today, 14:38 */
export const dayAndTime = (iso: string): string => {
  const date = new Date(iso);
  const time = date.toLocaleTimeString('en-PH', { hour: '2-digit', minute: '2-digit', hour12: false, timeZone: zone });

  return `${isToday(date) ? 'Today' : dateOnly(iso)}, ${time}`;
};

/** 2:38 PM, or "Oct 26, 2:38 PM" when it was not today. */
export const clockTime = (iso: string): string => {
  const date = new Date(iso);
  const time = date.toLocaleTimeString('en-PH', { hour: 'numeric', minute: '2-digit', hour12: true, timeZone: zone }).toUpperCase();

  return isToday(date) ? time : `${date.toLocaleDateString('en-PH', { month: 'short', day: 'numeric', timeZone: zone })}, ${time}`;
};

function isToday(date: Date): boolean {
  // en-CA writes the day as 2026-12-09, in the business's zone for both sides.
  const day = (d: Date) => d.toLocaleDateString('en-CA', { timeZone: zone });

  return day(date) === day(new Date());
}

/** Human label for a status or channel token, e.g. SentToCashier -> "Sent to cashier". */
export function humanise(token: string): string {
  const spaced = token.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/_/g, ' ');
  return spaced.charAt(0).toUpperCase() + spaced.slice(1).toLowerCase();
}

/** Canonical Philippine mobile (09XXXXXXXXX), or null. Mirrors the API's Mobile.Normalise. */
export function normaliseMobile(raw: string): string | null {
  let digits = raw.replace(/[\s()-]/g, '');
  if (digits.startsWith('+63')) digits = '0' + digits.slice(3);
  else if (digits.startsWith('63')) digits = '0' + digits.slice(2);
  return /^09\d{9}$/.test(digits) ? digits : null;
}

/** 0917•••4567 — enough for an associate to recognise a number without showing all of it. */
export function maskMobile(mobile: string): string {
  const digits = normaliseMobile(mobile) ?? mobile;
  return digits.length < 8 ? digits : `${digits.slice(0, 4)}•••${digits.slice(-4)}`;
}

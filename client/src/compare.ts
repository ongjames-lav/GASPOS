/**
 * Compare selection, held in sessionStorage rather than the URL so that pressing
 * Compare on a second fixture appends to the set instead of replacing it.
 * Capped at three columns: past that the sheet stops being readable on a tablet.
 */
const KEY = 'ilaw.compare';
const MAX = 3;

export function readCompareSkus(): string[] {
  try {
    const raw = sessionStorage.getItem(KEY);
    if (!raw) return [];

    const parsed: unknown = JSON.parse(raw);

    return Array.isArray(parsed) ? parsed.filter((value): value is string => typeof value === 'string') : [];
  } catch {
    return [];
  }
}

/** Adds the SKU, or drops it when it is already lined up. Returns the new set. */
export function toggleCompareSku(sku: string): string[] {
  const current = readCompareSkus();
  const next = current.includes(sku) ? current.filter((value) => value !== sku) : [...current, sku].slice(-MAX);

  writeCompareSkus(next);

  return next;
}

export function clearCompareSkus(): void {
  writeCompareSkus([]);
}

function writeCompareSkus(skus: string[]): void {
  try {
    sessionStorage.setItem(KEY, JSON.stringify(skus));
  } catch {
    // Private mode or a full quota: the sheet still works for the current fixture.
  }
}

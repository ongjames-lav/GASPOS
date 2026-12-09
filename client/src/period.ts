/** The date range last chosen in the reports, kept until the tab is closed so changing report or page does not reset it. */
const KEY = 'pos.report-period';

export interface Period {
  from: string;
  to: string;
}

export function savedPeriod(): Period | null {
  try {
    const stored = JSON.parse(sessionStorage.getItem(KEY) ?? 'null') as Period | null;
    return stored && typeof stored.from === 'string' && typeof stored.to === 'string' ? stored : null;
  } catch {
    return null;
  }
}

export function savePeriod(from: string, to: string) {
  try {
    sessionStorage.setItem(KEY, JSON.stringify({ from, to }));
  } catch {
    // The range then lasts until the page changes.
  }
}

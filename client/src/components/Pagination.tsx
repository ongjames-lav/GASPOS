import { Icon } from './ui';

/** Fixtures per page: four columns by three rows fills a landscape tablet without scrolling forever. */
export const PAGE_SIZE = 12;

/** The page asked for, kept inside the real range, and the items on it. */
export function pageOf<T>(items: T[], requested: number): { page: number; items: T[] } {
  const last = Math.max(1, Math.ceil(items.length / PAGE_SIZE));
  const page = Math.min(Math.max(1, requested), last);
  return { page, items: items.slice((page - 1) * PAGE_SIZE, page * PAGE_SIZE) };
}

/** 1 … 4 5 [6] 7 8 … 51: the ends, the current page and its neighbours. */
function numbers(page: number, last: number): (number | '…')[] {
  const wanted = new Set([1, last, page - 1, page, page + 1]);
  const shown = [...wanted].filter((n) => n >= 1 && n <= last).sort((a, b) => a - b);
  return shown.flatMap((n, i) => (i > 0 && n - shown[i - 1] > 1 ? ['…' as const, n] : [n]));
}

const base = 'flex h-12 min-w-12 items-center justify-center rounded-xl px-3 text-[14px] transition-colors';

export function Pagination({
  page,
  total,
  onPage,
  size = PAGE_SIZE,
}: {
  page: number;
  total: number;
  onPage: (page: number) => void;
  size?: number;
}) {
  const last = Math.ceil(total / size);
  if (last <= 1) return null;

  return (
    <nav aria-label="Pages" className="flex items-center justify-between gap-4 pt-6">
      <p className="tnum text-[13px] text-on-surface-variant">
        {(page - 1) * size + 1}–{Math.min(total, page * size)} of {total}
      </p>

      <div className="flex items-center gap-1">
        <button
          type="button"
          onClick={() => onPage(page - 1)}
          disabled={page <= 1}
          aria-label="Previous page"
          className={`${base} text-on-surface hover:bg-surface-container disabled:opacity-30 disabled:hover:bg-transparent`}
        >
          <Icon name="chevron_left" className="text-[22px]" />
        </button>

        {numbers(page, last).map((entry, index) =>
          entry === '…' ? (
            <span key={`gap-${index}`} className="flex h-12 w-8 items-center justify-center text-on-surface-variant">
              …
            </span>
          ) : (
            <button
              key={entry}
              type="button"
              onClick={() => onPage(entry)}
              aria-label={`Page ${entry}`}
              aria-current={entry === page ? 'page' : undefined}
              className={`${base} tnum ${
                entry === page ? 'bg-brand font-semibold text-white' : 'text-on-surface hover:bg-surface-container'
              }`}
            >
              {entry}
            </button>
          ),
        )}

        <button
          type="button"
          onClick={() => onPage(page + 1)}
          disabled={page >= last}
          aria-label="Next page"
          className={`${base} text-on-surface hover:bg-surface-container disabled:opacity-30 disabled:hover:bg-transparent`}
        >
          <Icon name="chevron_right" className="text-[22px]" />
        </button>
      </div>
    </nav>
  );
}

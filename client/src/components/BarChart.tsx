import { useState } from 'react';

export interface Bar {
  label: string;
  value: number;
  /** A second line for the tooltip ("12 receipts"). */
  note?: string;
}

/**
 * One series of bars in the brand colour: horizontal for named things (people, branches, products), columns for an
 * ordered axis (hours, days). Bars stay thin with a rounded data end; hovering one shows its figures.
 * The table under each chart carries every number, so the chart labels only the biggest value.
 */
export function BarChart({ bars, format, columns = false, title }: { bars: Bar[]; format: (value: number) => string; columns?: boolean; title: string }) {
  const [hover, setHover] = useState<number | null>(null);
  const max = Math.max(0, ...bars.map((b) => b.value));
  const share = (value: number) => (max <= 0 ? 0 : Math.max(0, value) / max);
  const top = bars.findIndex((b) => b.value === max && max > 0);
  if (bars.length < 2 || max <= 0) return null;

  const tip = (i: number) =>
    hover === i && (
      <span className="pointer-events-none absolute z-10 whitespace-nowrap rounded-lg bg-on-surface px-2 py-1 text-[12px] text-white shadow-lg">
        <span className="font-semibold">{bars[i].label}</span> · <span className="tnum">{format(bars[i].value)}</span>
        {bars[i].note && <span className="text-white/70"> · {bars[i].note}</span>}
      </span>
    );

  return (
    <figure className="rounded-[18px] bg-white p-4 shadow-tile print:break-inside-avoid print:shadow-none" aria-label={title}>
      <figcaption className="mb-3 text-[14px] font-semibold text-on-surface">{title}</figcaption>
      {columns ? (
        <div className="flex h-44 items-end gap-[2px] border-b border-outline-variant/40">
          {bars.map((b, i) => (
            <div
              key={`${i}:${b.label}`}
              className="relative flex h-full min-w-0 flex-1 flex-col items-center justify-end"
              onMouseEnter={() => setHover(i)}
              onMouseLeave={() => setHover(null)}
            >
              {i === top && <span className="tnum mb-1 text-[11px] text-on-surface-variant">{format(b.value)}</span>}
              <div
                className={`w-full max-w-[24px] rounded-t-[4px] ${hover === i ? 'bg-brand' : 'bg-brand/80'}`}
                style={{ height: `${share(b.value) * 100}%`, minHeight: b.value > 0 ? 2 : 0 }}
              />
              <span className="absolute -bottom-5 left-1/2 hidden -translate-x-1/2 whitespace-nowrap text-[10px] text-outline sm:block">
                {bars.length > 12 && i % 2 === 1 ? '' : b.label}
              </span>
              <span className="absolute bottom-full mb-6">{tip(i)}</span>
            </div>
          ))}
        </div>
      ) : (
        <div className="flex flex-col gap-[6px]">
          {bars.map((b, i) => (
            <div
              key={`${i}:${b.label}`}
              className="relative grid grid-cols-[minmax(0,180px)_1fr] items-center gap-3"
              onMouseEnter={() => setHover(i)}
              onMouseLeave={() => setHover(null)}
            >
              <span className="truncate text-[13px] text-on-surface-variant">{b.label}</span>
              <div className="flex items-center gap-2">
                <div
                  className={`h-4 rounded-r-[4px] ${hover === i ? 'bg-brand' : 'bg-brand/80'}`}
                  style={{ width: `${share(b.value) * 85}%`, minWidth: b.value > 0 ? 2 : 0 }}
                />
                <span className="tnum whitespace-nowrap text-[12px] text-on-surface-variant">{format(b.value)}</span>
              </div>
              <span className="absolute left-[190px] top-full mt-1">{tip(i)}</span>
            </div>
          ))}
        </div>
      )}
      {columns && <div className="h-5" />}
    </figure>
  );
}

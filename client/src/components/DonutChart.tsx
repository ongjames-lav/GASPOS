export interface Slice {
  label: string;
  value: number;
}

/** Colours that stay apart from each other and keep 3:1 against white; the first is the brand's own. */
const PALETTE = ['var(--color-brand)', '#a46c00', '#2c5f95', '#a3402b', '#6a4a8a', '#1f7070', '#55626f'];
const MAX_SLICES = 6;
const R = 15.9155; // circumference 100, so a slice's length is its percentage

/** Folds everything past the biggest few into "Other" so the ring stays readable. */
function shape(slices: Slice[]): Slice[] {
  const sorted = slices.filter((s) => s.value > 0).sort((a, b) => b.value - a.value);
  if (sorted.length <= MAX_SLICES) return sorted;
  const rest = sorted.slice(MAX_SLICES - 1).reduce((sum, s) => sum + s.value, 0);
  return [...sorted.slice(0, MAX_SLICES - 1), { label: 'Other', value: rest }];
}

/** A share of a whole as a ring with a legend that carries every figure; the ring only shows proportion. */
export function DonutChart({ title, slices, format, center }: { title: string; slices: Slice[]; format: (value: number) => string; center?: string }) {
  const parts = shape(slices);
  const total = parts.reduce((sum, s) => sum + s.value, 0);
  if (parts.length < 2 || total <= 0) return null;
  let offset = 0;

  return (
    <figure className="panel p-4 print:break-inside-avoid print:shadow-none" aria-label={title}>
      <figcaption className="mb-3 text-[14px] font-semibold text-on-surface">{title}</figcaption>
      <div className="flex flex-wrap items-center gap-5">
        <svg viewBox="0 0 42 42" className="h-36 w-36 shrink-0 -rotate-90" role="img" aria-hidden>
          <circle cx="21" cy="21" r={R} fill="none" stroke="var(--color-surface-container)" strokeWidth="6" />
          {parts.map((s, i) => {
            const length = (s.value / total) * 100;
            const circle = (
              <circle key={s.label} cx="21" cy="21" r={R} fill="none" stroke={PALETTE[i]} strokeWidth="6"
                strokeDasharray={`${Math.max(length - 0.6, 0.1)} ${100 - Math.max(length - 0.6, 0.1)}`} strokeDashoffset={-offset} />
            );
            offset += length;
            return circle;
          })}
        </svg>
        <ul className="min-w-0 flex-1 basis-48 space-y-2 text-[14px]">
          {parts.map((s, i) => (
            <li key={s.label} className="flex items-center gap-2">
              <span aria-hidden className="h-3 w-3 shrink-0 rounded-sm" style={{ backgroundColor: PALETTE[i] }} />
              <span className="min-w-0 flex-1 truncate text-on-surface">{s.label}</span>
              <span className="tnum text-on-surface-variant">{format(s.value)}</span>
              <span className="tnum w-12 text-right font-semibold text-on-surface">{Math.round((s.value / total) * 100)}%</span>
            </li>
          ))}
          {center && <li className="border-t border-outline-variant/40 pt-2 text-[13px] text-on-surface-variant">{center}</li>}
        </ul>
      </div>
    </figure>
  );
}

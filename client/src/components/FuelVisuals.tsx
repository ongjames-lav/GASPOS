import { useId } from 'react';

/**
 * Fuel visuals: a tank that shows how full it is, a colour that means one fuel grade everywhere,
 * and small bars that make shares and meter differences readable at a glance.
 * Every graphic has the same figures written next to it, so nothing depends on colour or shape alone.
 */

// Muted enough to sit beside the neutral chrome, far enough apart to tell grades apart.
// Each reaches 4.5:1 against white so a grade can be printed in white on its own colour.
const GRADE_COLORS = ['#1f6f4a', '#a85f00', '#2c5f95', '#a3402b', '#55626f', '#6a4a8a', '#6f6f1a', '#1f7070'];

/** The same grade name always gets the same colour, on every screen. */
export function gradeColor(name: string): string {
  let hash = 0;
  for (const char of name.trim().toLowerCase()) hash = (hash * 31 + char.charCodeAt(0)) >>> 0;
  return GRADE_COLORS[hash % GRADE_COLORS.length];
}

export function GradeDot({ name, className = '' }: { name: string; className?: string }) {
  return <span aria-hidden className={`inline-block h-2.5 w-2.5 shrink-0 rounded-full ${className}`} style={{ backgroundColor: gradeColor(name) }} />;
}

const liters = (value: number) => Math.round(value).toLocaleString();
const EASE = 'cubic-bezier(0.16, 1, 0.3, 1)';

export type TankLevel = 'ok' | 'low' | 'critical' | 'unknown';

export function tankLevel(book: number, capacity: number): { percent: number; state: TankLevel } {
  if (!(capacity > 0)) return { percent: 0, state: 'unknown' };
  const percent = Math.max(0, Math.min(100, (book / capacity) * 100));
  return { percent, state: percent < 10 ? 'critical' : percent < 20 ? 'low' : 'ok' };
}

const stateBadge: Record<TankLevel, { text: string; className: string } | null> = {
  ok: null,
  unknown: null,
  low: { text: 'Low', className: 'bg-amber-tint text-amber-ink' },
  critical: { text: 'Critical', className: 'bg-error-container text-on-error-container' },
};

/** A vertical tank filled to the book level, with a marker where the last dip measured it. */
export function TankGauge({ code, name, grade, capacity, book, measured, size = 'md' }: {
  code: string;
  name: string;
  grade: string;
  capacity: number;
  book: number;
  measured?: number | null;
  size?: 'sm' | 'md';
}) {
  const clip = useId();
  const { percent, state } = tankLevel(book, capacity);
  const color = gradeColor(grade);
  const dipPercent = measured != null && capacity > 0 ? Math.max(0, Math.min(100, (measured / capacity) * 100)) : null;
  const difference = measured != null ? measured - book : null;
  // The body spans y 10..90 inside the 100-high view box.
  const yAt = (p: number) => 90 - (80 * p) / 100;
  const dimensions = size === 'sm' ? 'h-20 w-14' : 'h-28 w-20';
  const badge = stateBadge[state];

  return <div className="flex items-center gap-4">
    <svg viewBox="0 0 70 100" className={`${dimensions} shrink-0`} role="img"
      aria-label={`${name} is ${Math.round(percent)} percent full, ${liters(book)} of ${liters(capacity)} liters`}>
      <defs><clipPath id={clip}><rect x="8" y="10" width="54" height="80" rx="14" /></clipPath></defs>
      <rect x="25" y="3" width="20" height="9" rx="3" className="fill-outline-variant" />
      <rect x="8" y="10" width="54" height="80" rx="14" className="fill-surface-container" />
      <g clipPath={`url(#${clip})`}>
        <rect x="8" y="10" width="54" height="80" fill={color}
          style={{ transform: `scaleY(${percent / 100})`, transformOrigin: '50% 100%', transformBox: 'fill-box', transition: `transform 600ms ${EASE}` }} />
        {[25, 50, 75].map((tick) => <line key={tick} x1="44" x2="62" y1={yAt(tick)} y2={yAt(tick)} stroke="#1b1b1d" strokeOpacity="0.25" strokeWidth="1" />)}
      </g>
      <rect x="8" y="10" width="54" height="80" rx="14" fill="none" className="stroke-outline" strokeWidth="1.5" />
      {dipPercent != null && <path d={`M0 ${yAt(dipPercent) - 4} L7 ${yAt(dipPercent)} L0 ${yAt(dipPercent) + 4} Z`} className="fill-on-surface" />}
    </svg>
    <div className="min-w-0">
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        <span className="font-semibold">{code}</span>
        {badge && <span className={`rounded-md px-1.5 py-0.5 text-xs font-semibold ${badge.className}`}>{badge.text}</span>}
      </div>
      <div className="mt-1"><GradeTab name={grade} /></div>
      <div className="tnum mt-1 text-2xl font-semibold leading-none">{liters(book)} <span className="text-sm font-medium text-outline">L</span></div>
      <div className="tnum mt-1 text-sm text-outline">{Math.round(percent)}% of {liters(capacity)} L</div>
      {difference != null && <div className="tnum mt-0.5 text-sm text-outline">
        Dip {liters(measured!)} L{Math.abs(difference) >= 0.5 && <span className="text-error"> ({difference > 0 ? '+' : ''}{liters(difference)})</span>}
      </div>}
    </div>
  </div>;
}

/** One horizontal bar scaled against the largest value in its group. */
export function ShareBar({ value, max, color, label }: { value: number; max: number; color: string; label: string }) {
  const share = max > 0 ? Math.max(0, Math.min(1, value / max)) : 0;
  return <div role="img" aria-label={label} className="h-2.5 w-full overflow-hidden rounded-full bg-surface-container">
    <div className="h-full origin-left rounded-full" style={{ backgroundColor: color, transform: `scaleX(${share})`, transition: `transform 500ms ${EASE}` }} />
  </div>;
}

/** A centred bar: nothing when the meter agrees, growing left or right as it drifts. `scale` is the difference that fills one side. */
export function VarianceBar({ value, scale = 5 }: { value: number | null; scale?: number }) {
  if (value == null) return <span className="text-outline">—</span>;
  const share = Math.min(1, Math.abs(value) / scale);
  const off = value !== 0;
  return <div className="flex items-center justify-end gap-2">
    <div className="relative h-2.5 w-24 rounded-full bg-surface-container" role="img"
      aria-label={off ? `${value > 0 ? 'Over' : 'Under'} by ${Math.abs(value).toFixed(3)} liters` : 'Meter agrees'}>
      <span className="absolute left-1/2 top-0 h-full w-px bg-outline-variant" />
      {off && <span className="absolute top-0 h-full bg-error" style={value > 0
        ? { left: '50%', width: `${share * 50}%`, borderRadius: '0 9999px 9999px 0' }
        : { right: '50%', width: `${share * 50}%`, borderRadius: '9999px 0 0 9999px' }} />}
    </div>
    <span className={`tnum ${off ? 'font-semibold text-error' : 'text-outline'}`}>{value.toFixed(3)}</span>
  </div>;
}

/** The exit tab: a grade's name on its own colour, the same chip on pumps, tanks and sale lines. */
export function GradeTab({ name, className = '' }: { name: string; className?: string }) {
  return <span className={`inline-flex items-center rounded-md px-2 py-0.5 text-[13px] font-bold leading-5 text-white ${className}`} style={{ backgroundColor: gradeColor(name) }}>{name}</span>;
}

/** A fuel dispenser drawn in its grade's colour. The window shows the grade's first letter so pumps differ without colour. */
export function PumpIcon({ grade, className = 'h-10 w-8' }: { grade: string; className?: string }) {
  const color = gradeColor(grade);
  return <svg viewBox="0 0 32 40" className={`${className} shrink-0`} aria-hidden>
    <rect x="3" y="2" width="20" height="36" rx="4" className="fill-surface-container-high stroke-outline" strokeWidth="1.25" />
    <rect x="3" y="2" width="20" height="8" rx="4" fill={color} />
    <rect x="3" y="6" width="20" height="4" fill={color} />
    <rect x="7" y="14" width="12" height="9" rx="2" className="fill-white stroke-outline-variant" strokeWidth="1" />
    <text x="13" y="21.2" textAnchor="middle" fontSize="7" fontWeight="700" className="fill-on-surface">{grade.trim().charAt(0).toUpperCase()}</text>
    <rect x="1" y="36" width="24" height="3" rx="1.5" className="fill-outline" />
    <path d="M23 12 h3.5 a2.5 2.5 0 0 1 2.5 2.5 V28 a1.8 1.8 0 0 1 -3.6 0 V19 H23" fill="none" className="stroke-on-surface-variant" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" />
  </svg>;
}

type AlertTank = { id: number; code: string; grade: string; capacityLiters: number; bookLiters: number };

/** Lists tanks under 20% so the cashier or manager can call for a delivery. Renders nothing when stock is fine. */
export function LowFuelAlert({ tanks }: { tanks: AlertTank[] | undefined }) {
  const low = (tanks ?? []).map((tank) => ({ tank, ...tankLevel(tank.bookLiters, tank.capacityLiters) }))
    .filter((row) => row.state === 'low' || row.state === 'critical').sort((a, b) => a.percent - b.percent);
  if (!low.length) return null;
  const critical = low.some((row) => row.state === 'critical');
  return <div role="alert" className={`rounded-2xl border p-3 ${critical ? 'border-error/40 bg-error-container/50' : 'border-amber-warn/40 bg-amber-tint'}`}>
    <div className={`text-sm font-semibold ${critical ? 'text-on-error-container' : 'text-amber-ink'}`}>
      {critical ? 'Fuel is almost out' : 'Fuel is running low'} · order a delivery
    </div>
    <ul className="mt-2 grid gap-2">
      {low.map(({ tank, percent, state }) => <li key={tank.id} className="flex items-center gap-3 text-sm">
        <span className="flex w-40 shrink-0 items-center gap-2 font-semibold"><GradeTab name={tank.grade} />{tank.code}</span>
        <div className="h-2.5 min-w-0 flex-1 overflow-hidden rounded-full bg-white/70" role="img" aria-label={`${Math.round(percent)} percent full`}>
          <div className="h-full rounded-full" style={{ width: `${Math.max(percent, 2)}%`, backgroundColor: state === 'critical' ? 'var(--color-error)' : 'var(--color-amber-warn)' }} />
        </div>
        <span className="tnum w-28 shrink-0 text-right text-on-surface-variant">{liters(tank.bookLiters)} L · {Math.round(percent)}%</span>
      </li>)}
    </ul>
  </div>;
}

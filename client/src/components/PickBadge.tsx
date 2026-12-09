import { Icon } from './ui';
import type { PickProgress } from '../types';

/** Where the stock room is with an order, in words: Ready, or how many are picked. */
export function pickText(pick: PickProgress): string {
  const done = pick.picked >= pick.total;
  if (done && pick.waiting === 0) return 'Ready';
  if (done) return `Picked, ${pick.waiting} waiting for stock`;
  return `Picked ${pick.picked} of ${pick.total}${pick.waiting > 0 ? `, ${pick.waiting} waiting for stock` : ''}`;
}

/** The stock room's progress as a small tag; nothing for an order that is not for the stock room. */
export function PickBadge({ pick }: { pick: PickProgress | null | undefined }) {
  if (!pick) return null;
  const ready = pick.picked >= pick.total && pick.waiting === 0;
  return (
    <span
      className={`inline-flex items-center gap-1 rounded-full px-2.5 py-1 text-[11px] font-semibold ${
        ready ? 'bg-brand text-white' : 'bg-brand-tint text-brand'
      }`}
    >
      <Icon name={ready ? 'check_circle' : 'warehouse'} className="text-[14px]" filled={ready} />
      {pickText(pick)}
    </span>
  );
}

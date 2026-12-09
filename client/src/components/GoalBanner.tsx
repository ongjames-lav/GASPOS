import { useEffect, useState } from 'react';
import { api } from '../api';
import { formatMoneyShort } from '../format';
import { useWishlist } from '../state/wishlist';
import type { SpendGoal } from '../types';
import { Icon } from './ui';

/** The running spend goal as a progress bar: "Add ₱X more to get N% off", then "N% off unlocked". Hidden when no goal runs. */
export function GoalBanner({ className = '' }: { className?: string }) {
  const { total } = useWishlist();
  const [goals, setGoals] = useState<SpendGoal[]>([]);

  useEffect(() => {
    api.spendGoals().then(setGoals).catch(() => setGoals([]));
  }, []);

  if (goals.length === 0) return null;
  const next = goals.find((goal) => total < goal.minimumSpend);
  const reached = [...goals].reverse().find((goal) => total >= goal.minimumSpend);
  const shown = next ?? reached!;
  const progress = Math.min(1, total / shown.minimumSpend);

  return (
    <div className={`flex items-center gap-3 rounded-2xl bg-brand-tint px-4 py-2.5 ${className}`} role="status">
      <Icon name={next ? 'redeem' : 'celebration'} filled className={`text-[22px] text-brand ${next ? '' : 'animate-pop-in'}`} />
      <div className="flex min-w-0 flex-1 flex-col gap-1.5">
        <span className="truncate text-[14px] font-medium text-on-surface">
          {next
            ? `Add ${formatMoneyShort(next.minimumSpend - total)} more to get ${next.percent}% off`
            : `${shown.percent}% off unlocked`}
        </span>
        <span className="h-1.5 overflow-hidden rounded-full bg-white">
          <span className="block h-full rounded-full bg-brand transition-[width] duration-500" style={{ width: `${progress * 100}%` }} />
        </span>
      </div>
      <span className="tnum flex-shrink-0 text-[12px] text-on-surface-variant">
        {formatMoneyShort(total)} / {formatMoneyShort(shown.minimumSpend)}
      </span>
    </div>
  );
}

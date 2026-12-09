import { useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { useLocation } from 'react-router-dom';
import { Icon } from './ui';

/**
 * A side menu that is always open from lg and, on a phone, a button showing where you are that opens the list.
 * It closes itself when the page changes. It must sit directly in a grid, so the wrapper adds no box of its own on a wide screen.
 */
export function CollapsibleNav({ label, ariaLabel, className, children }: { label: string; ariaLabel: string; className: string; children: ReactNode }) {
  const [open, setOpen] = useState(false);
  const { pathname } = useLocation();
  useEffect(() => setOpen(false), [pathname]);

  return (
    <div className="lg:contents print:hidden">
      <button
        type="button"
        aria-expanded={open}
        onClick={() => setOpen((on) => !on)}
        className="flex h-12 w-full items-center justify-between gap-2 rounded-xl bg-white px-4 text-[14px] font-semibold text-on-surface shadow-tile lg:hidden"
      >
        <span className="truncate">{label}</span>
        <Icon name={open ? 'expand_less' : 'expand_more'} className="text-[22px] text-outline" />
      </button>
      <nav aria-label={ariaLabel} className={`${open ? 'flex' : 'hidden'} lg:flex ${className}`}>
        {children}
      </nav>
    </div>
  );
}

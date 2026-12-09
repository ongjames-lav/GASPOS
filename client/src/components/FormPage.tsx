import type { ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { AppHeader } from './AppHeader';
import { Icon } from './ui';
import { MaintenancePage } from './MaintenancePage';

/**
 * A whole page for a form (settings, an edit, an add), in place of a popup: the usual header, a way back
 * to where it was opened from, and the form in a card.
 */
export function FormPage({
  title,
  back,
  backLabel,
  actions,
  children,
  maintenance = false,
}: {
  title: string;
  /** Where "back" goes (the list this page was opened from). */
  back: string;
  backLabel: string;
  /** Buttons at the right of the title. */
  actions?: ReactNode;
  children: ReactNode;
  maintenance?: boolean;
}) {
  const navigate = useNavigate();

  if (maintenance) return (
    <MaintenancePage title={title} actions={actions}>
      <button type="button" onClick={() => navigate(back)} aria-label={`Back to ${backLabel}`}
        className="flex min-h-11 items-center gap-2 self-start rounded-xl bg-white px-4 text-sm text-on-surface shadow-sm hover:bg-surface-container-low">
        <Icon name="arrow_back" className="text-[22px]" /> Back to {backLabel}
      </button>
      {children}
    </MaintenancePage>
  );

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto flex w-full max-w-[880px] flex-1 flex-col gap-5 px-6 py-5">
        <div className="flex items-center justify-between gap-3">
          <div className="flex min-w-0 items-center gap-3">
            <button
              type="button"
              onClick={() => navigate(back)}
              aria-label={`Back to ${backLabel}`}
              title={backLabel}
              className="flex h-12 w-12 flex-shrink-0 items-center justify-center rounded-xl bg-white text-on-surface shadow-sm hover:bg-surface-container-low"
            >
              <Icon name="arrow_back" className="text-[22px]" />
            </button>
            <h1 className="truncate font-serif text-[24px] text-on-surface">{title}</h1>
          </div>
          {actions}
        </div>
        {children}
      </main>
    </div>
  );
}

/** Rows laid out in fixed columns: they keep their width (min, a Tailwind class like "min-w-[640px]") and scroll sideways on a phone. */
export function RowScroll({ min, children }: { min: string; children: ReactNode }) {
  return (
    <div className="overflow-x-auto">
      <div className={`flex flex-col gap-2 ${min}`}>{children}</div>
    </div>
  );
}

/** One block of a form page: white, rounded, with room to breathe. */
export function Card({ children }: { children: ReactNode }) {
  return <div className="flex flex-col gap-6 rounded-[20px] bg-white p-5 shadow-tile sm:p-8">{children}</div>;
}

export function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="flex flex-col gap-2">
      <h3 className="text-[11px] font-semibold uppercase tracking-wide text-outline">{title}</h3>
      {children}
    </section>
  );
}

export function Line({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex items-center justify-between text-[14px]">
      <span className="text-on-surface-variant">{label}</span>
      <span className="font-medium text-on-surface">{value}</span>
    </div>
  );
}

export const actionClass =
  'flex h-12 items-center justify-center gap-2 rounded-xl bg-surface-container-low px-4 text-[13px] font-medium text-on-surface hover:bg-surface-container';

export const fieldClass =
  'h-11 rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';

/** A text field with its label on top (never a placeholder alone); the control goes inside. */
export function Field({ label, hint, children }: { label: string; hint?: string; children: ReactNode }) {
  return (
    <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
      {label}
      {children}
      {hint && <span className="font-normal">{hint}</span>}
    </label>
  );
}

/** Column labels over the rows of an editor whose inputs sit in a name / percent / save grid. */
export function RowLabels({ first, second }: { first: string; second: string }) {
  return (
    <div className="grid grid-cols-[1fr_96px_auto] gap-2 text-[12px] font-medium text-outline" aria-hidden="true">
      <span>{first}</span>
      <span>{second}</span>
      <span className="w-[86px]" />
    </div>
  );
}

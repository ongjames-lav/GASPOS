import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { normaliseMobile } from '../../format';
import { assetUrl } from '../../paths';
import { lineKey } from '../../state/order';
import { useSettings } from '../../state/settings';
import { useWishlist } from '../../state/wishlist';
import { ClientHeader } from '../../components/ClientHeader';
import { EmptyState, Icon, QuantityStepper } from '../../components/ui';


export function MyList() {
  const navigate = useNavigate();
  const { lines, setQuantity, remove, save } = useWishlist();
  const { settings } = useSettings();
  const [mobile, setMobile] = useState('');
  const [consent, setConsent] = useState(false);
  const [saving, setSaving] = useState(false);

  const hasMobile = mobile.trim() !== '';
  const mobileValid = !hasMobile || normaliseMobile(mobile) !== null;
  // The server refuses a mobile without consent or in a bad format; block both here so nothing is lost.
  const canSave = mobileValid && (!hasMobile || consent) && !saving;

  const done = async () => {
    setSaving(true);
    // An empty list just calls the associate over; there is nothing to save.
    if (lines.length > 0) await save(hasMobile ? mobile : undefined, hasMobile && consent);
    navigate('/client/waiting', { replace: true });
  };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <ClientHeader />

      <main className="mx-auto w-full max-w-[1280px] grid flex-1 grid-cols-12 gap-6 px-6 py-6">
        <section className="col-span-7 flex flex-col gap-3">
          <h1 className="font-serif text-[28px] text-on-surface">My list</h1>

          {lines.length === 0 && (
            <EmptyState icon="favorite" title="Your list is empty" hint="Tap ♥ Add to my list on any fixture." />
          )}

          {lines.map((line) => {
            const key = lineKey(line);
            const options = line.options.map((option) => option.value).filter(Boolean).join(' • ');
            return (
              <article key={key} className="flex items-center gap-4 rounded-2xl bg-white p-3 shadow-tile">
                <img
                  src={assetUrl(line.imageUrl)}
                  alt=""
                  className="h-20 w-20 flex-shrink-0 rounded-xl bg-surface-container-low object-cover"
                />
                <div className="min-w-0 flex-1">
                  <div className="truncate font-serif text-[18px] text-on-surface">{line.name}</div>
                  {options && <div className="truncate text-[13px] text-outline">{options}</div>}
                </div>
                <QuantityStepper value={line.quantity} onChange={(next) => setQuantity(key, next)} />
                <button
                  type="button"
                  onClick={() => remove(key)}
                  aria-label={`Remove ${line.name}`}
                  className="flex h-12 w-12 items-center justify-center rounded-full text-outline transition-colors hover:bg-surface-container hover:text-error"
                >
                  <Icon name="delete" className="text-[22px]" />
                </button>
              </article>
            );
          })}

          <Link to="/client" className="flex h-12 items-center gap-2 self-start text-[15px] font-semibold text-brand">
            <Icon name="add" className="text-[20px]" />
            Keep browsing
          </Link>
        </section>

        <aside className="col-span-5 flex flex-col gap-4 self-start rounded-2xl bg-white p-5 shadow-tile">
          <h2 className="font-serif text-[20px] text-on-surface">Want us to follow up?</h2>

          <label className="flex flex-col gap-1.5">
            <span className="text-[13px] font-semibold text-on-surface">Mobile number (optional)</span>
            <input
              type="tel"
              inputMode="tel"
              autoComplete="off"
              value={mobile}
              onChange={(event) => setMobile(event.target.value)}
              placeholder="0917 123 4567"
              className="h-14 rounded-xl border border-outline-variant bg-surface-container-lowest px-4 text-[17px] text-on-surface outline-none focus:border-brand"
            />
            {!mobileValid && (
              <span className="text-[13px] text-error">Enter an 11-digit mobile number starting with 09.</span>
            )}
          </label>

          <label className="flex min-h-12 cursor-pointer items-start gap-3">
            <input
              type="checkbox"
              checked={consent}
              onChange={(event) => setConsent(event.target.checked)}
              className="mt-0.5 h-6 w-6 flex-shrink-0 accent-brand"
            />
            <span className="text-[14px] leading-snug text-on-surface-variant">{settings.consentText}</span>
          </label>

          <button
            type="button"
            onClick={() => void done()}
            disabled={!canSave}
            className="flex h-16 items-center justify-center gap-2 rounded-xl bg-brand text-[18px] font-semibold text-white shadow-action transition-all hover:bg-brand-dark active:scale-[0.99] disabled:opacity-50 disabled:shadow-none"
          >
            <Icon name="support_agent" className="text-[24px]" />
            Done, call an associate
          </button>
        </aside>
      </main>
    </div>
  );
}

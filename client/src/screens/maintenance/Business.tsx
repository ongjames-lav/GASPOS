import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { Card, Field, fieldClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner } from '../../components/ui';
import { useSettings } from '../../state/settings';
import type { Settings as BusinessSettings } from '../../types';

const BUSINESS_FIELDS: { key: keyof BusinessSettings; label: string }[] = [
  { key: 'businessName', label: 'Business name' },
  { key: 'address', label: 'Address' },
  { key: 'phone', label: 'Phone' },
  { key: 'taxIdLabel', label: 'Tax ID label' },
  { key: 'taxId', label: 'Tax ID' },
  { key: 'timeZone', label: 'Time zone' },
  { key: 'taxLabel', label: 'Tax label' },
  { key: 'receiptHeader', label: 'Receipt header' },
  { key: 'receiptFooter', label: 'Receipt footer' },
  { key: 'drPrefix', label: 'Delivery receipt prefix (e.g. DR)' },
  { key: 'drFooter', label: 'Delivery receipt footer' },
  { key: 'consentText', label: 'Customer consent wording' },
];

/** Picking a currency sets its code and symbol together. */
const CURRENCIES: { code: string; symbol: string; name: string }[] = [
  { code: 'PHP', symbol: '₱', name: 'Philippine peso' },
  { code: 'USD', symbol: '$', name: 'US dollar' },
  { code: 'EUR', symbol: '€', name: 'Euro' },
  { code: 'GBP', symbol: '£', name: 'British pound' },
  { code: 'JPY', symbol: '¥', name: 'Japanese yen' },
  { code: 'CNY', symbol: '¥', name: 'Chinese yuan' },
  { code: 'SGD', symbol: 'S$', name: 'Singapore dollar' },
  { code: 'HKD', symbol: 'HK$', name: 'Hong Kong dollar' },
  { code: 'AUD', symbol: 'A$', name: 'Australian dollar' },
  { code: 'CAD', symbol: 'C$', name: 'Canadian dollar' },
  { code: 'MYR', symbol: 'RM', name: 'Malaysian ringgit' },
  { code: 'IDR', symbol: 'Rp', name: 'Indonesian rupiah' },
  { code: 'THB', symbol: '฿', name: 'Thai baht' },
  { code: 'VND', symbol: '₫', name: 'Vietnamese dong' },
  { code: 'INR', symbol: '₹', name: 'Indian rupee' },
  { code: 'KRW', symbol: '₩', name: 'South Korean won' },
  { code: 'AED', symbol: 'AED', name: 'UAE dirham' },
];

/** Locales whose separators differ; each option shows a sample amount in its own format. */
const LOCALES = ['en-PH', 'en-US', 'en-GB', 'en-IN', 'de-DE', 'fr-FR', 'es-ES', 'de-CH', 'ja-JP', 'id-ID'];


const SWITCHES: { key: 'pricesIncludeTax' | 'vatRegistered'; label: string }[] = [
  { key: 'pricesIncludeTax', label: 'Prices include tax' },
  { key: 'vatRegistered', label: 'VAT-registered (invoices say VAT REG TIN; off says NON VAT REG TIN)' },
];

/** Admin only: the business this install serves. Saved as one whole record. */

function sampleAmount(locale: string): string {
  try {
    return new Intl.NumberFormat(locale, { minimumFractionDigits: 2 }).format(1234567.89);
  } catch {
    return locale;
  }
}


/** What the business is called and where, how money and numbers are written, and which modules are on. */
export function Business() {
  const { settings } = useSettings();
  // Re-keyed on the saved values (not the logo, which has its own page) so the form always starts from what is saved.
  return <BusinessForm key={JSON.stringify({ ...settings, logoUrl: '', brandColor: '' })} initial={settings} />;
}

function BusinessForm({ initial }: { initial: BusinessSettings }) {
  const { reload } = useSettings();
  const [draft, setDraft] = useState<BusinessSettings>(initial);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const save = async () => {
    setBusy(true);
    setError(null);
    setSaved(false);
    try {
      // The design page owns the colour and the logo; keep whatever is saved now.
      await api.updateSettings({ ...draft, brandColor: initial.brandColor, logoUrl: initial.logoUrl });
      await reload();
      setSaved(true);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <MaintenancePage
      title="Business profile"
      actions={
        <button type="button" disabled={busy} onClick={() => void save()} className="h-12 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50">
          Save changes
        </button>
      }
    >
      {error && <Banner icon="error">{error}</Banner>}
      {saved && (
        <Banner tone="info" icon="check_circle" onDismiss={() => setSaved(false)}>
          Saved.
        </Banner>
      )}
      <Card>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          {BUSINESS_FIELDS.map((field) => (
            <Field key={field.key} label={field.label}>
              <input value={String(draft[field.key] ?? '')} onChange={(event) => setDraft({ ...draft, [field.key]: event.target.value })} className={fieldClass} />
            </Field>
          ))}
          <Field label="Currency">
            <select
              value={draft.currencyCode}
              onChange={(event) => {
                const picked = CURRENCIES.find((c) => c.code === event.target.value);
                if (picked) setDraft({ ...draft, currencyCode: picked.code, currencySymbol: picked.symbol });
              }}
              className={fieldClass}
            >
              {/* A currency set before this list existed stays selectable instead of silently changing. */}
              {!CURRENCIES.some((c) => c.code === draft.currencyCode) && (
                <option value={draft.currencyCode}>
                  {draft.currencyCode} {draft.currencySymbol}
                </option>
              )}
              {CURRENCIES.map((c) => (
                <option key={c.code} value={c.code}>
                  {c.code} {c.symbol} — {c.name}
                </option>
              ))}
            </select>
          </Field>
          <Field label="Number format">
            <select value={draft.locale} onChange={(event) => setDraft({ ...draft, locale: event.target.value })} className={fieldClass}>
              {(LOCALES.includes(draft.locale) ? LOCALES : [draft.locale, ...LOCALES]).map((locale) => (
                <option key={locale} value={locale}>
                  {sampleAmount(locale)} ({locale})
                </option>
              ))}
            </select>
          </Field>
        </div>
        <Field label="Sign out after being idle (minutes)" hint="0 means never. The Register and the counter never sign out on their own, so they are always ready for the next order.">
          <input
            type="number"
            inputMode="numeric"
            min={0}
            max={480}
            value={draft.idleTimeoutMinutes}
            onChange={(event) => setDraft({ ...draft, idleTimeoutMinutes: Math.max(0, Math.min(480, Math.floor(Number(event.target.value) || 0))) })}
            className={`${fieldClass} tnum max-w-[160px]`}
          />
        </Field>
        {SWITCHES.map((toggle) => (
          <label key={toggle.key} className="flex h-11 items-center justify-between text-[14px] text-on-surface">
            {toggle.label}
            <input type="checkbox" checked={draft[toggle.key]} onChange={(event) => setDraft({ ...draft, [toggle.key]: event.target.checked })} className="h-5 w-5 accent-brand" />
          </label>
        ))}
      </Card>
    </MaintenancePage>
  );
}


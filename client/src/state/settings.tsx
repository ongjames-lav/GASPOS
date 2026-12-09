import { createContext, useCallback, useContext, useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { api } from '../api';
import { setBusinessZone, setMoneyFormat } from '../format';
import { fontStack } from '../typography';
import type { Settings } from '../types';

const STORE_KEY = 'pos.settings';

/** Used only when the API cannot be reached and nothing was stored yet (first start, offline). */
const FALLBACK: Settings = {
  businessName: 'Gas Station POS',
  taxIdLabel: '',
  taxId: '',
  address: '',
  phone: '',
  currencyCode: '',
  currencySymbol: '',
  locale: 'en-PH',
  timeZone: 'Asia/Manila',
  pricesIncludeTax: true,
  taxLabel: 'Tax',
  receiptHeader: '',
  receiptFooter: '',
  consentText: 'Customer agrees to us storing their details.',
  brandColor: '#0A6B45',
  logoUrl: '',
  showroomEnabled: false,
  quotesEnabled: false,
  stockroomEnabled: false,
  advanceOrdersEnabled: false,
  drEnabled: false,
  merchandiseEnabled: true,
  headingFont: 'inter',
  interfaceFont: 'inter',
  drPrefix: 'DR',
  drFooter: '',
  branchPricing: false,
  vatRegistered: true,
  idleTimeoutMinutes: 5,
};

interface SettingsValue {
  settings: Settings;
  reload: () => Promise<void>;
}

const SettingsContext = createContext<SettingsValue | null>(null);

function stored(): Settings | null {
  try {
    const raw = localStorage.getItem(STORE_KEY);
    return raw ? (JSON.parse(raw) as Settings) : null;
  } catch {
    return null;
  }
}

/** Applies what the whole app reads without a hook: the money format and the brand colour tokens. */
function apply(settings: Settings) {
  setMoneyFormat(settings.currencySymbol, settings.locale);
  setBusinessZone(settings.timeZone);
  const root = document.documentElement.style;
  root.setProperty('--font-serif', fontStack(settings.headingFont, 'inter'));
  root.setProperty('--font-sans', fontStack(settings.interfaceFont, 'inter'));
  const c = settings.brandColor;
  root.setProperty('--color-brand', c);
  // The rail and header are the same green, darkened, so a business that picks its own colour recolours the whole shell.
  root.setProperty('--color-sign', `color-mix(in srgb, ${c} 74%, black)`);
  root.setProperty('--color-sign-high', `color-mix(in srgb, ${c} 88%, black)`);
  root.setProperty('--color-brand-dark', `color-mix(in srgb, ${c} 75%, black)`);
  root.setProperty('--color-brand-hover', `color-mix(in srgb, ${c} 85%, black)`);
  root.setProperty('--color-brand-tint', `color-mix(in srgb, ${c} 10%, white)`);
  root.setProperty('--color-brand-ink', `color-mix(in srgb, ${c} 45%, white)`);
}

/**
 * The business this install serves, loaded once before any screen renders (the sign-in screen
 * already shows the name). The last good copy is kept so an offline start still looks right.
 */
export function SettingsProvider({ children }: { children: ReactNode }) {
  const [settings, setSettings] = useState<Settings | null>(null);

  const reload = useCallback(async () => {
    try {
      const fresh = await api.settings();
      try {
        localStorage.setItem(STORE_KEY, JSON.stringify(fresh));
      } catch {
        // Blocked storage: offline starts fall back to the defaults.
      }
      apply(fresh);
      setSettings(fresh);
    } catch {
      const fallback = stored() ?? FALLBACK;
      apply(fallback);
      setSettings((current) => current ?? fallback);
    }
  }, []);

  useEffect(() => {
    void reload();
  }, [reload]);

  if (!settings) return null;

  return <SettingsContext.Provider value={{ settings, reload }}>{children}</SettingsContext.Provider>;
}

export function useSettings(): SettingsValue {
  const value = useContext(SettingsContext);
  if (!value) throw new Error('useSettings must be used inside SettingsProvider');
  return value;
}

/** "VAT included" when the order's prices carried the tax, just "VAT" when it was added on top. */
export const taxCaption = (settings: Settings, included = settings.pricesIncludeTax): string =>
  included ? `${settings.taxLabel} included` : settings.taxLabel;

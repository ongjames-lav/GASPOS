import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { Card } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, Icon } from '../../components/ui';
import { logoSrc } from '../../paths';
import { useSettings } from '../../state/settings';
import type { Settings as BusinessSettings } from '../../types';

const BRAND_PRESETS = ['#0F6B3A', '#0F766E', '#1E3A8A', '#4338CA', '#6D28D9', '#B91C1C', '#C2410C', '#A16207', '#1F2937'];

/** Upload or remove the logo; it is saved at once, separately from the Save button. */
function LogoField({ logoUrl, onChange }: { logoUrl: string; onChange: (settings: BusinessSettings) => void }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = async (work: () => Promise<BusinessSettings>) => {
    setBusy(true);
    setError(null);
    try {
      onChange(await work());
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="flex flex-col gap-1.5 text-[12px] font-medium text-outline">
      Logo
      {error && <Banner icon="error">{error}</Banner>}
      <div className="flex items-center gap-3">
        <div className="flex h-14 w-32 items-center justify-center overflow-hidden rounded-xl border border-outline-variant bg-white">
          {logoUrl ? (
            <img src={logoSrc(logoUrl)} alt="Current logo" className="max-h-12 max-w-28 object-contain" />
          ) : (
            <span className="text-[12px] text-outline">No logo</span>
          )}
        </div>
        <label className={`flex h-11 cursor-pointer items-center gap-1.5 rounded-xl bg-surface-container-low px-4 text-[13px] font-medium text-on-surface ${busy ? 'opacity-50' : ''}`}>
          <Icon name="upload" className="text-[18px]" />
          {logoUrl ? 'Replace' : 'Upload'}
          <input
            type="file"
            accept="image/png,image/jpeg,image/webp"
            disabled={busy}
            className="hidden"
            onChange={(event) => {
              const file = event.target.files?.[0];
              event.target.value = '';
              if (file) void run(() => api.uploadLogo(file));
            }}
          />
        </label>
        {logoUrl && (
          <button
            type="button"
            disabled={busy}
            onClick={() => void run(() => api.removeLogo())}
            className="h-11 rounded-xl px-3 text-[13px] font-medium text-error disabled:opacity-50"
          >
            Remove
          </button>
        )}
      </div>
      <span>PNG, JPEG or WebP, up to 512 KB.</span>
    </div>
  );
}


/** The look of the system: the brand colour (shown on a sample as you pick it) and the logo. */
export function Design() {
  const { settings } = useSettings();
  return <DesignForm key={settings.brandColor} initial={settings} />;
}

function DesignForm({ initial }: { initial: BusinessSettings }) {
  const { settings, reload } = useSettings();
  const [color, setColor] = useState(initial.brandColor);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const save = async () => {
    setBusy(true);
    setError(null);
    setSaved(false);
    try {
      // The logo saves itself when it is uploaded; send the latest saved settings with the new colour.
      await api.updateSettings({ ...settings, brandColor: color });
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
      title="System design"
      actions={
        <button
          type="button"
          disabled={busy || color.toLowerCase() === initial.brandColor.toLowerCase()}
          onClick={() => void save()}
          className="h-12 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50"
        >
          Save colour
        </button>
      }
    >
      {error && <Banner icon="error">{error}</Banner>}
      {saved && (
        <Banner tone="info" icon="check_circle" onDismiss={() => setSaved(false)}>
          Saved. The new colour shows across the system.
        </Banner>
      )}
      <Card>
        <div className="flex flex-col gap-1.5 text-[12px] font-medium text-outline">
          Brand colour
          <div className="flex flex-wrap items-center gap-2">
            {BRAND_PRESETS.map((preset) => (
              <button
                key={preset}
                type="button"
                aria-label={`Brand colour ${preset}`}
                aria-pressed={color.toLowerCase() === preset.toLowerCase()}
                onClick={() => setColor(preset)}
                style={{ backgroundColor: preset }}
                className="h-10 w-10 rounded-full ring-offset-2 aria-pressed:ring-2 aria-pressed:ring-on-surface"
              />
            ))}
            <label className="flex h-11 items-center gap-2 rounded-xl border border-outline-variant bg-white px-2 text-[14px] font-normal text-on-surface">
              <input type="color" value={color} onChange={(event) => setColor(event.target.value.toUpperCase())} aria-label="Pick any brand colour" className="h-8 w-8 cursor-pointer border-0 bg-transparent p-0" />
              <span className="tnum">{color}</span>
            </label>
          </div>
        </div>
        <div className="flex items-center gap-3 rounded-xl bg-surface-container-low p-4">
          <span className="text-[12px] text-outline">Sample</span>
          <button type="button" tabIndex={-1} style={{ backgroundColor: color }} className="h-11 rounded-xl px-5 text-[14px] font-semibold text-white">
            Take payment
          </button>
          <span style={{ color }} className="text-[14px] font-semibold">
            Selected item
          </span>
        </div>
      </Card>

      <Card>
        <LogoField
          logoUrl={settings.logoUrl}
          onChange={() => {
            void reload();
          }}
        />
      </Card>
    </MaintenancePage>
  );
}

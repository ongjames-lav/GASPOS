import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { Card, Field, fieldClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner } from '../../components/ui';
import { useSettings } from '../../state/settings';
import { fontName, fontStack, headingFonts, interfaceFonts } from '../../typography';

export function Typography() {
  const { settings, reload } = useSettings();
  const [headingFont, setHeadingFont] = useState(settings.headingFont ?? 'playfair');
  const [interfaceFont, setInterfaceFont] = useState(settings.interfaceFont ?? 'inter');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState(false);
  const dirty = headingFont !== (settings.headingFont ?? 'playfair') || interfaceFont !== (settings.interfaceFont ?? 'inter');

  const save = async () => {
    setSaving(true);
    setError('');
    setSaved(false);
    try {
      await api.updateTypography(headingFont, interfaceFont);
      await reload();
      setSaved(true);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setSaving(false);
    }
  };

  return <MaintenancePage title="Typography">
    {error && <Banner icon="error">{error}</Banner>}
    {saved && !dirty && <Banner icon="check_circle" tone="info">Fonts saved.</Banner>}
    <Card>
      <form className="grid gap-4" onSubmit={(event) => { event.preventDefault(); void save(); }}>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Title font">
            <select className={fieldClass} value={headingFont} onChange={(event) => setHeadingFont(event.target.value)}>
              {headingFonts.map((font) => <option key={font} value={font}>{fontName(font)}</option>)}
            </select>
          </Field>
          <Field label="Label and interface font">
            <select className={fieldClass} value={interfaceFont} onChange={(event) => setInterfaceFont(event.target.value)}>
              {interfaceFonts.map((font) => <option key={font} value={font}>{fontName(font)}</option>)}
            </select>
          </Field>
        </div>
        <section aria-label="Font preview" className="grid gap-3 rounded-xl border border-outline-variant/40 bg-surface-container-low p-4"
          style={{ fontFamily: fontStack(interfaceFont, 'inter') }}>
          <h2 className="text-balance text-[26px] leading-none text-on-surface" style={{ fontFamily: fontStack(headingFont, 'playfair') }}>
            Fuel register
          </h2>
          <span className="text-sm font-medium">Amount due</span>
          <span className="tnum text-lg font-semibold">₱647.50</span>
        </section>
        <div className="flex justify-end">
          <button type="submit" disabled={!dirty || saving} className="h-12 rounded-xl bg-brand px-5 font-semibold text-white disabled:opacity-50">
            {saving ? 'Saving…' : 'Save fonts'}
          </button>
        </div>
      </form>
    </Card>
  </MaintenancePage>;
}

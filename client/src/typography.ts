const families: Record<string, { name: string; stack: string }> = {
  playfair: { name: 'Playfair Display', stack: '"Playfair Display Variable", "Playfair Display", Georgia, serif' },
  georgia: { name: 'Georgia', stack: 'Georgia, serif' },
  // The stored key stays 'inter' so existing installs pick up the highway-sign sans without a data change.
  inter: { name: 'Overpass (highway sans)', stack: '"Overpass Variable", Overpass, "Segoe UI", system-ui, sans-serif' },
  segoe: { name: 'Segoe UI', stack: '"Segoe UI", system-ui, sans-serif' },
  arial: { name: 'Arial', stack: 'Arial, sans-serif' },
  verdana: { name: 'Verdana', stack: 'Verdana, Arial, sans-serif' },
};

export const headingFonts = ['playfair', 'georgia', 'inter', 'segoe', 'arial'];
export const interfaceFonts = ['inter', 'segoe', 'arial', 'verdana'];
export const fontName = (key: string) => families[key]?.name ?? key;
export const fontStack = (key: string, fallback: 'playfair' | 'inter') => (families[key] ?? families[fallback]).stack;

const families: Record<string, { name: string; stack: string }> = {
  playfair: { name: 'Playfair Display', stack: '"Playfair Display", Georgia, serif' },
  georgia: { name: 'Georgia', stack: 'Georgia, serif' },
  inter: { name: 'Inter', stack: 'Inter, "Segoe UI", system-ui, sans-serif' },
  segoe: { name: 'Segoe UI', stack: '"Segoe UI", system-ui, sans-serif' },
  arial: { name: 'Arial', stack: 'Arial, sans-serif' },
  verdana: { name: 'Verdana', stack: 'Verdana, Arial, sans-serif' },
};

export const headingFonts = ['playfair', 'georgia', 'inter', 'segoe', 'arial'];
export const interfaceFonts = ['inter', 'segoe', 'arial', 'verdana'];
export const fontName = (key: string) => families[key]?.name ?? key;
export const fontStack = (key: string, fallback: 'playfair' | 'inter') => (families[key] ?? families[fallback]).stack;

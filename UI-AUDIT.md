# gasPOS UI audit

Date 2026-12-09 · scope `client/src` (122 `.tsx` files, ~20.7k lines) · method: bundled detector, source greps, computed contrast ratios from the theme tokens. **Not run:** axe/Lighthouse, a keyboard-only walkthrough, touch-gesture testing, screen reader. Scores below are code-level.

## Audit health score

| # | Dimension | Score | Key finding |
|---|-----------|-------|-------------|
| 1 | Accessibility | 3 | Text contrast is solid; field borders (2.65:1) and a few `outline-none` fields with no focus style fall short |
| 2 | Performance | 3 | 25 lazy routes, heavy map code split out; icons and fonts load from a CDN |
| 3 | Theming | 3 | Strong token system incl. runtime brand/font settings; few hard-coded hexes; single light theme |
| 4 | Responsive | 3 | Fluid grids and 44px+ targets mostly; ~23 controls at 36px |
| 5 | Implementation integrity | 3 | Coherent guide-sign system; detector reports one advisory |
| **Total** | | **15/20** | **Good: fix the weak spots below** |

## Implementation integrity verdict: pass
One identity throughout (green sign shell, Overpass, shared `field-control` / `panel` utilities, grade colours per fuel grade, tank and pump visuals specific to a gas station). Detector: 1 advisory, `bounce-easing` at `src/theme.css:299`. Maintenance font and colour settings were exercised end to end and still drive the tokens.

## Findings

**P1 (fixed 2026-12-09)**
1. **Focus ring removed on some fields.** `outline-none` with no replacement at `ScopeBar.tsx:142`, `InternalReports.tsx:16` (date fields), and the search inputs in `ClientHeader`, `PaymentDialog:226`, `ScopeBar:62`, `SpecialPrices:190`, `OrderDrawer:342`, `Prices:106`. The bare inputs sit inside a `field-control` label (which now shows a focus ring), but `ScopeBar:142` and the date fields are standalone. WCAG 2.4.7. Fix: use `field-control` on those. → `/impeccable polish`
2. **Field border contrast 2.65:1.** `field-control` border `#9aa0a4` on white is under the 3:1 needed for UI component boundaries (WCAG 1.4.11). Fix: darken to about `#80868b`. → `/impeccable polish`

**P2** (items 4 skip link, 5 touch targets, 6 chart contrast and 7 reduced motion fixed 2026-12-09; item 3, self-hosted fonts, fixed 2026-12-09 with bundled @fontsource-variable packages; dialog focus trapping verified broken and fixed 2026-12-09 via useFocusTrap in Overlay and ScanButton)
3. **Icons and fonts depend on Google's CDN** (`index.html:13-20`, Material Symbols and Overpass). A counter PC that loses internet shows icon names as text and falls back on fonts. Fix: self-host both in `public/` and precache in `sw.js`. → `/impeccable optimize`
4. **No skip-to-content link** and no evidence of dialog focus trapping beyond 6 `role="dialog"` uses (not verified). Keyboard users tab through the whole rail on every page. → `/impeccable harden`
5. **Undersized touch targets:** about 23 controls at `h-6` to `h-9` (e.g. `CatalogEditor.tsx:414-420`, `ProductEdit.tsx:265`, `ReadyNotifier.tsx:58`). Acceptable with a mouse; weak on a touch counter. → `/impeccable adapt`
6. **Chart non-text contrast:** the amber donut slice is 2.95:1 and the "previous period" bar `#c8cacc` is 1.64:1 against white. Every value is also written out, so nothing is lost, but the marks are faint. → `/impeccable colorize`
7. **Reduced motion is handled on 3 utilities only** (`theme.css:274-284`); other `transition`/`animate-*` uses do not check it. → `/impeccable animate`

**P3**
8. `Reports.tsx` is 1079 lines, over the 800-line ceiling; split report configs from renderers. → `/impeccable distill`
9. `--color-outline` on `surface-container-low` is 4.44:1 (just under 4.5). Darken the token slightly. → `/impeccable polish`
10. Bounce easing at `theme.css:299`. → `/impeccable animate`

## Systemic patterns
- Placeholder-style search inputs rely on a wrapping `<label>`; 147 labels versus 2 `htmlFor`, which is valid, but verify each icon-only control carries an `aria-label` (148 present).
- Hard-coded hexes remain only in canvas/3D (`Room3D`, `Builder`, `GeoPicker`), the colour presets, and print slips: acceptable.
- Text under 12px appears only in print slips and receipts: acceptable.

## Positive findings
- Text contrast passes: body 9.5:1, muted 5.1:1, white on brand 6.6:1, sign rail 6.6:1, amber warnings 6.1:1, error 6.5:1, all colour presets at least 4.9:1 with white text.
- Global `:focus-visible` ring in the brand colour; `lang` set; viewport set; one `<main>` landmark per screen; 12 live-region/alert uses; only 1 clickable `div`.
- All images carry `alt` (the 5 single-line grep hits were multi-line tags).
- 25 lazily loaded routes; the map library ships as its own 160 KB chunk; main bundle 357 KB; total assets 962 KB.
- Tokens drive everything, including live brand colour and font changes.

## Recommended order
1. **[P1] `/impeccable polish`**: restore focus styles on the standalone fields, darken the field border, nudge `--color-outline`.
2. **[P2] `/impeccable optimize`**: self-host Overpass and Material Symbols and precache them.
3. **[P2] `/impeccable harden`**: skip link, dialog focus trapping check.
4. **[P2] `/impeccable adapt`**: raise the 36px controls to 44px where touch is used.
5. **[P2] `/impeccable colorize`** and **`/impeccable animate`**: chart mark contrast, reduced-motion coverage.
6. **[P3] `/impeccable distill`**: split `Reports.tsx`.
7. Finish with `/impeccable polish`, then re-run `/impeccable audit` to see the score move.

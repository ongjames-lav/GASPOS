---
name: POINT7VEN Gas Station POS
description: A gas station counter POS styled as a highway guide-sign system, with a green shell, white keylines and fuel grades as exit tabs.
colors:
  brand: "#0a6b45"
  brand-dark: "#064d31"
  brand-hover: "#08583a"
  brand-tint: "#e6f2ec"
  brand-ink: "#9fe3bd"
  sign: "#0a4f36"
  sign-high: "#0d6045"
  sign-line: "rgb(255 255 255 / 0.28)"
  sign-ink: "#ffffff"
  sign-muted: "#bfdccd"
  surface: "#f6f6f5"
  surface-container-lowest: "#ffffff"
  surface-container-low: "#f1f1f0"
  surface-container: "#ebebea"
  surface-container-high: "#e4e4e3"
  surface-container-highest: "#dddddc"
  on-surface: "#1b1b1d"
  on-surface-variant: "#43464a"
  outline: "#6b6f73"
  outline-variant: "#c8cacc"
  amber-warn: "#c98a00"
  amber-tint: "#fff3bf"
  amber-ink: "#8a4b00"
  signal: "#f5c400"
  error: "#ba1a1a"
  error-container: "#ffdad6"
  on-error-container: "#93000a"
  grade-green: "#1f6f4a"
  grade-orange: "#a85f00"
  grade-blue: "#2c5f95"
  grade-brick: "#a3402b"
  grade-slate: "#55626f"
  grade-violet: "#6a4a8a"
  grade-olive: "#6f6f1a"
  grade-teal: "#1f7070"
typography:
  brand:
    fontFamily: "Overpass, ui-sans-serif, system-ui, sans-serif"
    fontSize: "24px"
    fontWeight: 800
    lineHeight: 1
    letterSpacing: "0.025em"
  headline:
    fontFamily: "Overpass, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1.125rem"
    fontWeight: 700
  title:
    fontFamily: "Overpass, ui-sans-serif, system-ui, sans-serif"
    fontSize: "17px"
    fontWeight: 700
    lineHeight: "24px"
  body:
    fontFamily: "Overpass, ui-sans-serif, system-ui, sans-serif"
    fontSize: "15px"
    fontWeight: 500
  label:
    fontFamily: "Overpass, ui-sans-serif, system-ui, sans-serif"
    fontSize: "13px"
    fontWeight: 700
    lineHeight: "20px"
  figure:
    fontFamily: "Overpass, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1.5rem"
    fontWeight: 600
    lineHeight: 1
    fontFeature: "'tnum' 1"
rounded:
  md: "6px"
  control: "8px"
  card: "10px"
  sheet: "12px"
  full: "9999px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "12px"
  lg: "16px"
  xl: "24px"
components:
  nav-item:
    textColor: "{colors.sign-muted}"
    rounded: "{rounded.control}"
    height: "44px"
    padding: "0 12px"
  nav-item-active:
    backgroundColor: "{colors.sign-ink}"
    textColor: "{colors.sign}"
    rounded: "{rounded.control}"
  nav-item-hover:
    backgroundColor: "{colors.sign-high}"
    textColor: "{colors.sign-ink}"
  header:
    backgroundColor: "{colors.sign}"
    textColor: "{colors.sign-ink}"
    height: "64px"
  button-primary:
    backgroundColor: "{colors.brand}"
    textColor: "{colors.sign-ink}"
    rounded: "{rounded.control}"
    height: "44px"
    padding: "0 16px"
  button-primary-hover:
    backgroundColor: "{colors.brand-hover}"
  button-primary-disabled:
    backgroundColor: "{colors.surface-container-high}"
    textColor: "{colors.outline}"
  grade-tab:
    textColor: "{colors.sign-ink}"
    rounded: "{rounded.md}"
    typography: "{typography.label}"
    padding: "0 8px"
  pump-tile:
    backgroundColor: "{colors.surface-container-lowest}"
    rounded: "{rounded.card}"
    padding: "16px"
  fuel-panel:
    backgroundColor: "{colors.surface-container-lowest}"
    rounded: "{rounded.card}"
    padding: "28px"
  low-fuel-alert:
    backgroundColor: "{colors.amber-tint}"
    textColor: "{colors.amber-ink}"
    rounded: "{rounded.card}"
    padding: "12px"
---

# Design System: POINT7VEN Gas Station POS

## Overview

**Creative North Star: "The Guide Sign"**

The station reads like a highway guide-sign system. A committed green shell (left rail and top header) carries white keylines and a reversed white active item, and fuel grades appear as coloured exit tabs. The work surface is a near-white neutral, quiet enough that the green shell and the grade colours are the only loud things on screen. It is built for a counter PC at 1366x768 where a cashier acts in one or two taps, and for managers reading tank levels and variances.

Density is operational: 44px controls (48px on coarse pointers), tabular figures for every money and volume, one sans family in a few weights. The look refuses the grey-with-one-accent POS default and the card-grid dashboard.

**Key Characteristics:**
- Green shell, white work surface; the shell colour derives from the business's chosen brand colour.
- Reversed (white-on-green to green-on-white) active state for navigation.
- Grade colour is a stable identity: the same fuel name is always the same colour, shown as a white-text tab.
- Tabular lining numerals for all figures; every graphic has its figures written beside it.
- Sign-panel radii: 6 to 12px, never pill-shaped controls.

## Colors

A deep highway green over a near-neutral grey-white, with a fixed set of eight muted grade colours and amber/red reserved for stock and error states.

### Primary
- **Highway Green** (`brand`): action colour on the light surface: primary buttons, links, focus outline, selected tints. Runtime value: set from the business's brand colour in settings; the hex here is the default.
- **Sign Green** (`sign`): the committed shell, used for the rail and header. At runtime it is the brand colour mixed 74% with black; `sign-high` (88%) is the hover and raised step.
- **Retroreflective White** (`sign-ink`, `sign-line`): text on the shell, the active item fill, and 28%-white keylines separating rail groups and the logo.
- **Sign Mist** (`sign-muted`): inactive text on the shell.
- **Brand Tint / Brand Ink** (`brand-tint`, `brand-ink`): 10% and 45% mixes of brand with white, for hover fills and callouts.

### Secondary
- **Grade palette** (`grade-green`, `grade-orange`, `grade-blue`, `grade-brick`, `grade-slate`, `grade-violet`, `grade-olive`, `grade-teal`): the exit-tab colours. Each reaches 4.5:1 against white. A grade name hashes to one of these, so the colour is consistent on pumps, tanks and sale lines.

### Tertiary
- **Warning Amber** (`amber-warn`, `amber-tint`, `amber-ink`): the shipped "low fuel" treatment (below 20% of tank) on alert panels, tank badges and fill bars.
- **Alert Red** (`error`, `error-container`, `on-error-container`): critical tank (below 10%), variances, validation errors.
- **Signal Yellow** (`signal`): declared in the theme as the intended low-fuel yellow; not yet consumed by any component (see drift).

### Neutral
- **Work Surface** (`surface`) with the `surface-container-*` ramp from white (`lowest`) through `highest`: page, panels, track backgrounds.
- **Ink** (`on-surface`, `on-surface-variant`): primary and secondary text. `outline` is muted text and borders; `outline-variant` is hairlines and inputs.

### Named Rules
**The Shell Is Green Rule.** Rail and header are always `sign`; the work surface is never green-filled. Green on the work surface appears only as an action or selection.
**The One Grade, One Colour Rule.** Grade colour is derived from the grade name through the shared function; never hand-pick a colour for a grade.
**The Never-Colour-Alone Rule.** Level and variance graphics always carry their numbers (percent, litres, difference) as text.

## Typography

**Display Font:** Overpass (with ui-sans-serif, system-ui)
**Body Font:** Overpass (same)
**Label/Mono Font:** Overpass with tabular numerals

**Character:** One wide, legible highway-signage sans. Hierarchy comes from weight (500 body, 600 to 700 titles, 800 wordmark), not from a second family. The interface and heading families remain per-business settings (Playfair, Georgia, Segoe UI, Arial, Verdana are selectable); Overpass is the default and the stored key `inter` maps to it.

### Hierarchy
- **Brand** (800, 24px, 1, +0.025em): the POINT7VEN wordmark in the rail, always Overpass regardless of heading setting.
- **Headline** (700, 18px): panel headings (h1/h2 are 700, h3 is 600 globally).
- **Title** (700, 17px, 24px): pump labels.
- **Body** (500, 15px): nav items and row text; secondary text 14px in `outline`.
- **Label** (700, 13px, 20px): grade tabs; 12px and 13px helper text.
- **Figure** (600, 24px, 1, tabular): tank litres and totals.

### Named Rules
**The Tabular Rule.** Every money, litre, percent and count uses `tnum` (tabular lining numerals) so columns align.

## Layout

A fixed left rail beside a flexible work column. The rail is 216px, collapsible to 76px on lg and up (state remembered), and a 280px (max 85vw) slide-in drawer below lg, opened by the header menu button. The header is sticky, 56px tall (64px from md), with station name left and user and account menu right, and an optional white search field. Content pages use 24px side padding (16px under 640px). Fuel tile grids use `repeat(auto-fill, minmax(11rem, 1fr))` with 12px gaps. Spacing runs in 4, 8, 12, 16, 24px steps. A `pos-short` variant (width at least 1024px and height at most 820px) switches Cashier and Customer Display to a fixed-height layout with independently scrolling panes. Print: the rail is hidden and the quotation is one A4 sheet with 14mm margins.

## Elevation & Depth

Mostly tonal: white panels on the near-white surface, separated by hairlines (`outline-variant` at 60%) and `surface-container` dividers. Shadows are ultra-diffused and rare.

### Shadow Vocabulary
- **Tile** (`box-shadow: 0 8px 30px rgba(0,0,0,0.04)`): main panels such as the fuel register.
- **Tile lift** (`0 16px 40px rgba(0,0,0,0.07)`): hover lift.
- **Sheet** (`0 20px 40px rgba(28,28,30,0.08)`): dialogs and drawers.
- **Action** (`0 6px 16px rgba(10,79,54,0.22)`): green-tinted shadow under primary actions.

### Named Rules
**The Diffused Rule.** Shadows are blurred, low-opacity and soft; no hard offset shadows.

## Shapes

Sign-panel geometry: squarer than a consumer app. Tailwind's rounded-lg/xl/2xl/3xl are remapped to 6/8/10/12px. Controls are 8px (`control`), cards and tiles 10px (`card`), sheets 12px (`sheet`), grade tabs 6px. Full-round is reserved for progress and level bars, dots and the tank body (a rounded-rect SVG). Borders are 1px hairlines; the focus ring is a 2px brand outline with 2px offset.

## Components

### Navigation
Rail items are 44px (48px on coarse pointers), 8px radius, 15px text, 22px leading icon. Default: Sign Mist text, weight 500. Hover: `sign-high` fill, white text. Active: white fill, Sign Green text, weight 700, filled icon (the reversed sign legend). Groups are separated by a 28%-white keyline. Settings and Collapse sit at the foot.

### Header
Sticky green bar, white text, bold station name at 16 to 18px with wide tracking, a white 48px-high search field with 8px radius on pages that search.

### Buttons
- **Shape:** 8px radius, 44 to 48px high.
- **Primary:** Highway Green fill, white 14px semibold text, `brand-hover` on hover; disabled becomes `surface-container-high` with `outline` text.
- **Ghost:** text-only brand text with `brand-tint` hover (for example Refresh).

### Grade Tab (signature)
The exit tab: a 6px-radius chip, 13px bold white text on the grade colour. It appears identically on pump tiles, tank gauges, and low-fuel rows.

### Pump Tile (signature)
White 10px-radius tile with a hairline border and brand border plus tint on hover. Holds the pump label (17px bold) with a drawn dispenser icon (grade-coloured header band, first letter in the window), the grade tab, the unit price in tabular figures, and a thin tank-level bar (green, amber below 20%, red below 10%) with its percent.

### Tank Gauge
Vertical rounded tank filled to book level in the grade colour, 25/50/75 ticks, a dip marker triangle, and Low/Critical badges, with litres, percent and dip difference written beside it.

### Low-Fuel Alert
Role-alert panel, 10px+ radius, amber tint with amber border at 20%, red-tinted at critical. Lists grade tab, code, level bar and litres and percent.

### Cards / Containers
White, 10px radius, 20 to 28px padding, Tile shadow, hairline dividers inside.

### Inputs / Fields
8px radius, 1px `outline-variant` border, white fill; focus shows the 2px brand outline.

## Do's and Don'ts

### Do:
- **Do** keep the shell in `sign` green and reverse the active nav item to white fill with green text.
- **Do** render every grade through the shared grade-colour function and the grade tab.
- **Do** use `tnum` on all figures and write numbers beside any level or variance graphic.
- **Do** keep radii within 6 to 12px and shadows diffused.
- **Do** derive shell and action greens from the runtime brand colour rather than hard-coding hexes.

### Don't:
- **Don't** fill the work surface with green or use the brand colour as a decorative wash.
- **Don't** use pill-shaped controls or hard offset shadows.
- **Don't** introduce a second display family into the default theme; weight carries hierarchy.
- **Don't** hand-pick colours for a grade or signal state by hex in a component; use the tokens.

## Not canonized (defects the build carries)
- Icons are Material Symbols glyph-font icons (`Icon`), a craft-floor refusal; recorded as a defect, not a rule for new surfaces.

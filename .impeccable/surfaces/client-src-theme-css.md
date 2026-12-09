---
version: 1
slug: "client-src-theme-css"
primary_target: "client/src/theme.css"
related_targets: []
---

# Surface brief: POINT7VEN whole system (Operate)

Scope: every screen of the gas station POS client (register, overview, shifts, maintenance, reports). Visitor mode: Operate.
Audience and task: cashiers at a counter PC (1366x768) recording fuel and taking payment; managers reconciling shifts, tanks and prices.
Constraint: features, data and flows unchanged; printed slips unchanged; heading font stays a per-business setting.

## Direction contract

THESIS: The station reads like a highway guide sign system: a committed green shell, white keylines, and fuel grades as exit tabs. It refuses the grey-with-one-accent POS default and the card-grid dashboard look.
OWN-WORLD: Highway green shell (rail and header), white retroreflective keylines on active items, near-white work surface, safety yellow reserved for alerts and low stock, grade colours as exit-tab chips. One wide legible sans in two weights; tabular figures everywhere; square-ish 8px radii like sign panels.
STORY: The cashier sees pumps and the open sale at once and acts in one or two taps; the manager sees tank levels and variances before they cost money.
FIRST VIEWPORT: Left green rail (Fuel, Sales, Shifts, Reports, Maintenance) 232px, green header with station name and user; work area with pump exit tabs and ready-to-sell queue left, current sale panel right; low-fuel strip below the pumps.
FORM: assigned candidate 7 of my grounded list, highway guide sign; seed:539b559f5b5070d7.
FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance

# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Cashiers working at a fixed counter PC or touchscreen (about 1366x768) at a Philippine gas station, serving customers all day. Managers, supervisors and the owner use the same app for shift close, tank stock, fuel receiving, prices, users and BIR reports, at a desk or on a phone.

## Product Purpose

POINT7VEN is a point of sale for a fuel forecourt plus convenience shop. It records fuel dispensed at pumps (manually today, from a PTS-2 pump controller later), turns it into sales with cash, card, GCash and Maya payment, prints BIR-style invoices, and reconciles pump meters, tank stock and till cash per shift. Success: a cashier completes a fuel sale quickly without errors, and a manager can trust the shift close and tank figures.

## Positioning

Built around the forecourt's two-layer cash model: one station fuel shift owns pump and tank reconciliation, while up to four cashier tills own cash. Generic retail POS does not model nozzles, tanks, dips or controller events.

## Operating Context

Counter PC at 1366x768, shared by several cashiers on shifts. Fuel is recorded per pump position, priced from the grade's price history, then attached to a sale. Printed slips and invoices (sales invoice, deposit, delivery receipt, X and Z readings) are part of the workflow. Currency is Philippine peso.

## Capabilities and Constraints

Existing features and flows stay as they are: fuel register, till and station shifts, payment, returns, invoice customers, fuel reconciliation, fuel inventory and receiving, pumps and nozzles, prices, shop products, users and roles, BIR reports, PTS-2 monitoring. The API serializes enums as strings. The heading font is a per-business setting in Maintenance. Printed slips intentionally use uppercase and are out of scope. Fiscal fields (TIN, PTU, machine number) are still placeholders.

## Brand Commitments

The product name POINT7VEN stays. The current forest green and neutral grey look is not binding; the user asked for a visual identity made for a gas station.

## Evidence on Hand

No real customer content, photos or logo file beyond the wordmark text. Demo data lives in data/Seed-GasStationDemo.sql. Do not invent customer names, awards or statistics.

## Product Principles

1. The cashier's main job (record fuel, take payment) is always one or two taps away and never hidden behind decoration.
2. Fuel is physical: tanks, pumps and grades are shown as things with levels and colours, not only as text rows.
3. Numbers must align and read exactly: liters, pesos and variances use tabular figures and consistent formats.
4. Warnings (low tank, meter variance, open exceptions) are visible before they cost money.

## Accessibility & Inclusion

Counter use under bright daylight and shop lighting: high contrast text, large touch targets, never colour alone for status.

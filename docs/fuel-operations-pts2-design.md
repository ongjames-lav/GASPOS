# POINT7VEN fuel operations and PTS-2 readiness

## Understanding and operating assumptions

- Build gas-station workflows in the standalone `D:\gasPOS` application, using its existing C#, ASP.NET Core, EF Core, and MSSQL architecture. `D:\retailPOS` remains a read-only reference.
- Preserve POINT7VEN branding, the Maintenance navigation, the existing manual register flow, and current invoice, tax, user, and permission behavior where it remains valid.
- Support up to five stations, four concurrent tills per station, and 20 nozzles per station. Cashier writes require central connectivity.
- One station shift owns physical fuel and nozzle reconciliation. Multiple independent till sessions own tender and cashier accountability.
- Until a real PTS-2 is available, use an isolated simulator and make no claim of hardware acceptance.
- PTS-2 starts in monitoring mode. Pump commands, fleet credit, and prepay remain deferred.

## Decision log

| Decision | Alternatives considered | Decision and rationale |
|---|---|---|
| Fuel movement source | Post both individual transactions and cumulative totals, or choose a single source | Each completed fueling event posts physical stock once. Cumulative nozzle totals are reconciliation evidence only, so totals cannot double-deplete stock. |
| Fuel claim settlement | Release on first payment, or keep it linked to the sale | Keep a fueling assigned through partial payment and until its sale is fully settled. The order balance remains authoritative for mixed sales. |
| Canceled sales and refunds | Reuse every canceled fueling, or preserve paid fueling | Canceling an unpaid order releases its claim. Any fueling on an order with a payment stays linked for reviewed refund/exception handling. A financial refund does not reverse a physical dispense. |
| Legacy shift migration | Rewrite old payment references or preserve their keys | Retain every legacy Shift ID and payment/return link. Each historical shift maps to a till session and a synthesized station shift, preserving the old record's meaning. New station shifts may contain several till sessions. |
| Manual dip input | Store an unconverted level as inventory, or store calibrated liters | Reconciliation compares measured liters. Record the operator's measured volume from the tank's calibration chart or calibrated stick, plus the raw measurement/provenance when entered. A measurement never silently changes stock. |
| Tank and nozzle evidence | Treat device readings as posted inventory or review evidence | Controller transactions are movement candidates; cumulative nozzle totals and tank-delivery observations are evidence to reconcile or match. A supplier receipt posts once only after supervisor approval. |
| Fallback and recovery | Allow untracked manual entry or block all work during a device outage | A supervisor explicitly enables manual entry for affected monitored nozzles with a reason. Recovered events are matched against manual entries. Ambiguous matches require review. |
| Connector trust | Browser-held device credentials or server-side connector credentials | The station connector stores controller credentials locally and authenticates to only its assigned station at the central API. Acknowledgment follows central commit. |
| Deployment migration | Rewrite history in place or additive upgrade with a cutover mapping | Use idempotent additive SQL compatible with the supported SQL Server dialect, and keep legacy IDs. Back up and quiesce the station before cutover; inventory opens at an approved measured boundary. |
| Simulator claims | Treat simulated events as proof of controller compatibility or separate the acceptance gates | Simulator verifies software protocol handling, retries, and reconciliation. Actual controller authentication, mapping, units, timestamps, and gauge behavior require hardware acceptance. |

## Independent design review

- **Skeptic / Challenger:** accepted objections about double-counting, release after cancellation, refund versus physical return, measured volume basis, tolerance visibility, and legacy migration. The decisions above resolve those risks.
- **Constraint Guardian:** approved with database-enforced idempotency, station-scoped connector authorization, per-tenant idempotent upgrades, SQL Server compatibility, protected migration, and durable acknowledged queue guardrails.
- **User Advocate:** approved with separate station-shift and till actions, visible fuel status/source, reviewable recovery matches and receiving differences, and prior-shift balances available during handover.
- **Integrator / Arbiter:** **APPROVED**. Reviewer objections are accepted as implementation guardrails within the user's approved scope.

## Implementation sequence

1. Repair fuel claim lifecycle and settlement under concurrent tills. Add station shifts while preserving legacy shift/payment keys.
2. Add tanks, approved opening measurements, supplier receipts, dips, and an append-only fuel movement ledger.
3. Add meter/tank/till reconciliation, price history, exception handling, supervisor approval, and handover snapshots.
4. Add a versioned PTS-2 monitoring adapter, durable station queue, authenticated central ingestion and acknowledgments, simulator, and recovery matching.
5. Gate real-device acceptance on installed controller and compatible station equipment.

## Acceptance boundaries

- Concurrent attempts cannot claim or settle the same fuel event twice.
- Partial/mixed payment, cancellation, refund, and post-handover payment keep physical and financial records distinct.
- Receipts and controller observations are idempotent and never silently alter measured stock.
- Delayed, duplicate, and unordered device events survive connector restart and central interruption without double-posting.
- Cross-station access is denied, exceptions are attributable, and historic invoice/payment/shift references remain intact.
- Database backups and restoration, tenant upgrades, and agreed throughput are checked before rollout.
- No device-free check is described as real PTS-2 hardware verification.

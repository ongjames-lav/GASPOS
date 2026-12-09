# Gas station POS research and build plan

23 November 2026

## Recommendation

Build a **standalone gas station POS in `D:\gasPOS`** with its own code, database, settings and deployment. Start with an attended Philippine station, one site and one cashier register. The first version records what the attendant dispensed, collects payment, prints a demo transaction slip and shows any difference at shift close. Connect one supported forecourt controller at a pilot station after validating the manual workflow.

The Philippine market and attended-station workflow are planning assumptions based on the existing retail project. Manual postpay is the starting workflow for the prototype. Confirm the pilot station's actual order of fueling and payment before finalizing its operating procedures.

## What existing systems do

| Benchmark | Published capabilities | What to take from it |
| --- | --- | --- |
| Invenco Passport | Fuel by position with configurable prepay and postpay. Fuel can be purchased while scanning merchandise. | Let the cashier identify a fuel sale by pump position and take one payment for fuel and store goods. [Invenco fuel purchasing walkthrough](https://www.invenco.com/us/en/resources/passport-tips-and-tricks/fuel-purchasing) |
| Verifone Commander | Connects the register, site controller, payment processing, fleet payments and site management. | Treat the cashier application, forecourt control and payment acceptance as distinct integrations. [Verifone Commander](https://www.verifone.com/en-us/commander/home) |
| NCR Voyix Convenience & Fuel | Advertises edge operation and integration with fuel controllers, dispensers and price signs. | Keep the checkout service and station data on site so a WAN outage can leave local operations available. [NCR Voyix POS](https://www.ncr.com/platform/retail-applications/checkout/point-of-sale) |
| BitPOS Fuel Station | Advertises dispenser integration, totalizer-to-sales reconciliation, automatic tank gauging and multi-station monitoring. | Benchmark the actual shift-close workflow locally. Show where every liter and payment went, including exceptions. [BitPOS gas station solution](https://bitpos-gas-station.bitpos.pro/) · [BitPOS fuel station overview](https://bitpos.pro/) |
| Petro-C | Advertises live pump monitoring, prepay, tank monitoring and fleet controls by fuel type, site, time and spending limits. | Treat fleet credit and automatic tank monitoring as distinct paid capabilities to validate after checkout and reconciliation. [Petro Data Systems](https://www.petrodatasystems.com/) |

Vendor pages establish advertised capabilities. Commercial terms, local support, supported controller firmware and access to integration documentation need a quote or written confirmation for the pilot.

## Retail POS design reference

The source and design in `D:\retailPOS` at commit `7fa7954` are read-only references. The standalone register adopts the forest-green palette, two-pane register, barcode entry and rounded controls. The current application uses ASP.NET Core 10, EF Core, SQL Server, and React. It adapts the Retail POS authentication, Maintenance and reporting components under `D:\gasPOS` with their own configuration and data. The first Node.js and SQLite prototype remains an archive. [Retail POS design](D:/retailPOS/DESIGN.md) · [Retail register](D:/retailPOS/web/src/screens/Register.tsx)

| Retail workflow | Standalone gas POS design |
| --- | --- |
| Register and barcode cart | Add a dedicated fuel pump panel and a queue of completed deliveries. Attach a chosen delivery to the same sale as scanned convenience-store goods. [Register](D:/retailPOS/web/src/screens/Register.tsx) |
| Staff, permissions and audit journal | Plan station-specific roles and audit history for fuel price changes, manual dispense corrections and reconciliation approvals before live use. [Permissions](D:/retailPOS/api/Auth/Permissions.cs) |
| Tender recording and receipt numbering | Record payment against the sale and use stable request references to handle retries. Keep external terminal payment references with the transaction. Add integrated authorization, capture and refunds with a provider later. [Payment workflow reference](D:/retailPOS/api/Endpoints/PosEndpoints.cs:68) |
| Till and shift reports | Track cash float and count alongside fuel meter variance. Start with one register and introduce terminal-level tills for a multi-register rollout. [Till workflow reference](D:/retailPOS/api/Endpoints/TillEndpoints.cs:24) |
| Connectivity visibility | Show whether the station API is reachable. Persist station checkout on the local service and database. [Retail connectivity reference](D:/retailPOS/web/src/offline.ts:4) |

**Fuel measurement is a first-class record.** Store measured liters, the price per liter at the time of sale, and the dispenser amount in a dedicated delivery record linked to the sale. The prototype uses integer milliliters and centavos and keeps merchandise quantities as whole units. Verify the scale and rounding against the selected hardware before live integration. Use the captured fuel amount consistently at checkout and in reports.

Keep the original physical delivery and captured price when adding financial reversals or promotions. A change to the money collected leaves the record of liters dispensed intact.

## Day-one workflow

1. **Open the shift.** Record opening cash and the station's opening cumulative meter readings, called totalizers, for the applicable nozzles or metering channels.
2. **Record the fuel delivery.** In manual mode, the cashier keys the pump position and nozzle, grade, liters and amount from the dispenser. The POS validates those values against the applicable per-liter price and the station's rounding rules. A discrepancy goes to an exception for review. When integrated, the controller supplies the completed delivery. Record its source, time, price and external reference.
3. **Take payment.** Add a completed delivery to the register, optionally scan merchandise, and settle the cart through the shared tender flow. Use cash and tenders taken on an external terminal at first, with the required payment references. Issue the invoice with the grade, liters, price per liter, fuel line amount, merchandise and applicable tax details.
4. **Handle unresolved deliveries.** Show unpaid, disputed, refunded and approved non-sale deliveries separately in the cashier or manager queue. A cash refund or void changes the financial record. A meter test or calibration draw uses a separately identified physical movement, with any returned fuel represented in the tank ledger under the station's procedure.
5. **Close the shift.** Compare closing minus opening totalizers with recorded dispensing for the same period, including unpaid deliveries and documented non-sale draws. Separately compare recorded payments against counted cash and terminal settlement totals. Carry open deliveries across the shift boundary visibly, with the original dispense time and the later payment time.

**Example.** A dispenser delivers 10.375 L of diesel at ₱60.00/L for ₱622.50. A ₱25.00 store item brings the checkout to ₱647.50. The invoice carries both lines, the meter reconciliation counts 10.375 L, and the till records ₱647.50 if the customer pays entirely in cash.

Tank reconciliation is a third check. Compare measured closing stock with expected stock built from opening stock, verified deliveries, recorded dispensing and approved movements. Keep the measurement basis consistent across readings. Show stock variance by tank separately from the till's cash variance and the nozzle meter variance. Automatic tank gauge readings can replace manual entry later. [Veeder-Root tank inventory reconciliation](https://www.veeder.com/us/automatic-tank-gauging-products/tls-450plus-automatic-tank-gauge/tls-450plus-feature-enhancements/business-inventory-reconciliation-bir-tls-450plus-console)

For **prepay**, keep the payment or card authorization, the fuel preset and the final delivery as distinct records. For example, a ₱1,000 preset with a ₱780 final delivery leaves ₱220 to return for a cash deposit. For an integrated card terminal, capture the delivered amount and handle the unused authorization through the acquirer's supported workflow. An uncertain authorization or capture result stays open for reconciliation before a retry. Confirm the timing and document type for deposits and final invoicing with the pilot's fiscal adviser. [Adyen point-of-sale preauthorization](https://docs.adyen.com/point-of-sale/pre-authorisation) · [Adyen capture workflow](https://docs.adyen.com/point-of-sale/capturing-payments)

## Architecture and hardware

```text
Cashier register on station LAN
            │
       C# Station API ─── Station SQL Server database
            │
   Forecourt adapter ── Manual or simulated deliveries for the prototype
            │
   Vendor-supported local controller ── Dispensers at the pilot site

   Optional integrations ── Payment terminal, tank gauge and head-office reporting
```

- **Station API and database.** Persist equipment mapping, fuel grade, effective-dated price, completed dispense, payment link, meter readings, tank movements and reconciliation exceptions. Keep the source of manual and controller records visible. Publish independent status for station API, controller and payment connectivity.
- **Controller adapter.** Use the same internal delivery format for manual, simulator and live data. In live mode, use a stable controller transaction identity within the vendor's defined scope. On reconnect, recover through the controller's supported history or status query. Deduplicate delivery import and invoice settlement, and prevent two registers from claiming the same sale. A controller timeout creates an unresolved operation for review or status lookup before any retry.
- **Pilot hardware.** Ask the installer for the exact dispenser make, model, electronics and firmware, the existing controller, nozzle-to-grade-to-tank mappings, terminal/acquirer, gauge model, SDK or API access terms, a bench test option, and local installation/support costs. DOMS PSS 5000 is one regional option to investigate after collecting those details. IFSF documents interfaces for controllers, dispensers, gauges and price signs. Matching the deployed equipment and vendor-supported interface determines the integration. Keep emergency controls and dispenser safety functions with the installed equipment and qualified installer. [Gilbarco Southeast Asia DOMS PSS 5000](https://www.gilbarco.com/sea/products/forecourt-automation/pss-5000) · [IFSF forecourt standards](https://ifsf.org/our-work/ifsf-standards/forecourt-standards/)
- **Payment acceptance.** Use a payment terminal or provider integration that handles card data. Store the approved transaction reference and amount needed for settlement. Confirm which offline payment options the provider allows and who handles reversals, refunds and batch settlement. [PCI SSC point-to-point encryption](https://www.pcisecuritystandards.org/standards/point-to-point-encryption-p2pe/)

## Philippine pilot requirements

- **BIR system registration and invoicing.** BIR RMO 24-2023 sets accreditation procedures for POS and similar systems. Confirm the pilot operator's applicable system accreditation, registration or permit route and invoice format with its Revenue District Office before issuing live fiscal documents. The local prototype prints labeled demo slips. [BIR RMO 24-2023 digest](https://bir-cdn.bir.gov.ph/local/pdf/RMO%20No.%2024-2023%20Digest%20FINAL.pdf) · [BIR invoicing clarification](https://bir-cdn.bir.gov.ph/BIR/pdf/RMC%20No.%2077-2024.pdf)
- **Electronic invoices.** BIR RMC 98-2026 gives the covered non-micro taxpayers identified in the circular until December 31, 2026 for electronic invoice issuance. The circular treats issuance and electronic sales reporting as separate obligations and describes structured data and digital issuance requirements. Confirm the actual operator's coverage, including its accounting setup. [BIR RMC 98-2026 digest](https://bir-cdn.bir.gov.ph/BIR/pdf/RMC%20No.%2098-2026%20Digest.pdf) · [BIR RR 26-2025 digest](https://bir-cdn.bir.gov.ph/BIR/pdf/RR%20No.%2026-2025%20Digest.pdf)
- **Fuel price and measurement.** Keep a dated, audited grade price history with effective times and retain the sold price on each transaction. Compare the register's effective price with the actual pump price and, where applicable, the price sign. Confirm the station's measurement, calibration and recordkeeping obligations with the operator and installer. [DOE fuel pricing compliance notice](https://doe.gov.ph/news/press-releases/3356719--doe-orders-strict-compliance-with-fuel-pricing-rules-intensifies-monitoring-nationwide) · [DOE downstream oil compendium](https://doe.gov.ph/sites/default/files/pdf/issuances/compedium_volume_3_downstream.pdf)

## Implementation order and acceptance checks

| Stage | Deliverable | Sign-off |
| --- | --- | --- |
| 1. Station demo | Local database, demo pumps and grades, manual fuel postpay, mixed checkout, printable demo slip, meter readings and reconciliation report. | A fractional-liter sale with a store item settles once, appears on the slip and ties to a complete shift. A merchandise-only cart can also settle. |
| 2. Read-only controller pilot | Connect one vendor-supported controller in a test or shadow deployment. Import completed deliveries and compare them with the station's existing register and meter records. | Replay, duplicate input, restart, connection loss, final amounts and shift handoff produce traceable results. Compare variance against agreed meter, rounding and timing tolerances. |
| 3. Assisted automation | Enable vendor-supported pump presets and prepay if required by the operator. Add integrated payment only after terminal and acquirer support is confirmed. | Verify full and partial dispense, no dispense, unused cash, card capture/refund, price changes and timeouts on the vendor's test setup. Obtain operator and installer sign-off before live use. |
| 4. Back office | Add tank gauge import, fuel delivery reconciliation, fleet accounts and multi-station reporting in the order supported by pilot demand. | Managers reconcile a delivery and closing tank stock. Fleet charge, limits and billing are tested with an actual customer workflow before rollout. |

For a commercial pilot, measure cashier time to close a shift, unmatched deliveries, explained versus unexplained meter variance and time spent resolving exceptions. Ask for separate quotes for hardware, installation, integration access and ongoing support. Those costs determine whether manual reconciliation, a read-only retrofit or full automation is the best fit for the first customer.

The [local Gas POS](./README.md) implements **manual fuel postpay, merchandise checkout, station maintenance and shift reconciliation**. The BIR report area uses the sales records from the common register settlement. The next hardware decision depends on the pilot station's controller and dispenser details. Live station operation, hardware compatibility, fiscal approval, and third-party integrations require pilot validation.

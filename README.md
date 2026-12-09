# Gas Station POS

A standalone station register built with ASP.NET Core 10, Entity Framework Core, SQL Server, React, Vite, and Tailwind. Gas POS uses a separate `GasPos` database and its own accounts. The Retail POS source was the reference for the sign-in, Maintenance, checkout, and reporting workflows.

## Run locally

Start SQL Server Express. The default database connection uses Windows Authentication on `localhost\SQLEXPRESS`. Set `ConnectionStrings__GasPos` to override the connection. Configured database names must be `GasPos` or start with `GasPos_`.

If the build is already available, run this in PowerShell and open [Gas Station POS](http://127.0.0.1:5176).

```powershell
Set-Location -LiteralPath 'D:\gasPOS'
.\Start-GasPos.ps1
```

On an empty database, add `-FirstRun` to choose the local admin password and four-digit PIN. On an existing database, use the Gas POS account already created there.

To rebuild, use Node 22.19 or later and the .NET 10 SDK. The command below uses the workspace SDK installed in `.dotnet`. Use `dotnet` in its place if you installed the SDK system-wide.

```powershell
npm.cmd --prefix client ci
npm.cmd --prefix client run build
.\.dotnet\dotnet.exe build .\api\IlawAtbp.Api.csproj
```

The earlier SQLite demo is kept as a prototype. Its database is archived under `D:\gasPOS\data\archive`. The SQL Server app starts with a separate account and a new station, with no transactions copied from the demo.

## Set up a station

1. Under **Maintenance → Business profile**, confirm the business name, VAT registration, tax setup, and business time zone. **Maintenance → Invoice** holds TIN-related invoice settings and the terminal's PTU, MIN, and serial number.
2. Under **Maintenance → Units of measure**, maintain merchandise units such as Piece and Box. Fuel uses Liter. In **Products**, create merchandise with its unit, barcode, selling price, tax class, and inventory settings.
3. Under **Maintenance → Fuel grades**, set up Diesel, Regular, or Premium with their prices per liter. Use **Pumps and nozzles** to link every metering position to its grade.
4. Under **Maintenance → Users** and **Roles and permissions**, create the station's staff and choose what each role can do. **Modules** controls merchandise checkout. The station's geofence is configured under the branch settings.
5. Open the till and enter its cash float and each pump's opening meter. Record a completed delivery, add it to the sale, and take payment. At till close, enter counted cash and the closing meter readings. **Reports → Fuel reconciliation** shows the physical variance and outstanding deliveries.

Cashiers land at **Fuel register**. Station administrators land at **Station overview**, where they can review today's fuel volume, sales, and shift status. **Maintenance → Typography** saves separate font selections for titles and for labels and interface text.

For a smoke sale, set Diesel at ₱60/L and record 10.375 L for ₱622.50. Add a ₱25 product. Against ₱650 cash, the resulting ₱647.50 sale gives ₱2.50 change.

## Reports and integrations

- **Reports → BIR** contains sales invoices, daily and BIR sales summaries, and the electronic journal with its text export. The till and end-of-day flows produce X and Z readings. Use an isolated `GasPos_Test` database for sample transactions. Station-specific accreditation and the applicable registration or invoicing route must be reviewed with the operator's RDO before live fiscal use. [BIR RMO 24-2023](https://bir-cdn.bir.gov.ph/local/pdf/RMO%20No.%2024-2023.pdf)
- **Maintenance → Employee licensing** starts in Report only. Configure `Licensing__BusinessKey`, `Licensing__Url`, and `Licensing__Token` through server-side settings, then map the portal's client ID. Portal tokens belong in local configuration or the process environment. A verified administrator seat is required to turn on enforcement.
- Checkout supports manual fuel entry and recording payments taken through an external terminal. Physical pump and tank-gauge connections, pump presets and prepay, automatic payment capture, fleet credit, and live BIR submission still require separate implementation and pilot validation. See the [research and build plan](./GAS-STATION-POS-RESEARCH.md).

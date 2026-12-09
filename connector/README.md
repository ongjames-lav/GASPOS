# POINT7VEN PTS-2 station connector

This is the station-side C# monitoring connector and normalized adapter boundary. It holds a durable, bounded local event queue and retries until the central API acknowledges each event. The connector sends only the controller code and station key assigned to its branch. A local adapter submits normalized events to `POST /v1/events` on loopback using `X-Adapter-Key`.

## Device-free simulator

```powershell
$env:DOTNET_CLI_HOME = 'D:\gasPOS\.dotnet'
dotnet run --project .\connector\GasPos.Pts2Connector.csproj -- --simulate
```

The simulator writes to `connector\bin\Debug\net10.0\simulator-data\<run>` and does not read station credentials, connect to the central API, or add events to station records.

## Station run configuration

Set these variables in a protected service environment. Do not put the controller key in source control or in the connector's event queue.

- `GASPOS_CENTRAL_API`: central POINT7VEN URL. HTTPS is required outside localhost development.
- `GASPOS_CONTROLLER_CODE`: controller identifier registered under Maintenance → PTS-2 monitoring.
- `GASPOS_STATION_KEY`: the one-time key displayed when that controller is registered.
- `GASPOS_LOCAL_ADAPTER_KEY`: at least 32 random characters shared with the local adapter.
- `GASPOS_CONNECTOR_URL`: optional local listener URL, default `http://127.0.0.1:5190`.
- `GASPOS_CONNECTOR_QUEUE`: optional durable queue file location. Restrict its directory to the station service account.

The listener exposes `/health` and `/v1/events`. The event queue is stored atomically to disk. Event keys deduplicate locally and again in SQL Server. Failed uploads use exponential retry and remain queued across process restarts. Central cashier checkout remains online-only.

## PTS-2 hardware boundary

`Pts2AdapterV1` validates the versioned `pts2.normalized.v1` event contract and the central API accepts completed fuel, nozzle totals, pump status, tank measurements, delivery observations and equipment alerts. The currently available package does not contain a licensed Technotrade SDK, controller credentials, or hardware. A device-specific SDK bridge must translate the official controller/SDK objects to `NormalizedEvent` and post them to the local listener. Do not infer hardware acceptance from the simulator. Commissioning with the installed PTS-2, pump wiring, mapping identities, timestamps, units and reconnection behavior remains a separate acceptance step.

The PTS-2 supports remote JSON communication and monitoring through the manufacturer's controller and SDK. Consult Technotrade's [PTS-2 product documentation](https://www.technotrade.ua/pts2-forecourt-controller.html) and [technical guide](https://www.technotrade.ua/View/DownloadFile?fileName=PTS-2-forecourt-controller-technical-guide.pdf) for the exact controller configuration and licensed integration SDK.

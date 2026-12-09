using System.Text.Json;

namespace GasPos.Pts2Connector;

public static class Simulator
{
    public static async Task RunAsync()
    {
        var run = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        var directory = Path.Combine(AppContext.BaseDirectory, "simulator-data", run);
        var queue = new QueueStore(Path.Combine(directory, "events.json"));
        var adapter = new Pts2AdapterV1();
        var now = DateTime.UtcNow;
        NormalizedEvent[] events =
        [
            Event("sim-pump-001", "pump.status", "PUMP-01", now, null, null, null, null, "Ready", new { simulator = true, state = "Ready" }),
            Event("sim-total-001", "nozzle.total", "NOZZLE-01A", now, null, null, null, 1250.500m, null, new { simulator = true, totalUnit = "L" }),
            Event("sim-fuel-001", "fuel.completed", "NOZZLE-01A", now, 18.250m, 62.500m, 1140.63m, 1268.750m, null, new { simulator = true, vehicle = "SAMPLE" }),
            Event("sim-tank-001", "tank.measurement", "TANK-01", now, 12450.125m, null, null, null, null, new { simulator = true, levelUnit = "L" }),
            Event("sim-delivery-001", "tank.delivery.observation", "TANK-01", now, 8000m, null, null, null, "Observed", new { simulator = true, source = "demo" }),
            Event("sim-alert-001", "equipment.alert", "PUMP-01", now, null, null, null, null, "Sample alarm", new { simulator = true, alarmCode = "DEMO-01" }),
        ];
        foreach (var item in events) await queue.EnqueueAsync(item, adapter);
        await queue.EnqueueAsync(events[1], adapter); // Same idempotency key: the isolated spool should not store it twice.

        Console.WriteLine("PTS-2 simulator finished.");
        Console.WriteLine($"Created {events.Length} normalized sample events in: {directory}");
        Console.WriteLine($"Queued {await queue.CountAsync()} distinct events; duplicate replay was ignored locally.");
        Console.WriteLine("No network request was made. This simulator cannot write to operational station records.");
    }

    private static NormalizedEvent Event(string key, string type, string equipment, DateTime at, decimal? liters,
        decimal? price, decimal? amount, decimal? total, string? status, object data) =>
        new(key, type, equipment, at, liters, price, amount, total, status, JsonSerializer.SerializeToElement(data));
}

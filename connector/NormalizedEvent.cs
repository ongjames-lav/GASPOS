using System.Text.Json;

namespace GasPos.Pts2Connector;

public sealed record NormalizedEvent(
    string EventKey,
    string EventType,
    string EquipmentKey,
    DateTime DeviceAt,
    decimal? Liters,
    decimal? PricePerLiter,
    decimal? Amount,
    decimal? CumulativeLiters,
    string? Status,
    JsonElement Data);

public sealed record QueueItem
{
    public required NormalizedEvent Event { get; init; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public string? LastError { get; set; }
}

public sealed class Pts2AdapterV1
{
    public const string Version = "pts2.normalized.v1";
    private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        "fuel.completed", "nozzle.total", "pump.status", "tank.measurement", "tank.delivery.observation", "equipment.alert",
    };

    public NormalizedEvent Validate(NormalizedEvent input)
    {
        if (string.IsNullOrWhiteSpace(input.EventKey) || input.EventKey.Length > 120)
            throw new ArgumentException("Event key must be 1 to 120 characters.");
        if (!Types.Contains(input.EventType)) throw new ArgumentException($"Unsupported normalized event type: {input.EventType}.");
        if (string.IsNullOrWhiteSpace(input.EquipmentKey) || input.EquipmentKey.Length > 80)
            throw new ArgumentException("Equipment key must be 1 to 80 characters.");
        if (input.DeviceAt.Kind == DateTimeKind.Unspecified)
            throw new ArgumentException("DeviceAt must include an explicit UTC offset or Z suffix.");
        if (input.Liters is { } liters && (liters < 0 || decimal.Round(liters, 3) != liters))
            throw new ArgumentException("Liters must be a non-negative three-decimal value.");
        if (input.CumulativeLiters is { } total && (total < 0 || decimal.Round(total, 3) != total))
            throw new ArgumentException("Cumulative liters must be a non-negative three-decimal value.");
        if (input.PricePerLiter is { } price && (price <= 0 || decimal.Round(price, 3) != price))
            throw new ArgumentException("Price per liter must be a positive three-decimal value.");
        if (input.Amount is { } amount && (amount <= 0 || decimal.Round(amount, 2) != amount))
            throw new ArgumentException("Amount must be a positive two-decimal value.");
        return input with { DeviceAt = input.DeviceAt.ToUniversalTime() };
    }
}

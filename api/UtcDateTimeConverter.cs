using System.Text.Json;
using System.Text.Json.Serialization;

namespace IlawAtbp.Api;

/// <summary>
/// SQL Server's datetime2 carries no offset, so EF hands back DateTimeKind.Unspecified and
/// System.Text.Json writes the value without a "Z". A browser then reads 00:54 UTC as 00:54
/// local. Everything this API stores is UTC, so state that on the wire and on the way back in.
/// </summary>
public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetDateTime();

        return value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        var utc = value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();

        writer.WriteStringValue(utc);
    }
}

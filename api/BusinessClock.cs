namespace IlawAtbp.Api;

/// <summary>
/// Day and month boundaries in the business's own time zone (from settings), returned as
/// half-open UTC ranges. Daylight saving is handled by the zone itself.
/// </summary>
public sealed class BusinessClock(TimeZoneInfo zone)
{
    public static BusinessClock For(BusinessSettings settings) => new(Find(settings.TimeZone));

    // shortcut: only the zones this app offers; add a pair here if another zone is needed on a Windows without ICU.
    static readonly Dictionary<string, string> WindowsNames = new()
    {
        ["Asia/Manila"] = "Singapore Standard Time",
        ["Asia/Singapore"] = "Singapore Standard Time",
        ["Asia/Hong_Kong"] = "China Standard Time",
        ["Asia/Kuala_Lumpur"] = "Singapore Standard Time",
        ["UTC"] = "UTC",
    };

    /// <summary>
    /// A time zone by its IANA name ("Asia/Manila", what the browser needs). Windows before 2019 has no ICU data and
    /// only knows its own names, so those few zones fall back to the Windows name for the same offset.
    /// </summary>
    public static TimeZoneInfo Find(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException) when (WindowsNames.TryGetValue(id, out var windows))
        {
            return TimeZoneInfo.FindSystemTimeZoneById(windows);
        }
    }

    DateTime Utc(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // Some zones skip midnight when daylight saving starts; the day then begins an hour later.
        if (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    /// <summary>The business's wall-clock time at <paramref name="utcNow"/>.</summary>
    public DateTime Local(DateTime utcNow) => TimeZoneInfo.ConvertTimeFromUtc(utcNow.ToUniversalTime(), zone);

    public (DateTime StartUtc, DateTime EndUtc) Day(DateTime utcNow)
    {
        var start = Local(utcNow).Date;
        return (Utc(start), Utc(start.AddDays(1)));
    }

    /// <summary>Whole local days <paramref name="from"/> to <paramref name="to"/>, both included.</summary>
    public (DateTime StartUtc, DateTime EndUtc) Days(DateOnly from, DateOnly to) =>
        (Utc(from.ToDateTime(TimeOnly.MinValue)), Utc(to.AddDays(1).ToDateTime(TimeOnly.MinValue)));

    public DateOnly DateOf(DateTime utc) => DateOnly.FromDateTime(Local(utc));

    public (DateTime StartUtc, DateTime EndUtc) Month(DateTime utcNow)
    {
        var d = Local(utcNow).Date;
        var start = new DateTime(d.Year, d.Month, 1);
        return (Utc(start), Utc(start.AddMonths(1)));
    }
}

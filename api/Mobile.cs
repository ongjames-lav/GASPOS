using System.Text.RegularExpressions;

namespace IlawAtbp.Api;

public static partial class Mobile
{
    /// <summary>Canonical Philippine mobile (09XXXXXXXXX), or null when the input is not one.</summary>
    public static string? Normalise(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var s = raw.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "");
        if (s.StartsWith("+63")) s = "0" + s[3..];
        else if (s.StartsWith("63")) s = "0" + s[2..];

        return Valid().IsMatch(s) ? s : null;
    }

    [GeneratedRegex(@"^09\d{9}$")]
    private static partial Regex Valid();
}

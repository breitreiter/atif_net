using System.Globalization;
using System.Text.RegularExpressions;

namespace Atif.Net;

/// <summary>A v1 timestamp, which is ISO 8601 of any kind, as the RFC 3339 UTC that v2 asks for.</summary>
static partial class V1Timestamp
{
    /// <summary>The same instant with a trailing Z, keeping the fraction as written; and whether it had no offset, when UTC is assumed.</summary>
    public static (string Utc, bool Naive) Normalize(string raw)
    {
        if (DatePattern().Match(raw) is { Success: true } date)
        {
            var (y, m, d) = (int.Parse(date.Groups[1].Value), int.Parse(date.Groups[2].Value), int.Parse(date.Groups[3].Value));
            if (y < 1 || m is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, m)) throw Invalid(raw);
            return ($"{y:D4}-{m:D2}-{d:D2}T00:00:00Z", true);
        }

        if (DateTimePattern().Match(raw) is not { Success: true } match)
        {
            // Rarer ISO 8601: no seconds, an hour-only offset. A fraction here is kept to what .NET holds.
            if (!DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)) throw Invalid(raw);
            return (Timestamp.From(parsed).Text, !HasOffset().IsMatch(raw));
        }

        var g = match.Groups;
        int year = int.Parse(g[1].Value), month = int.Parse(g[2].Value), day = int.Parse(g[3].Value);
        int hour = int.Parse(g[4].Value), minute = int.Parse(g[5].Value), second = int.Parse(g[6].Value);
        var fraction = g[7].Success ? "." + g[7].Value[..Math.Min(9, g[7].Length)] : "";

        var offset = TimeSpan.Zero;
        if (g[9].Success)
        {
            int hours = int.Parse(g[10].Value), minutes = int.Parse(g[11].Value);
            if (hours > 23 || minutes > 59) throw Invalid(raw);
            offset = new TimeSpan(hours, minutes, 0) * (g[9].Value == "-" ? -1 : 1);
        }
        var naive = !g[8].Success && !g[9].Success;

        // A leap second is real only as 23:59:60 UTC, and .NET has no 60th second to hold it in.
        var leap = second == 60;
        DateTimeOffset utc;
        try { utc = new DateTimeOffset(year, month, day, hour, minute, leap ? 59 : second, offset).ToUniversalTime(); }
        catch (ArgumentException) { throw Invalid(raw); }
        if (leap && (utc.Hour != 23 || utc.Minute != 59)) throw Invalid(raw);

        return ($"{utc:yyyy-MM-dd'T'HH:mm}:{(leap ? 60 : utc.Second):D2}{fraction}Z", naive);
    }

    static AtifFormatException Invalid(string raw) => new("v1-invalid-step", $"'{raw}' is not a timestamp.");

    [GeneratedRegex(@"^(\d{4})-(\d{2})-(\d{2})\z")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"^(\d{4})-(\d{2})-(\d{2})[Tt ](\d{2}):(\d{2}):(\d{2})(?:[.,](\d+))?(?:([Zz])|([+-])(\d{2}):?(\d{2}))?\z")]
    private static partial Regex DateTimePattern();

    [GeneratedRegex(@"[Tt ]\d{2}.*([Zz]|[+-]\d{2}(:?\d{2})?)\z")]
    private static partial Regex HasOffset();
}

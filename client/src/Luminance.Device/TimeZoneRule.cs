using System.Globalization;

namespace Luminance.Device;

/// <summary>
/// Describes a time zone the way the controller wants it, as a POSIX rule:
/// &lt;+02&gt;-2&lt;+03&gt;,M3.5.0/3,M10.5.0/4 is Kyiv, with summer time from the last Sunday in March to the last one in October.
/// </summary>
public static class TimeZoneRule
{
    private const int YearsToCheck = 5;

    public static string For(TimeZoneInfo zone, int year)
    {
        List<Change> changes = Changes(zone, year);
        TimeSpan now = zone.GetUtcOffset(new DateTime(year, 1, 1, 12, 0, 0, DateTimeKind.Utc));
        if (changes.Count != 2 || changes[0].After == changes[0].Before || changes[1].After != changes[0].Before) return Name(now) + Hours(-now);

        Change start = changes.First(c => c.After > c.Before), end = changes.First(c => c.After < c.Before);
        // "The fourth Sunday" and "the last Sunday" may be the same day this year: the years after decide.
        List<Change>[] later = [.. Enumerable.Range(year, YearsToCheck).Select(y => Changes(zone, y))];
        TimeSpan winter = start.Before, summer = start.After;
        return Name(winter) + Hours(-winter) + Name(summer) + (summer - winter == TimeSpan.FromHours(1) ? "" : Hours(-summer))
            + "," + Rule(start, [.. later.SelectMany(y => y).Where(c => c.After > c.Before)])
            + "," + Rule(end, [.. later.SelectMany(y => y).Where(c => c.After < c.Before)]);
    }

    /// <param name="Local">The time before the change.</param>
    private readonly record struct Change(DateTime Local, TimeSpan Before, TimeSpan After);

    private static List<Change> Changes(TimeZoneInfo zone, int year)
    {
        var changes = new List<Change>();
        for (var day = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc); day.Year == year; day = day.AddDays(1))
        {
            DateTime from = day, to = day.AddDays(1);
            TimeSpan before = zone.GetUtcOffset(from);
            if (zone.GetUtcOffset(to) == before) continue;
            while (to - from > TimeSpan.FromSeconds(1))
            {
                DateTime middle = from + (to - from) / 2;
                if (zone.GetUtcOffset(middle) == before) from = middle;
                else to = middle;
            }
            var minute = new DateTime((long)Math.Round(to.Ticks / (double)TimeSpan.TicksPerMinute) * TimeSpan.TicksPerMinute, DateTimeKind.Utc);
            changes.Add(new Change(DateTime.SpecifyKind(minute + before, DateTimeKind.Unspecified), before, zone.GetUtcOffset(to)));
        }
        return changes;
    }

    private static string Rule(Change change, IReadOnlyList<Change> years)
    {
        DateTime at = change.Local;
        bool last = years.All(c => c.Local.Day + 7 > DateTime.DaysInMonth(c.Local.Year, c.Local.Month));
        int week = last ? 5 : (at.Day + 6) / 7;
        return string.Create(CultureInfo.InvariantCulture, $"M{at.Month}.{week}.{(int)at.DayOfWeek}/{Hours(at.TimeOfDay)}");
    }

    private static string Name(TimeSpan east) =>
        string.Create(CultureInfo.InvariantCulture, $"<{(east < TimeSpan.Zero ? '-' : '+')}{Math.Abs(east.Hours):00}{(east.Minutes == 0 ? "" : Math.Abs(east.Minutes).ToString("00", CultureInfo.InvariantCulture))}>");

    private static string Hours(TimeSpan t) =>
        string.Create(CultureInfo.InvariantCulture, $"{(t < TimeSpan.Zero ? "-" : "")}{Math.Abs(t.Hours)}{(t.Minutes == 0 ? "" : ":" + Math.Abs(t.Minutes).ToString("00", CultureInfo.InvariantCulture))}");
}

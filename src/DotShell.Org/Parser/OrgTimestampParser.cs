// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Globalization;
using System.Text.RegularExpressions;
using DotShell.Org.Models;

namespace DotShell.Org.Parser;

public static class OrgTimestampParser
{
    private static readonly Regex StampRegex = new(
        @"(?<open>[<\[])(?<date>\d{4}-\d{2}-\d{2})(?:\s+(?<day>[A-Za-z]{3}))?(?:\s+(?<time>\d{1,2}:\d{2})(?:-\d{1,2}:\d{2})?)?(?:\s+(?<repeater>(?:\.\+|\+\+|\+)\d+[hdwmy]))?(?:\s+[.+-]+\d+[hdwmy])*(?<close>[>\]])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex RepeaterRegex = new(
        @"^(?<kind>\.\+|\+\+|\+)(?<value>\d+)(?<unit>[hdwmy])$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] DayNames = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };

    public static OrgTimestamp? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        Match match = StampRegex.Match(text);
        if (!match.Success)
        {
            return null;
        }

        if (!DateTime.TryParseExact(
                match.Groups["date"].Value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime date))
        {
            return null;
        }

        bool hasTime = match.Groups["time"].Success;
        if (hasTime && TimeSpan.TryParse(match.Groups["time"].Value, CultureInfo.InvariantCulture, out TimeSpan time))
        {
            date = date.Date + time;
        }

        DateTime? end = null;
        int range = text.IndexOf("--", match.Index + match.Length - 1, StringComparison.Ordinal);
        if (range >= 0)
        {
            OrgTimestamp? endStamp = Parse(text[(range + 2)..]);
            end = endStamp?.Start;
        }

        return new OrgTimestamp
        {
            Active = match.Groups["open"].Value == "<",
            Start = date,
            End = end,
            HasTime = hasTime,
            Repeater = ParseRepeater(match.Groups["repeater"].Success ? match.Groups["repeater"].Value : null),
            Raw = text.Trim(),
        };
    }

    public static IReadOnlyList<OrgTimestamp> FindAll(string text)
    {
        var stamps = new List<OrgTimestamp>();
        foreach (Match match in StampRegex.Matches(text))
        {
            OrgTimestamp? stamp = Parse(match.Value);
            if (stamp is not null)
            {
                stamps.Add(stamp);
            }
        }

        return stamps;
    }

    public static OrgRepeater? ParseRepeater(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        Match match = RepeaterRegex.Match(raw.Trim());
        if (!match.Success)
        {
            return null;
        }

        OrgRepeaterKind kind = match.Groups["kind"].Value switch
        {
            ".+" => OrgRepeaterKind.Restart,
            "++" => OrgRepeaterKind.CatchUp,
            _ => OrgRepeaterKind.Cumulative,
        };

        return new OrgRepeater
        {
            Kind = kind,
            Value = int.Parse(match.Groups["value"].Value, CultureInfo.InvariantCulture),
            Unit = match.Groups["unit"].Value[0],
            Raw = raw.Trim(),
        };
    }

    public static DateTime Advance(DateTime original, OrgRepeater repeater, DateTime today)
    {
        DateTime next = AddInterval(original, repeater);
        return repeater.Kind switch
        {
            OrgRepeaterKind.Restart => AddInterval(today.Date + original.TimeOfDay, repeater),
            OrgRepeaterKind.CatchUp => CatchUp(next, repeater, today),
            _ => next,
        };
    }

    public static string Format(DateTime value, bool active, bool includeTime, OrgRepeater? repeater = null)
    {
        string day = DayNames[(int)value.DayOfWeek];
        string body = includeTime
            ? $"{value:yyyy-MM-dd} {day} {value:HH:mm}"
            : $"{value:yyyy-MM-dd} {day}";
        if (repeater is not null)
        {
            body += " " + repeater.Raw;
        }

        return active ? $"<{body}>" : $"[{body}]";
    }

    public static string FormatDuration(TimeSpan duration)
    {
        int hours = (int)duration.TotalHours;
        return $"{hours}:{duration.Minutes:00}";
    }

    public static TimeSpan? ParseDuration(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string[] parts = text.Trim().Split(':');
        if (parts.Length != 2)
        {
            return null;
        }

        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hours) ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes))
        {
            return null;
        }

        return new TimeSpan(hours, minutes, 0);
    }

    private static DateTime CatchUp(DateTime next, OrgRepeater repeater, DateTime today)
    {
        DateTime cursor = next;
        int guard = 0;
        while (cursor.Date <= today.Date && guard++ < 10000)
        {
            cursor = AddInterval(cursor, repeater);
        }

        return cursor;
    }

    private static DateTime AddInterval(DateTime value, OrgRepeater repeater)
    {
        return repeater.Unit switch
        {
            'h' => value.AddHours(repeater.Value),
            'd' => value.AddDays(repeater.Value),
            'w' => value.AddDays(7 * repeater.Value),
            'm' => value.AddMonths(repeater.Value),
            'y' => value.AddYears(repeater.Value),
            _ => value,
        };
    }
}

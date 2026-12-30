// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Globalization;
using System.Text.RegularExpressions;
using DotShell.Archive.Models;

namespace DotShell.Archive.Disc;

public static class MakeMkvOutputParser
{
    public static IReadOnlyList<DiscDriveInfo> ParseDrives(string output)
    {
        var drives = new List<DiscDriveInfo>();
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith("DRV:", StringComparison.Ordinal))
            {
                continue;
            }

            // DRV:index,visible,enabled,flags,driveName,discTitle,devicePath
            string payload = line[4..];
            List<string> fields = SplitCsv(payload);
            if (fields.Count < 1)
            {
                continue;
            }

            int index = int.TryParse(fields[0], out int parsed) ? parsed : drives.Count;
            string driveName = fields.Count > 4 ? fields[4] : string.Empty;
            string discTitle = fields.Count > 5 ? fields[5] : string.Empty;
            string device = fields.Count > 6 ? fields[6] : "/dev/sr" + index;
            string state = fields.Count > 2 && fields[2] == "999" ? "empty" : (string.IsNullOrEmpty(discTitle) ? "unknown" : "loaded");
            drives.Add(new DiscDriveInfo
            {
                DiscIndex = index,
                DevicePath = string.IsNullOrEmpty(device) ? "/dev/sr" + index : device,
                DriveName = driveName,
                DiscTitle = discTitle,
                MediaState = state,
            });
        }

        return drives;
    }

    public static IReadOnlyList<DiscTitleInfo> ParseTitles(string output, int minLengthSeconds)
    {
        var titles = new Dictionary<int, TitleBuilder>();
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("TINFO:", StringComparison.Ordinal))
            {
                ParseTinfo(line[6..], titles);
            }
            else if (line.StartsWith("SINFO:", StringComparison.Ordinal))
            {
                ParseSinfo(line[6..], titles);
            }
        }

        return titles.Values
            .Select(t => t.Build())
            .Where(t => ParseDurationSeconds(t.Duration) >= minLengthSeconds || string.IsNullOrEmpty(t.Duration))
            .OrderBy(t => t.TitleId)
            .ToList();
    }

    public static int ParseDurationSeconds(string? duration)
    {
        if (string.IsNullOrWhiteSpace(duration))
        {
            return 0;
        }

        string[] parts = duration.Split(':');
        try
        {
            if (parts.Length == 3)
            {
                return (int)(double.Parse(parts[0], CultureInfo.InvariantCulture) * 3600
                    + double.Parse(parts[1], CultureInfo.InvariantCulture) * 60
                    + double.Parse(parts[2], CultureInfo.InvariantCulture));
            }

            if (parts.Length == 2)
            {
                return (int)(double.Parse(parts[0], CultureInfo.InvariantCulture) * 60
                    + double.Parse(parts[1], CultureInfo.InvariantCulture));
            }
        }
        catch (FormatException)
        {
            return 0;
        }

        return 0;
    }

    private static void ParseTinfo(string payload, Dictionary<int, TitleBuilder> titles)
    {
        List<string> fields = SplitCsv(payload);
        if (fields.Count < 4 || !int.TryParse(fields[0], out int titleId) || !int.TryParse(fields[1], out int code))
        {
            return;
        }

        TitleBuilder builder = Get(titles, titleId);
        string value = fields[^1];
        switch (code)
        {
            case 2:
                builder.Name = value;
                break;
            case 8:
                builder.Chapters = int.TryParse(value, out int chapters) ? chapters : 0;
                break;
            case 9:
                builder.Duration = value;
                break;
            case 10:
                builder.SizeBytes = ParseSize(value);
                break;
            case 27:
                builder.Name ??= value;
                break;
        }
    }

    private static void ParseSinfo(string payload, Dictionary<int, TitleBuilder> titles)
    {
        List<string> fields = SplitCsv(payload);
        if (fields.Count < 4 || !int.TryParse(fields[0], out int titleId) || !int.TryParse(fields[2], out int code))
        {
            return;
        }

        TitleBuilder builder = Get(titles, titleId);
        string value = fields[^1];
        if (code is 1 or 5 or 6 or 7)
        {
            // stream type-ish codes vary; keep descriptive text
        }

        if (value.Contains("Audio", StringComparison.OrdinalIgnoreCase) || code == 1 && fields.Count > 3 && fields[3].StartsWith('A'))
        {
            builder.Audio.Add(value);
        }
        else if (value.Contains("Subtitle", StringComparison.OrdinalIgnoreCase) || value.Contains("subpicture", StringComparison.OrdinalIgnoreCase))
        {
            builder.Subtitles.Add(value);
        }
        else if (code == 3)
        {
            // language
        }
        else if (fields.Count > 3)
        {
            string kind = fields[3];
            if (kind.StartsWith('A') || kind.StartsWith('a') || kind == "6202")
            {
                builder.Audio.Add(value);
            }
            else if (kind.StartsWith('S') || kind.StartsWith('s') || kind == "6203")
            {
                builder.Subtitles.Add(value);
            }
        }
    }

    private static TitleBuilder Get(Dictionary<int, TitleBuilder> titles, int id)
    {
        if (!titles.TryGetValue(id, out TitleBuilder? builder))
        {
            builder = new TitleBuilder { TitleId = id };
            titles[id] = builder;
        }

        return builder;
    }

    internal static long ParseSize(string value)
    {
        Match match = Regex.Match(value, @"([\d.]+)\s*(GB|MB|KB|B)?", RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            return 0;
        }

        double number = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        string unit = match.Groups[2].Value.ToUpperInvariant();
        return unit switch
        {
            "GB" => (long)(number * 1024 * 1024 * 1024),
            "MB" => (long)(number * 1024 * 1024),
            "KB" => (long)(number * 1024),
            _ => (long)number,
        };
    }

    internal static List<string> SplitCsv(string payload)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        bool quoted = false;
        foreach (char ch in payload)
        {
            if (ch == '"')
            {
                quoted = !quoted;
                continue;
            }

            if (ch == ',' && !quoted)
            {
                fields.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(ch);
        }

        fields.Add(current.ToString());
        return fields;
    }

    private sealed class TitleBuilder
    {
        public int TitleId { get; init; }

        public string? Name { get; set; }

        public string? Duration { get; set; }

        public int Chapters { get; set; }

        public long SizeBytes { get; set; }

        public List<string> Audio { get; } = new();

        public List<string> Subtitles { get; } = new();

        public DiscTitleInfo Build() => new()
        {
            TitleId = TitleId,
            Name = Name,
            Duration = Duration,
            Chapters = Chapters,
            SizeBytes = SizeBytes,
            AudioStreams = Audio,
            SubtitleStreams = Subtitles,
        };
    }
}

public static class LsdvdParser
{
    public static string? ParseDiscTitle(string output)
    {
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("Disc Title:", StringComparison.OrdinalIgnoreCase))
            {
                return line["Disc Title:".Length..].Trim();
            }
        }

        return null;
    }

    public static IReadOnlyList<DiscTitleInfo> ParseTitles(string output, int minLengthSeconds)
    {
        var titles = new List<DiscTitleInfo>();
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.Trim();
            Match match = Regex.Match(
                line,
                @"Title:\s*(\d+),\s*Length:\s*([0-9:.]+)\s*Chapters:\s*(\d+).*Audio streams:\s*(\d+).*Subpictures:\s*(\d+)",
                RegexOptions.IgnoreCase);
            if (!match.Success)
            {
                continue;
            }

            string duration = match.Groups[2].Value;
            if (MakeMkvOutputParser.ParseDurationSeconds(duration) < minLengthSeconds)
            {
                continue;
            }

            int audio = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
            int subs = int.Parse(match.Groups[5].Value, CultureInfo.InvariantCulture);
            titles.Add(new DiscTitleInfo
            {
                TitleId = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                Name = "Title " + match.Groups[1].Value,
                Duration = duration,
                Chapters = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture),
                AudioStreams = Enumerable.Range(1, audio).Select(i => "Audio " + i).ToList(),
                SubtitleStreams = Enumerable.Range(1, subs).Select(i => "Subtitle " + i).ToList(),
            });
        }

        return titles;
    }
}

public static class CdparanoiaParser
{
    public static IReadOnlyList<DiscTitleInfo> ParseTracks(string output)
    {
        var tracks = new List<DiscTitleInfo>();
        foreach (string raw in output.Split('\n'))
        {
            Match match = Regex.Match(raw, @"^\s*(\d+)\.\s+(\d+)\s+\[(\d+):(\d+)");
            if (!match.Success)
            {
                continue;
            }

            int minutes = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            int seconds = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
            tracks.Add(new DiscTitleInfo
            {
                TitleId = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                Name = "Track " + match.Groups[1].Value,
                Duration = $"00:{minutes:00}:{seconds:00}",
                Chapters = 1,
                SizeBytes = long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * 2352,
                AudioStreams = new[] { "PCM" },
            });
        }

        return tracks;
    }
}

// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Globalization;
using System.Text;
using System.Text.Json;
using DotShell.Archive.Models;

namespace DotShell.Archive.Web.Cdxj;

public sealed class CdxjEntry
{
    public required string Url { get; init; }

    public DateTimeOffset Timestamp { get; init; }

    public string? Mime { get; init; }

    public int? Status { get; init; }

    public string? Digest { get; init; }

    public long Length { get; init; }

    public long Offset { get; init; }

    public string? Filename { get; init; }

    public string Surt => SurtConverter.ToSurt(Url);

    public string ToCdxjLine()
    {
        string stamp = Timestamp.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var payload = new Dictionary<string, object?>
        {
            ["url"] = Url,
            ["mime"] = Mime,
            ["status"] = Status?.ToString(CultureInfo.InvariantCulture),
            ["digest"] = Digest,
            ["length"] = Length.ToString(CultureInfo.InvariantCulture),
            ["offset"] = Offset.ToString(CultureInfo.InvariantCulture),
            ["filename"] = Filename,
        };
        return Surt + " " + stamp + " " + JsonSerializer.Serialize(payload);
    }

    public WebArchiveSearchHit ToHit()
    {
        return new WebArchiveSearchHit
        {
            Url = Url,
            MimeType = Mime,
            StatusCode = Status,
            Timestamp = Timestamp,
            Digest = Digest,
            Length = Length,
            Offset = Offset,
            Filename = Filename,
        };
    }
}

public static class SurtConverter
{
    public static string ToSurt(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return url;
        }

        string host = uri.Host;
        string[] labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        Array.Reverse(labels);
        string reversed = string.Join(',', labels);
        string port = uri.IsDefaultPort ? string.Empty : ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
        string path = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
        return reversed + port + ")" + path;
    }
}

public static class CdxjIndex
{
    public static void Write(string path, IEnumerable<CdxjEntry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        IEnumerable<string> lines = entries
            .Where(e => !string.IsNullOrEmpty(e.Url))
            .OrderBy(e => e.Surt, StringComparer.Ordinal)
            .ThenBy(e => e.Timestamp)
            .Select(e => e.ToCdxjLine());
        File.WriteAllLines(path, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static IReadOnlyList<CdxjEntry> Read(string path)
    {
        var entries = new List<CdxjEntry>();
        foreach (string line in File.ReadAllLines(path))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('!'))
            {
                continue;
            }

            CdxjEntry? entry = ParseLine(line);
            if (entry is not null)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    public static CdxjEntry? ParseLine(string line)
    {
        int firstSpace = line.IndexOf(' ');
        if (firstSpace <= 0)
        {
            return null;
        }

        int secondSpace = line.IndexOf(' ', firstSpace + 1);
        if (secondSpace < 0)
        {
            return null;
        }

        string stamp = line[(firstSpace + 1)..secondSpace];
        string json = line[(secondSpace + 1)..];
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        DateTimeOffset timestamp = DateTimeOffset.UtcNow;
        if (DateTime.TryParseExact(stamp, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTime parsed))
        {
            timestamp = new DateTimeOffset(DateTime.SpecifyKind(parsed, DateTimeKind.Utc));
        }

        return new CdxjEntry
        {
            Url = GetString(root, "url") ?? string.Empty,
            Timestamp = timestamp,
            Mime = GetString(root, "mime"),
            Status = int.TryParse(GetString(root, "status"), out int status) ? status : null,
            Digest = GetString(root, "digest"),
            Length = long.TryParse(GetString(root, "length"), out long length) ? length : 0,
            Offset = long.TryParse(GetString(root, "offset"), out long offset) ? offset : 0,
            Filename = GetString(root, "filename"),
        };
    }

    private static string? GetString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out JsonElement value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }
}

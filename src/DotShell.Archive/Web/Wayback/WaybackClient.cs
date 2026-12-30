// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using System.Text.Json;
using DotShell.Archive.Abstractions;
using DotShell.Archive.Models;

namespace DotShell.Archive.Web.Wayback;

public sealed class WaybackClient : IWaybackClient
{
    private readonly IArchiveHttpClient _http;

    public WaybackClient(IArchiveHttpClient http)
    {
        _http = http;
    }

    public WaybackSnapshot GetAvailability(Uri url)
    {
        var api = new Uri("https://archive.org/wayback/available?url=" + Uri.EscapeDataString(url.AbsoluteUri));
        ArchiveHttpResponse response = _http.Send(new ArchiveHttpRequest { Url = api });
        using JsonDocument document = JsonDocument.Parse(response.Body.Length == 0 ? "{}" : Encoding.UTF8.GetString(response.Body));
        JsonElement root = document.RootElement;
        bool available = false;
        string? snapshotUrl = null;
        string? timestamp = null;
        int? status = null;
        if (root.TryGetProperty("archived_snapshots", out JsonElement snapshots)
            && snapshots.TryGetProperty("closest", out JsonElement closest))
        {
            available = closest.TryGetProperty("available", out JsonElement availableElement) && availableElement.ValueKind == JsonValueKind.True;
            snapshotUrl = closest.TryGetProperty("url", out JsonElement urlElement) ? urlElement.GetString() : null;
            timestamp = closest.TryGetProperty("timestamp", out JsonElement tsElement) ? tsElement.GetString() : null;
            if (closest.TryGetProperty("status", out JsonElement statusElement) && int.TryParse(statusElement.GetString(), out int parsed))
            {
                status = parsed;
            }
        }

        return new WaybackSnapshot
        {
            Url = url.AbsoluteUri,
            Available = available,
            SnapshotUrl = snapshotUrl,
            Timestamp = timestamp,
            Status = status,
        };
    }

    public IReadOnlyList<WaybackCdxEntry> SearchCdx(Uri url, DateTimeOffset? since, DateTimeOffset? until)
    {
        var builder = new StringBuilder("https://web.archive.org/cdx/search/cdx?output=json&fl=original,timestamp,mime,statuscode,digest&url=");
        builder.Append(Uri.EscapeDataString(url.AbsoluteUri));
        if (since is DateTimeOffset from)
        {
            builder.Append("&from=").Append(from.UtcDateTime.ToString("yyyyMMddHHmmss"));
        }

        if (until is DateTimeOffset to)
        {
            builder.Append("&to=").Append(to.UtcDateTime.ToString("yyyyMMddHHmmss"));
        }

        ArchiveHttpResponse response = _http.Send(new ArchiveHttpRequest { Url = new Uri(builder.ToString()) });
        if (response.Body.Length == 0)
        {
            return Array.Empty<WaybackCdxEntry>();
        }

        using JsonDocument document = JsonDocument.Parse(Encoding.UTF8.GetString(response.Body));
        var entries = new List<WaybackCdxEntry>();
        bool header = true;
        foreach (JsonElement row in document.RootElement.EnumerateArray())
        {
            if (header)
            {
                header = false;
                continue;
            }

            string[] cells = row.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray();
            if (cells.Length < 2)
            {
                continue;
            }

            entries.Add(new WaybackCdxEntry
            {
                Url = cells[0],
                Timestamp = cells[1],
                MimeType = cells.Length > 2 ? cells[2] : null,
                StatusCode = cells.Length > 3 ? cells[3] : null,
                Digest = cells.Length > 4 ? cells[4] : null,
            });
        }

        return entries;
    }

    public WaybackSubmitResult SavePageNow(Uri url)
    {
        var saveUrl = new Uri("https://web.archive.org/save/" + url.AbsoluteUri);
        ArchiveHttpResponse response = _http.Send(new ArchiveHttpRequest { Url = saveUrl });
        return new WaybackSubmitResult
        {
            Url = url.AbsoluteUri,
            SaveUrl = saveUrl.AbsoluteUri,
            StatusCode = response.StatusCode,
            Submitted = response.StatusCode is >= 200 and < 400,
        };
    }
}

// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using DotShell.Archive.Abstractions;
using DotShell.Archive.Models;
using DotShell.Archive.Runtime;
using DotShell.Archive.Web.Cdxj;
using DotShell.Archive.Web.Crawl;
using DotShell.Archive.Web.Warc;

namespace DotShell.Archive.Web;

public sealed class WebArchiveService
{
    private readonly IArchiveHttpClient _http;
    private readonly IRobotsTxtParser _robots;
    private readonly IHtmlAssetExtractor _extractor;
    private readonly IHtmlLinkRewriter _rewriter;

    public WebArchiveService(
        IArchiveHttpClient http,
        IRobotsTxtParser robots,
        IHtmlAssetExtractor extractor,
        IHtmlLinkRewriter rewriter)
    {
        _http = http;
        _robots = robots;
        _extractor = extractor;
        _rewriter = rewriter;
    }

    public WebArchiveResult Save(WebArchiveOptions options)
    {
        var stopwatch = Stopwatch.StartNew();
        var errors = new List<string>();
        Directory.CreateDirectory(options.OutputPath);

        IReadOnlyList<CrawledResource> crawled = new WebCrawler(_http, _robots, _extractor).Crawl(options, errors);
        string? warcPath = null;
        string? cdxPath = null;
        string? mirrorPath = null;
        int revisits = 0;
        long totalBytes = crawled.Sum(r => (long)r.Response.Body.Length);

        bool writeWarc = options.Format is WebArchiveFormat.Warc or WebArchiveFormat.WarcGz or WebArchiveFormat.Both;
        bool writeMirror = options.Format is WebArchiveFormat.Mirror or WebArchiveFormat.Both;
        bool gzip = options.Format is WebArchiveFormat.WarcGz or WebArchiveFormat.Both;

        if (writeWarc)
        {
            warcPath = Path.Combine(options.OutputPath, gzip ? "archive.warc.gz" : "archive.warc");
            var entries = new List<CdxjEntry>();
            using (var writer = new WarcWriter(warcPath, gzip, options.Deduplicate))
            {
                writer.WriteWarcInfo(Path.GetFileName(warcPath));
                foreach (CrawledResource resource in crawled)
                {
                    CdxjEntry entry = writer.WriteExchange(
                        resource.Url.AbsoluteUri,
                        resource.Response.RawRequest,
                        resource.Response.RawResponse,
                        resource.Response.Body,
                        resource.Response.ContentType,
                        resource.Response.StatusCode,
                        DateTimeOffset.UtcNow);
                    entries.Add(entry);
                }

                revisits = writer.RevisitCount;
                cdxPath = writer.CdxPath;
            }

            CdxjIndex.Write(cdxPath!, entries);
        }

        if (writeMirror)
        {
            mirrorPath = Path.Combine(options.OutputPath, "mirror");
            WriteMirror(mirrorPath, crawled);
        }

        stopwatch.Stop();
        return new WebArchiveResult
        {
            OutputPath = options.OutputPath,
            WarcPath = warcPath,
            CdxPath = cdxPath,
            MirrorPath = mirrorPath,
            PagesArchived = crawled.Count(r => !r.IsAsset),
            AssetsArchived = crawled.Count(r => r.IsAsset),
            RevisitCount = revisits,
            TotalBytes = totalBytes,
            Errors = errors,
            Duration = stopwatch.Elapsed,
        };
    }

    public WebArchiveInfo Inspect(string path)
    {
        string warc = ResolveWarcPath(path);
        IReadOnlyList<WarcLocatedRecord> records = WarcReader.ReadFile(warc);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var urls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTimeOffset? earliest = null;
        DateTimeOffset? latest = null;
        long total = 0;
        foreach (WarcLocatedRecord located in records)
        {
            string type = located.Record.Type;
            counts[type] = counts.TryGetValue(type, out int count) ? count + 1 : 1;
            if (!string.IsNullOrEmpty(located.Record.TargetUri))
            {
                urls.Add(located.Record.TargetUri);
            }

            total += located.Length;
            if (located.Record.Date is DateTimeOffset date)
            {
                earliest = earliest is null || date < earliest ? date : earliest;
                latest = latest is null || date > latest ? date : latest;
            }
        }

        return new WebArchiveInfo
        {
            Path = warc,
            RecordCountsByType = counts,
            UniqueUrls = urls.Count,
            TotalBytes = total,
            Earliest = earliest,
            Latest = latest,
            CdxPath = FindCdxPath(warc, path),
        };
    }

    public IReadOnlyList<WebArchiveSearchHit> Search(
        string path,
        string? urlPattern,
        string? mimeType,
        int? statusCode,
        DateTimeOffset? since,
        DateTimeOffset? until)
    {
        IReadOnlyList<CdxjEntry> entries = LoadIndex(path);
        IEnumerable<CdxjEntry> query = entries;
        if (!string.IsNullOrEmpty(urlPattern))
        {
            var regex = new Regex(urlPattern, RegexOptions.IgnoreCase);
            query = query.Where(e => regex.IsMatch(e.Url));
        }

        if (!string.IsNullOrEmpty(mimeType))
        {
            query = query.Where(e => e.Mime is not null && e.Mime.Contains(mimeType, StringComparison.OrdinalIgnoreCase));
        }

        if (statusCode is int status)
        {
            query = query.Where(e => e.Status == status);
        }

        if (since is DateTimeOffset from)
        {
            query = query.Where(e => e.Timestamp >= from);
        }

        if (until is DateTimeOffset to)
        {
            query = query.Where(e => e.Timestamp <= to);
        }

        return query.Select(e => e.ToHit()).ToList();
    }

    public IReadOnlyList<WebArchiveExportItem> Export(string path, string? url, string? destination, bool htmlAndMediaOnly)
    {
        string warc = ResolveWarcPath(path);
        IReadOnlyList<CdxjEntry> index = LoadIndex(path);
        var items = new List<WebArchiveExportItem>();

        if (!string.IsNullOrEmpty(url))
        {
            CdxjEntry? match = index.FirstOrDefault(e => string.Equals(e.Url, url, StringComparison.OrdinalIgnoreCase));
            WarcRecord record = match is not null
                ? WarcReader.ReadAtOffset(ResolveFilename(warc, match.Filename), match.Offset)
                : FindRecordByUrl(warc, url);
            items.Add(ToExportItem(record, destination, url));
            return items;
        }

        foreach (WarcLocatedRecord located in WarcReader.ReadFile(warc))
        {
            if (!string.Equals(located.Record.Type, "response", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string mime = located.Record.GetHttpContentType() ?? string.Empty;
            if (htmlAndMediaOnly && !IsHtmlOrMedia(mime))
            {
                continue;
            }

            items.Add(ToExportItem(located.Record, destination, located.Record.TargetUri ?? "resource"));
        }

        return items;
    }

    public WebArchiveVerifyResult Verify(string path)
    {
        string warc = ResolveWarcPath(path);
        var errors = new List<string>();
        byte[] data = File.ReadAllBytes(warc);
        bool gzip = warc.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) || GzipMember.IsGzipMagic(data, 0);
        IReadOnlyList<WarcLocatedRecord> records;
        try
        {
            records = gzip ? WarcReader.ReadGzipMembers(data) : WarcReader.ReadPlain(data);
        }
        catch (Exception ex)
        {
            return new WebArchiveVerifyResult
            {
                Path = warc,
                Passed = false,
                RecordsChecked = 0,
                Errors = new[] { ex.Message },
            };
        }

        if (gzip)
        {
            int offset = 0;
            int members = 0;
            try
            {
                foreach ((int memberOffset, int length, _) in GzipMember.ReadMembers(data))
                {
                    if (!GzipMember.IsGzipMagic(data, memberOffset))
                    {
                        errors.Add($"Missing gzip member magic at offset {memberOffset}.");
                    }

                    members++;
                    offset = memberOffset + length;
                }
            }
            catch (Exception ex)
            {
                errors.Add("gzip member boundary: " + ex.Message);
            }

            if (members != records.Count)
            {
                errors.Add($"gzip member count {members} does not match WARC record count {records.Count}.");
            }

            _ = offset;
        }

        foreach (WarcLocatedRecord located in records)
        {
            WarcRecord record = located.Record;
            if (record.ContentLength != record.Block.Length)
            {
                errors.Add($"{record.RecordId}: Content-Length {record.ContentLength} != block {record.Block.Length}.");
            }

            string blockDigest = Sha256Digest.WarcDigest(record.Block);
            if (!Sha256Digest.EqualsDigest(record.BlockDigest, Sha256Digest.Hex(record.Block)))
            {
                errors.Add($"{record.RecordId}: WARC-Block-Digest mismatch (expected {blockDigest}).");
            }

            if (!string.IsNullOrEmpty(record.PayloadDigest) && record.Type is "response" or "resource" or "revisit")
            {
                byte[] payload = record.Type == "revisit" ? Array.Empty<byte>() : record.GetPayload();
                if (record.Type != "revisit" && !Sha256Digest.EqualsDigest(record.PayloadDigest, Sha256Digest.Hex(payload)))
                {
                    errors.Add($"{record.RecordId}: WARC-Payload-Digest mismatch.");
                }
            }

            if (string.IsNullOrEmpty(record.Type) || string.IsNullOrEmpty(record.RecordId) || record.Date is null)
            {
                errors.Add($"Record at offset {located.Offset} is missing required WARC headers.");
            }
        }

        return new WebArchiveVerifyResult
        {
            Path = warc,
            Passed = errors.Count == 0,
            RecordsChecked = records.Count,
            Errors = errors,
        };
    }

    private void WriteMirror(string mirrorPath, IReadOnlyList<CrawledResource> crawled)
    {
        Directory.CreateDirectory(mirrorPath);
        var localPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (CrawledResource resource in crawled)
        {
            localPaths[resource.Url.AbsoluteUri] = MirrorRelativePath(resource.Url);
            localPaths[resource.Url.GetLeftPart(UriPartial.Query)] = MirrorRelativePath(resource.Url);
        }

        foreach (CrawledResource resource in crawled)
        {
            string relative = MirrorRelativePath(resource.Url);
            string full = Path.Combine(mirrorPath, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            bool html = resource.Response.ContentType.Contains("html", StringComparison.OrdinalIgnoreCase);
            if (html)
            {
                string rewritten = _rewriter.Rewrite(resource.Url, Encoding.UTF8.GetString(resource.Response.Body), localPaths);
                File.WriteAllText(full, rewritten);
            }
            else
            {
                File.WriteAllBytes(full, resource.Response.Body);
            }
        }
    }

    internal static string MirrorRelativePath(Uri url)
    {
        string path = url.AbsolutePath.Trim('/');
        if (string.IsNullOrEmpty(path) || path.EndsWith('/'))
        {
            path = Path.Combine(path, "index.html");
        }
        else if (!Path.HasExtension(path))
        {
            path += ".html";
        }

        return Path.Combine(ArchivePaths.SanitizeFileName(url.Host), path.Replace('/', Path.DirectorySeparatorChar));
    }

    private static bool IsHtmlOrMedia(string mime)
    {
        return mime.Contains("html", StringComparison.OrdinalIgnoreCase)
            || mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)
            || mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase);
    }

    private static WebArchiveExportItem ToExportItem(WarcRecord record, string? destination, string url)
    {
        byte[] payload = record.GetPayload();
        string? output = null;
        if (!string.IsNullOrEmpty(destination))
        {
            Directory.CreateDirectory(destination);
            string name = ArchivePaths.SanitizeFileName(url.Replace("://", "_").Replace('/', '_'));
            output = Path.Combine(destination, name);
            File.WriteAllBytes(output, payload);
        }

        return new WebArchiveExportItem
        {
            Url = record.TargetUri ?? url,
            ContentType = record.GetHttpContentType() ?? "application/octet-stream",
            Payload = payload,
            OutputPath = output,
        };
    }

    private static WarcRecord FindRecordByUrl(string warc, string url)
    {
        foreach (WarcLocatedRecord located in WarcReader.ReadFile(warc))
        {
            if (string.Equals(located.Record.TargetUri, url, StringComparison.OrdinalIgnoreCase)
                && located.Record.Type is "response" or "resource" or "revisit")
            {
                return located.Record;
            }
        }

        throw new FileNotFoundException($"URL '{url}' was not found in {warc}.");
    }

    private static IReadOnlyList<CdxjEntry> LoadIndex(string path)
    {
        string? cdx = FindCdxPath(ResolveWarcPath(path), path);
        if (cdx is not null && File.Exists(cdx))
        {
            return CdxjIndex.Read(cdx);
        }

        string warc = ResolveWarcPath(path);
        return WarcReader.ReadFile(warc)
            .Where(r => r.Record.Type is "response" or "revisit" or "resource")
            .Select(r => new CdxjEntry
            {
                Url = r.Record.TargetUri ?? string.Empty,
                Timestamp = r.Record.Date ?? DateTimeOffset.UtcNow,
                Mime = r.Record.GetHttpContentType(),
                Status = r.Record.GetHttpStatus(),
                Digest = r.Record.PayloadDigest,
                Length = r.Length,
                Offset = r.Offset,
                Filename = Path.GetFileName(warc),
            })
            .ToList();
    }

    internal static string ResolveWarcPath(string path)
    {
        if (File.Exists(path))
        {
            return path;
        }

        if (Directory.Exists(path))
        {
            string? found = Directory.GetFiles(path, "*.warc.gz").Concat(Directory.GetFiles(path, "*.warc")).FirstOrDefault();
            if (found is not null)
            {
                return found;
            }
        }

        throw new FileNotFoundException($"No WARC file found at '{path}'.");
    }

    private static string? FindCdxPath(string warc, string original)
    {
        string sibling = warc.EndsWith(".warc.gz", StringComparison.OrdinalIgnoreCase)
            ? warc[..^".warc.gz".Length] + ".cdxj"
            : Path.ChangeExtension(warc, ".cdxj");
        if (File.Exists(sibling))
        {
            return sibling;
        }

        if (Directory.Exists(original))
        {
            return Directory.GetFiles(original, "*.cdxj").FirstOrDefault();
        }

        if (original.EndsWith(".cdxj", StringComparison.OrdinalIgnoreCase) && File.Exists(original))
        {
            return original;
        }

        return File.Exists(sibling) ? sibling : null;
    }

    private static string ResolveFilename(string warc, string? filename)
    {
        if (string.IsNullOrEmpty(filename))
        {
            return warc;
        }

        string directory = Path.GetDirectoryName(warc) ?? ".";
        string candidate = Path.Combine(directory, filename);
        return File.Exists(candidate) ? candidate : warc;
    }
}

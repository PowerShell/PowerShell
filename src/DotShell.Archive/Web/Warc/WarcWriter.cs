// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using DotShell.Archive.Runtime;
using DotShell.Archive.Web.Cdxj;

namespace DotShell.Archive.Web.Warc;

public sealed class WarcWriteResult
{
    public required string WarcPath { get; init; }

    public required string CdxPath { get; init; }

    public int RevisitCount { get; init; }

    public long TotalBytes { get; init; }

    public List<CdxjEntry> Entries { get; } = new();
}

public sealed class WarcWriter : IDisposable
{
    private readonly FileStream _stream;
    private readonly bool _gzip;
    private readonly bool _deduplicate;
    private readonly Dictionary<string, string> _seenPayloads = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _fileName;
    private int _revisitCount;
    private bool _wroteInfo;

    public WarcWriter(string path, bool gzip, bool deduplicate)
    {
        WarcPath = path;
        _gzip = gzip;
        _deduplicate = deduplicate;
        _fileName = Path.GetFileName(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        _stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
    }

    public string WarcPath { get; }

    public string CdxPath => Path.ChangeExtension(WarcPath, null) is string withoutExt && WarcPath.EndsWith(".warc.gz", StringComparison.OrdinalIgnoreCase)
        ? WarcPath[..^".warc.gz".Length] + ".cdxj"
        : Path.ChangeExtension(WarcPath, ".cdxj");

    public int RevisitCount => _revisitCount;

    public void WriteWarcInfo(string? filename = null)
    {
        if (_wroteInfo)
        {
            return;
        }

        string body =
            "software: DotShell.Archive/1.0\r\n" +
            "format: WARC File Format 1.1\r\n" +
            "conformsTo: https://iipc.github.io/warc-specifications/specifications/warc-format/warc-1.1/\r\n" +
            $"created: {DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ssZ}\r\n";
        if (!string.IsNullOrEmpty(filename))
        {
            body += $"filename: {filename}\r\n";
        }

        WarcRecord record = WarcRecord.Create(
            "warcinfo",
            Encoding.UTF8.GetBytes(body),
            contentType: "application/warc-fields");
        WriteRecord(record, index: false, url: null, mime: "application/warc-fields", status: null, digest: null);
        _wroteInfo = true;
    }

    public CdxjEntry WriteExchange(
        string url,
        byte[] rawRequest,
        byte[] rawResponse,
        byte[] payload,
        string mime,
        int status,
        DateTimeOffset timestamp)
    {
        WriteWarcInfo(_fileName);

        WarcRecord request = WarcRecord.Create(
            "request",
            rawRequest,
            targetUri: url,
            contentType: "application/http; msgtype=request",
            date: timestamp);
        WriteRecord(request, index: false, url, mime, status, digest: null);

        string payloadDigest = Sha256Digest.WarcDigest(payload);
        if (_deduplicate && _seenPayloads.TryGetValue(payloadDigest, out string? refersTo))
        {
            var extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["WARC-Profile"] = "http://netpreserve.org/warc/1.1/revisit/identical-payload-digest",
                ["WARC-Refers-To"] = refersTo,
                ["WARC-Payload-Digest"] = payloadDigest,
            };
            WarcRecord revisit = WarcRecord.Create(
                "revisit",
                Array.Empty<byte>(),
                targetUri: url,
                contentType: "application/http; msgtype=response",
                payloadDigest: payloadDigest,
                extraHeaders: extra,
                date: timestamp);
            CdxjEntry revisitEntry = WriteRecord(revisit, index: true, url, mime, status, payloadDigest);
            _revisitCount++;
            return revisitEntry;
        }

        WarcRecord response = WarcRecord.Create(
            "response",
            rawResponse,
            targetUri: url,
            contentType: "application/http; msgtype=response",
            payloadDigest: payloadDigest,
            date: timestamp);
        CdxjEntry entry = WriteRecord(response, index: true, url, mime, status, payloadDigest);
        _seenPayloads[payloadDigest] = response.RecordId ?? string.Empty;
        return entry;
    }

    public CdxjEntry WriteRecord(WarcRecord record, bool index, string? url, string? mime, int? status, string? digest)
    {
        byte[] serialized = record.Serialize();
        long offset = _stream.Position;
        byte[] onDisk = _gzip ? GzipMember.Compress(serialized) : serialized;
        _stream.Write(onDisk, 0, onDisk.Length);

        var entry = new CdxjEntry
        {
            Url = url ?? record.TargetUri ?? string.Empty,
            Timestamp = record.Date ?? DateTimeOffset.UtcNow,
            Mime = mime,
            Status = status,
            Digest = digest ?? record.PayloadDigest,
            Length = onDisk.Length,
            Offset = offset,
            Filename = _fileName,
        };
        return entry;
    }

    public void Dispose()
    {
        _stream.Dispose();
    }
}

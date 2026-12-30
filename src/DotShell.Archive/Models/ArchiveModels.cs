// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Archive.Models;

public sealed class ArchiveHttpRequest
{
    public required Uri Url { get; init; }

    public string Method { get; init; } = "GET";

    public string UserAgent { get; init; } = ArchiveDefaults.UserAgent;

    public IReadOnlyDictionary<string, string>? Headers { get; init; }
}

public sealed class ArchiveHttpResponse
{
    public required Uri Url { get; init; }

    public required int StatusCode { get; init; }

    public required string ReasonPhrase { get; init; }

    public required IReadOnlyDictionary<string, string> Headers { get; init; }

    public required byte[] Body { get; init; }

    public required byte[] RawRequest { get; init; }

    public required byte[] RawResponse { get; init; }

    public string ContentType =>
        Headers.TryGetValue("Content-Type", out string? value) ? value : "application/octet-stream";
}

public sealed class RobotsTxtRules
{
    public List<string> Allow { get; } = new();

    public List<string> Disallow { get; } = new();
}

public sealed class WebArchiveOptions
{
    public required IReadOnlyList<Uri> Urls { get; init; }

    public required string OutputPath { get; init; }

    public WebArchiveFormat Format { get; init; } = WebArchiveFormat.WarcGz;

    public bool Deduplicate { get; init; } = true;

    public int MaxDepth { get; init; } = 2;

    public int MaxPages { get; init; } = 500;

    public long? MaxBytes { get; init; }

    public string? IncludePattern { get; init; }

    public string? ExcludePattern { get; init; }

    public bool SpanHosts { get; init; }

    public IReadOnlyList<string> AllowedDomains { get; init; } = Array.Empty<string>();

    public bool IncludeAssets { get; init; } = true;

    public int Concurrency { get; init; } = 4;

    public int DelayMs { get; init; } = 100;

    public bool IgnoreRobotsTxt { get; init; }

    public string UserAgent { get; init; } = ArchiveDefaults.UserAgent;
}

public enum WebArchiveFormat
{
    WarcGz,
    Warc,
    Mirror,
    Both,
}

public sealed class WebArchiveResult
{
    public required string OutputPath { get; init; }

    public string? WarcPath { get; init; }

    public string? CdxPath { get; init; }

    public string? MirrorPath { get; init; }

    public int PagesArchived { get; init; }

    public int AssetsArchived { get; init; }

    public int RevisitCount { get; init; }

    public long TotalBytes { get; init; }

    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    public TimeSpan Duration { get; init; }
}

public sealed class WebArchiveInfo
{
    public required string Path { get; init; }

    public IReadOnlyDictionary<string, int> RecordCountsByType { get; init; } =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    public int UniqueUrls { get; init; }

    public long TotalBytes { get; init; }

    public DateTimeOffset? Earliest { get; init; }

    public DateTimeOffset? Latest { get; init; }

    public string? CdxPath { get; init; }
}

public sealed class WebArchiveSearchHit
{
    public required string Url { get; init; }

    public string? MimeType { get; init; }

    public int? StatusCode { get; init; }

    public DateTimeOffset? Timestamp { get; init; }

    public string? Digest { get; init; }

    public long Length { get; init; }

    public long Offset { get; init; }

    public string? Filename { get; init; }
}

public sealed class WebArchiveExportItem
{
    public required string Url { get; init; }

    public required string ContentType { get; init; }

    public required byte[] Payload { get; init; }

    public string? OutputPath { get; init; }
}

public sealed class WebArchiveVerifyResult
{
    public required string Path { get; init; }

    public bool Passed { get; init; }

    public int RecordsChecked { get; init; }

    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
}

public sealed class WaybackSnapshot
{
    public required string Url { get; init; }

    public bool Available { get; init; }

    public string? SnapshotUrl { get; init; }

    public string? Timestamp { get; init; }

    public int? Status { get; init; }
}

public sealed class WaybackCdxEntry
{
    public required string Url { get; init; }

    public required string Timestamp { get; init; }

    public string? MimeType { get; init; }

    public string? StatusCode { get; init; }

    public string? Digest { get; init; }
}

public sealed class WaybackSubmitResult
{
    public required string Url { get; init; }

    public required string SaveUrl { get; init; }

    public int StatusCode { get; init; }

    public bool Submitted { get; init; }
}

public sealed class ArchiveToolRequest
{
    public required string FileName { get; init; }

    public required IReadOnlyList<string> Arguments { get; init; }

    public string? WorkingDirectory { get; init; }

    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    public string? PipeFromFileName { get; init; }

    public IReadOnlyList<string>? PipeFromArguments { get; init; }
}

public sealed class ArchiveToolResult
{
    public required int ExitCode { get; init; }

    public required string StandardOutput { get; init; }

    public required string StandardError { get; init; }

    public bool Succeeded => ExitCode == 0;
}

public enum MediaArchiveKind
{
    Auto,
    Video,
    Audio,
    Gallery,
    Livestream,
}

public sealed class MediaArchiveRequest
{
    public required IReadOnlyList<Uri> Urls { get; init; }

    public MediaArchiveKind Kind { get; init; } = MediaArchiveKind.Auto;

    public required string OutputPath { get; init; }

    public string Quality { get; init; } = "best";

    public string? Container { get; init; }

    public bool EmbedMetadata { get; init; } = true;

    public bool Subtitles { get; init; }

    public string? DownloadArchiveFile { get; init; }

    public bool LiveFromStart { get; init; }

    public bool WaitForLive { get; init; }

    public bool AudioOnly { get; init; }

    public bool Gallery { get; init; }

    public int? MaxItems { get; init; }

    public string? RateLimit { get; init; }

    public string? CookiesFromBrowser { get; init; }

    public string? CookiesFile { get; init; }
}

public sealed class MediaArchiveResult
{
    public required string OutputPath { get; init; }

    public required string ManifestPath { get; init; }

    public required string Kind { get; init; }

    public required string Tool { get; init; }

    public IReadOnlyList<string> Files { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
}

public sealed class ArchiveManifest
{
    public string SourceUrl { get; set; } = string.Empty;

    public DateTimeOffset Timestamp { get; set; }

    public string Tool { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public List<ArchiveManifestFile> Files { get; set; } = new();
}

public sealed class ArchiveManifestFile
{
    public string Path { get; set; } = string.Empty;

    public string Sha256 { get; set; } = string.Empty;

    public long Bytes { get; set; }
}

public sealed class MediaArchiveVerifyResult
{
    public required string ManifestPath { get; init; }

    public bool Passed { get; init; }

    public int FilesChecked { get; init; }

    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
}

public sealed class DiscDriveInfo
{
    public int DiscIndex { get; init; }

    public required string DevicePath { get; init; }

    public string? DriveName { get; init; }

    public string? DiscTitle { get; init; }

    public string? MediaState { get; init; }
}

public sealed class DiscTitleInfo
{
    public int TitleId { get; init; }

    public string? Name { get; init; }

    public string? Duration { get; init; }

    public int Chapters { get; init; }

    public long SizeBytes { get; init; }

    public IReadOnlyList<string> AudioStreams { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> SubtitleStreams { get; init; } = Array.Empty<string>();
}

public enum DiscKind
{
    Auto,
    Bluray,
    Dvd,
    AudioCd,
}

public enum DiscBackend
{
    Auto,
    MakeMkv,
    OpenSource,
}

public enum DiscAudioFormat
{
    Flac,
    Wav,
    Opus,
}

public sealed class DiscArchiveRequest
{
    public string Drive { get; init; } = "/dev/sr0";

    public int DiscIndex { get; init; }

    public DiscKind Kind { get; init; } = DiscKind.Auto;

    public string? OutputPath { get; init; }

    public string Titles { get; init; } = "all";

    public int MinLengthSeconds { get; init; } = 120;

    public bool Backup { get; init; }

    public DiscAudioFormat AudioFormat { get; init; } = DiscAudioFormat.Flac;

    public DiscBackend Backend { get; init; } = DiscBackend.Auto;
}

public sealed class DiscArchiveResult
{
    public required string OutputPath { get; init; }

    public required string ManifestPath { get; init; }

    public required string Kind { get; init; }

    public required string Backend { get; init; }

    public IReadOnlyList<string> Files { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
}

public static class ArchiveDefaults
{
    public const string UserAgent = "DotShell.Archive/1.0 (NixOS; +https://dotshell.local)";
}

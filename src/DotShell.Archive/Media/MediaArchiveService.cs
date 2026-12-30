// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Archive.Abstractions;
using DotShell.Archive.Models;
using DotShell.Archive.Runtime;

namespace DotShell.Archive.Media;

public sealed class MediaArchiveRouter
{
    private readonly IReadOnlyList<IMediaArchiverStrategy> _strategies;

    public MediaArchiveRouter(IEnumerable<IMediaArchiverStrategy>? strategies = null)
    {
        _strategies = (strategies ?? DefaultStrategies()).ToList();
    }

    public static IReadOnlyList<IMediaArchiverStrategy> DefaultStrategies() =>
        new IMediaArchiverStrategy[]
        {
            new GalleryArchiverStrategy(),
            new LivestreamArchiverStrategy(),
            new AudioArchiverStrategy(),
            new VideoArchiverStrategy(),
        };

    public MediaArchiveKind ResolveKind(MediaArchiveRequest request)
    {
        if (request.Kind != MediaArchiveKind.Auto)
        {
            return request.Kind;
        }

        if (request.Gallery || request.Urls.Any(GalleryArchiverStrategy.LooksLikeGallery))
        {
            return MediaArchiveKind.Gallery;
        }

        if (request.WaitForLive || request.LiveFromStart)
        {
            return MediaArchiveKind.Livestream;
        }

        if (request.AudioOnly || IsAudioQuality(request.Quality))
        {
            return MediaArchiveKind.Audio;
        }

        return MediaArchiveKind.Video;
    }

    public IMediaArchiverStrategy Resolve(MediaArchiveRequest request)
    {
        MediaArchiveKind kind = ResolveKind(request);
        IMediaArchiverStrategy? strategy = _strategies.FirstOrDefault(s => s.Kind == kind);
        return strategy ?? throw new InvalidOperationException($"No media archiver strategy for {kind}.");
    }

    internal static bool IsAudioQuality(string quality)
    {
        return quality.StartsWith("audio-", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class MediaArchiveService
{
    private readonly IArchiveToolRunner _runner;
    private readonly MediaArchiveRouter _router;

    public MediaArchiveService(IArchiveToolRunner runner, MediaArchiveRouter? router = null)
    {
        _runner = runner;
        _router = router ?? new MediaArchiveRouter();
    }

    public MediaArchiveResult Archive(MediaArchiveRequest request)
    {
        Directory.CreateDirectory(request.OutputPath);
        IMediaArchiverStrategy strategy = _router.Resolve(request);
        return strategy.Archive(request, _runner);
    }

    public IReadOnlyList<ArchiveManifest> List(string directory) => ArchiveManifestStore.List(directory);

    public MediaArchiveVerifyResult Verify(string path) => ArchiveManifestStore.Verify(path);
}

internal static class MediaToolArguments
{
    public static List<string> YtDlp(MediaArchiveRequest request, Uri url, bool audioOnly, bool livestream)
    {
        var args = new List<string>
        {
            "--no-progress",
            "--newline",
            "-o", Path.Combine(request.OutputPath, "%(title)s [%(id)s].%(ext)s"),
        };

        if (!string.IsNullOrEmpty(request.DownloadArchiveFile))
        {
            args.Add("--download-archive");
            args.Add(request.DownloadArchiveFile);
        }

        if (request.EmbedMetadata)
        {
            args.Add("--embed-metadata");
            args.Add("--embed-chapters");
            args.Add("--embed-thumbnail");
            args.Add("--write-info-json");
            args.Add("--write-thumbnail");
        }

        if (request.Subtitles)
        {
            args.Add("--write-subs");
            args.Add("--embed-subs");
            args.Add("--all-subs");
        }

        if (request.MaxItems is int maxItems)
        {
            args.Add("--max-downloads");
            args.Add(maxItems.ToString());
        }

        if (!string.IsNullOrEmpty(request.RateLimit))
        {
            args.Add("--limit-rate");
            args.Add(request.RateLimit);
        }

        if (!string.IsNullOrEmpty(request.CookiesFromBrowser))
        {
            args.Add("--cookies-from-browser");
            args.Add(request.CookiesFromBrowser);
        }

        if (!string.IsNullOrEmpty(request.CookiesFile))
        {
            args.Add("--cookies");
            args.Add(request.CookiesFile);
        }

        if (!string.IsNullOrEmpty(request.Container))
        {
            args.Add("--merge-output-format");
            args.Add(request.Container);
        }

        ApplyQuality(args, request.Quality, audioOnly);

        if (livestream)
        {
            if (request.LiveFromStart)
            {
                args.Add("--live-from-start");
            }

            if (request.WaitForLive)
            {
                args.Add("--wait-for-video");
                args.Add("30");
            }

            args.Add("--hls-use-mpegts");
        }

        args.Add(url.AbsoluteUri);
        return args;
    }

    public static void ApplyQuality(List<string> args, string quality, bool audioOnly)
    {
        switch (quality.ToLowerInvariant())
        {
            case "1080p":
                args.Add("-f");
                args.Add("bestvideo[height<=1080]+bestaudio/best[height<=1080]");
                break;
            case "720p":
                args.Add("-f");
                args.Add("bestvideo[height<=720]+bestaudio/best[height<=720]");
                break;
            case "480p":
                args.Add("-f");
                args.Add("bestvideo[height<=480]+bestaudio/best[height<=480]");
                break;
            case "audio-flac":
                args.Add("-x");
                args.Add("--audio-format");
                args.Add("flac");
                break;
            case "audio-opus":
                args.Add("-x");
                args.Add("--audio-format");
                args.Add("opus");
                break;
            case "audio-mp3":
                args.Add("-x");
                args.Add("--audio-format");
                args.Add("mp3");
                break;
            default:
                if (audioOnly)
                {
                    args.Add("-x");
                    args.Add("--audio-format");
                    args.Add("best");
                }
                else
                {
                    args.Add("-f");
                    args.Add("best");
                }

                break;
        }
    }
}

public sealed class VideoArchiverStrategy : IMediaArchiverStrategy
{
    public MediaArchiveKind Kind => MediaArchiveKind.Video;

    public bool CanHandle(MediaArchiveRequest request) => true;

    public MediaArchiveResult Archive(MediaArchiveRequest request, IArchiveToolRunner runner)
    {
        return RunYtDlp(request, runner, MediaArchiveKind.Video, audioOnly: false, livestream: false);
    }

    internal static MediaArchiveResult RunYtDlp(
        MediaArchiveRequest request,
        IArchiveToolRunner runner,
        MediaArchiveKind kind,
        bool audioOnly,
        bool livestream)
    {
        var errors = new List<string>();
        foreach (Uri url in request.Urls)
        {
            List<string> args = MediaToolArguments.YtDlp(request, url, audioOnly, livestream);
            ArchiveToolResult result = runner.Run(new ArchiveToolRequest
            {
                FileName = "yt-dlp",
                Arguments = args,
                WorkingDirectory = request.OutputPath,
            });
            if (!result.Succeeded)
            {
                errors.Add($"{url}: {result.StandardError}".Trim());
            }
        }

        ArchiveManifest manifest = ArchiveManifestStore.FromDirectory(
            request.OutputPath,
            string.Join(' ', request.Urls.Select(u => u.AbsoluteUri)),
            "yt-dlp",
            kind.ToString());
        string manifestPath = ArchiveManifestStore.Write(request.OutputPath, manifest);
        return new MediaArchiveResult
        {
            OutputPath = request.OutputPath,
            ManifestPath = manifestPath,
            Kind = kind.ToString(),
            Tool = "yt-dlp",
            Files = manifest.Files.Select(f => f.Path).ToList(),
            Errors = errors,
        };
    }
}

public sealed class AudioArchiverStrategy : IMediaArchiverStrategy
{
    public MediaArchiveKind Kind => MediaArchiveKind.Audio;

    public bool CanHandle(MediaArchiveRequest request) => true;

    public MediaArchiveResult Archive(MediaArchiveRequest request, IArchiveToolRunner runner)
    {
        return VideoArchiverStrategy.RunYtDlp(request, runner, MediaArchiveKind.Audio, audioOnly: true, livestream: false);
    }
}

public sealed class GalleryArchiverStrategy : IMediaArchiverStrategy
{
    public MediaArchiveKind Kind => MediaArchiveKind.Gallery;

    public bool CanHandle(MediaArchiveRequest request) => true;

    public MediaArchiveResult Archive(MediaArchiveRequest request, IArchiveToolRunner runner)
    {
        var errors = new List<string>();
        foreach (Uri url in request.Urls)
        {
            var args = new List<string> { "--dest", request.OutputPath };
            if (request.MaxItems is int maxItems)
            {
                args.Add("--range");
                args.Add("1-" + maxItems);
            }

            if (!string.IsNullOrEmpty(request.RateLimit))
            {
                args.Add("--limit-rate");
                args.Add(request.RateLimit);
            }

            if (!string.IsNullOrEmpty(request.DownloadArchiveFile))
            {
                args.Add("--download-archive");
                args.Add(request.DownloadArchiveFile);
            }

            if (!string.IsNullOrEmpty(request.CookiesFile))
            {
                args.Add("--cookies");
                args.Add(request.CookiesFile);
            }

            if (request.EmbedMetadata)
            {
                args.Add("--write-metadata");
            }

            args.Add(url.AbsoluteUri);
            ArchiveToolResult result = runner.Run(new ArchiveToolRequest
            {
                FileName = "gallery-dl",
                Arguments = args,
                WorkingDirectory = request.OutputPath,
            });
            if (!result.Succeeded)
            {
                errors.Add($"{url}: {result.StandardError}".Trim());
            }
        }

        ArchiveManifest manifest = ArchiveManifestStore.FromDirectory(
            request.OutputPath,
            string.Join(' ', request.Urls.Select(u => u.AbsoluteUri)),
            "gallery-dl",
            MediaArchiveKind.Gallery.ToString());
        string manifestPath = ArchiveManifestStore.Write(request.OutputPath, manifest);
        return new MediaArchiveResult
        {
            OutputPath = request.OutputPath,
            ManifestPath = manifestPath,
            Kind = MediaArchiveKind.Gallery.ToString(),
            Tool = "gallery-dl",
            Files = manifest.Files.Select(f => f.Path).ToList(),
            Errors = errors,
        };
    }

    public static bool LooksLikeGallery(Uri url)
    {
        string host = url.Host;
        string path = url.AbsolutePath;
        string[] hosts =
        {
            "imgur.com", "flickr.com", "deviantart.com", "artstation.com", "pixiv.net",
            "danbooru.donmai.us", "gelbooru.com", "konachan.com", "yande.re",
        };
        return hosts.Any(h => host.Equals(h, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase))
            || path.Contains("/gallery/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/album/", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class LivestreamArchiverStrategy : IMediaArchiverStrategy
{
    public MediaArchiveKind Kind => MediaArchiveKind.Livestream;

    public bool CanHandle(MediaArchiveRequest request) => true;

    public MediaArchiveResult Archive(MediaArchiveRequest request, IArchiveToolRunner runner)
    {
        var errors = new List<string>();
        string container = string.IsNullOrEmpty(request.Container) ? "mkv" : request.Container;
        foreach (Uri url in request.Urls)
        {
            string output = Path.Combine(request.OutputPath, ArchivePaths.SanitizeFileName(url.Host) + "-live." + container);
            bool useStreamlink = runner.ExistsOnPath("streamlink") && !request.LiveFromStart;
            ArchiveToolResult result;
            if (useStreamlink)
            {
                result = runner.Run(new ArchiveToolRequest
                {
                    FileName = "ffmpeg",
                    Arguments = new[]
                    {
                        "-y", "-i", "pipe:0", "-c", "copy",
                        "-f", container == "ts" ? "mpegts" : "matroska",
                        output,
                    },
                    WorkingDirectory = request.OutputPath,
                    PipeFromFileName = "streamlink",
                    PipeFromArguments = BuildStreamlinkArgs(request, url),
                });
            }
            else
            {
                List<string> args = MediaToolArguments.YtDlp(request, url, audioOnly: false, livestream: true);
                int outputIndex = args.IndexOf("-o");
                if (outputIndex >= 0 && outputIndex + 1 < args.Count)
                {
                    args[outputIndex + 1] = output;
                }

                result = runner.Run(new ArchiveToolRequest
                {
                    FileName = "yt-dlp",
                    Arguments = args,
                    WorkingDirectory = request.OutputPath,
                });
            }

            if (!result.Succeeded)
            {
                errors.Add($"{url}: {result.StandardError}".Trim());
            }
        }

        ArchiveManifest manifest = ArchiveManifestStore.FromDirectory(
            request.OutputPath,
            string.Join(' ', request.Urls.Select(u => u.AbsoluteUri)),
            runner.ExistsOnPath("streamlink") && !request.LiveFromStart ? "streamlink+ffmpeg" : "yt-dlp",
            MediaArchiveKind.Livestream.ToString());
        string manifestPath = ArchiveManifestStore.Write(request.OutputPath, manifest);
        return new MediaArchiveResult
        {
            OutputPath = request.OutputPath,
            ManifestPath = manifestPath,
            Kind = MediaArchiveKind.Livestream.ToString(),
            Tool = manifest.Tool,
            Files = manifest.Files.Select(f => f.Path).ToList(),
            Errors = errors,
        };
    }

    private static List<string> BuildStreamlinkArgs(MediaArchiveRequest request, Uri url)
    {
        var args = new List<string> { "--stdout" };
        if (request.WaitForLive)
        {
            args.Add("--retry-open");
            args.Add("30");
        }

        args.Add(url.AbsoluteUri);
        args.Add(string.IsNullOrEmpty(request.Quality) ? "best" : request.Quality);
        return args;
    }
}

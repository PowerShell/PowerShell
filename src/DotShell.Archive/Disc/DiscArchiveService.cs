// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Archive.Abstractions;
using DotShell.Archive.Media;
using DotShell.Archive.Models;
using DotShell.Archive.Runtime;

namespace DotShell.Archive.Disc;

public sealed class DiscInspector : IDiscInspector
{
    private readonly IArchiveToolRunner _runner;

    public DiscInspector(IArchiveToolRunner runner)
    {
        _runner = runner;
    }

    public IReadOnlyList<DiscDriveInfo> ListDrives()
    {
        if (_runner.ExistsOnPath("makemkvcon"))
        {
            ArchiveToolResult result = _runner.Run(new ArchiveToolRequest
            {
                FileName = "makemkvcon",
                Arguments = new[] { "-r", "--cache=1", "info", "disc:9999" },
            });
            IReadOnlyList<DiscDriveInfo> parsed = MakeMkvOutputParser.ParseDrives(result.StandardOutput + "\n" + result.StandardError);
            if (parsed.Count > 0)
            {
                return parsed;
            }
        }

        var drives = new List<DiscDriveInfo>();
        if (Directory.Exists("/dev"))
        {
            int index = 0;
            foreach (string device in Directory.GetFiles("/dev", "sr*").OrderBy(p => p, StringComparer.Ordinal))
            {
                drives.Add(new DiscDriveInfo
                {
                    DiscIndex = index++,
                    DevicePath = device,
                    DriveName = Path.GetFileName(device),
                    MediaState = "unknown",
                });
            }
        }

        return drives;
    }

    public IReadOnlyList<DiscTitleInfo> ListTitles(string drive, int discIndex, int minLengthSeconds)
    {
        if (_runner.ExistsOnPath("makemkvcon"))
        {
            ArchiveToolResult result = _runner.Run(new ArchiveToolRequest
            {
                FileName = "makemkvcon",
                Arguments = new[] { "-r", "info", "disc:" + discIndex },
            });
            IReadOnlyList<DiscTitleInfo> titles = MakeMkvOutputParser.ParseTitles(result.StandardOutput, minLengthSeconds);
            if (titles.Count > 0)
            {
                return titles;
            }
        }

        if (_runner.ExistsOnPath("lsdvd"))
        {
            ArchiveToolResult result = _runner.Run(new ArchiveToolRequest
            {
                FileName = "lsdvd",
                Arguments = new[] { "-x", drive },
            });
            IReadOnlyList<DiscTitleInfo> titles = LsdvdParser.ParseTitles(result.StandardOutput, minLengthSeconds);
            if (titles.Count > 0)
            {
                return titles;
            }
        }

        if (_runner.ExistsOnPath("cdparanoia"))
        {
            ArchiveToolResult result = _runner.Run(new ArchiveToolRequest
            {
                FileName = "cdparanoia",
                Arguments = new[] { "-Q", "-d", drive },
            });
            return CdparanoiaParser.ParseTracks(result.StandardOutput + "\n" + result.StandardError);
        }

        return Array.Empty<DiscTitleInfo>();
    }
}

public sealed class DiscRipper : IDiscRipper
{
    public const string MissingMakeMkvHint =
        "Blu-ray ripping requires makemkvcon. Enable it with programs.dotshell.archive.enableMakeMkv = true;";

    private readonly IArchiveToolRunner _runner;
    private readonly IDiscInspector _inspector;

    public DiscRipper(IArchiveToolRunner runner, IDiscInspector inspector)
    {
        _runner = runner;
        _inspector = inspector;
    }

    public DiscArchiveResult Rip(DiscArchiveRequest request)
    {
        DiscKind kind = ResolveKind(request);
        string title = GuessTitle(request, kind);
        string output = request.OutputPath ?? ArchivePaths.GetDiscRoot(title);
        Directory.CreateDirectory(output);

        var errors = new List<string>();
        string backend;
        if (kind == DiscKind.AudioCd)
        {
            backend = "OpenSource";
            RipAudioCd(request, output, errors);
        }
        else if (request.Backup)
        {
            backend = Backup(request, kind, output, errors);
        }
        else
        {
            backend = RipVideoDisc(request, kind, output, errors);
        }

        ArchiveManifest manifest = ArchiveManifestStore.FromDirectory(output, request.Drive, backend, kind.ToString());
        string manifestPath = ArchiveManifestStore.Write(output, manifest);
        return new DiscArchiveResult
        {
            OutputPath = output,
            ManifestPath = manifestPath,
            Kind = kind.ToString(),
            Backend = backend,
            Files = manifest.Files.Select(f => f.Path).ToList(),
            Errors = errors,
        };
    }

    internal DiscKind ResolveKind(DiscArchiveRequest request)
    {
        if (request.Kind != DiscKind.Auto)
        {
            return request.Kind;
        }

        if (_runner.ExistsOnPath("cdparanoia"))
        {
            ArchiveToolResult toc = _runner.Run(new ArchiveToolRequest
            {
                FileName = "cdparanoia",
                Arguments = new[] { "-Q", "-d", request.Drive },
            });
            if (CdparanoiaParser.ParseTracks(toc.StandardOutput + toc.StandardError).Count > 0
                && !_runner.ExistsOnPath("lsdvd"))
            {
                return DiscKind.AudioCd;
            }
        }

        if (_runner.ExistsOnPath("lsdvd"))
        {
            ArchiveToolResult dvd = _runner.Run(new ArchiveToolRequest
            {
                FileName = "lsdvd",
                Arguments = new[] { request.Drive },
            });
            if (dvd.Succeeded || dvd.StandardOutput.Contains("Disc Title", StringComparison.OrdinalIgnoreCase))
            {
                return DiscKind.Dvd;
            }
        }

        return DiscKind.Bluray;
    }

    public IReadOnlyList<ArchiveToolRequest> BuildPlan(DiscArchiveRequest request, DiscKind kind, string output)
    {
        var plan = new List<ArchiveToolRequest>();
        if (kind == DiscKind.AudioCd)
        {
            plan.AddRange(BuildAudioCdPlan(request, output));
            return plan;
        }

        bool makeMkv = ShouldUseMakeMkv(request, kind);
        if (request.Backup)
        {
            if (makeMkv)
            {
                plan.Add(new ArchiveToolRequest
                {
                    FileName = "makemkvcon",
                    Arguments = new[] { "-r", "backup", "--decrypt", "disc:" + request.DiscIndex, output },
                });
            }
            else if (kind == DiscKind.Dvd)
            {
                plan.Add(new ArchiveToolRequest
                {
                    FileName = "dvdbackup",
                    Arguments = new[] { "-M", "-i", request.Drive, "-o", output },
                });
            }

            return plan;
        }

        if (makeMkv)
        {
            IEnumerable<string> titles = ExpandTitles(request.Titles);
            foreach (string title in titles)
            {
                plan.Add(new ArchiveToolRequest
                {
                    FileName = "makemkvcon",
                    Arguments = new[]
                    {
                        "-r",
                        "--minlength=" + request.MinLengthSeconds,
                        "mkv",
                        "disc:" + request.DiscIndex,
                        title,
                        output,
                    },
                });
            }
        }
        else if (kind == DiscKind.Dvd)
        {
            plan.Add(new ArchiveToolRequest
            {
                FileName = "dvdbackup",
                Arguments = new[] { "-M", "-i", request.Drive, "-o", output },
            });
            plan.Add(new ArchiveToolRequest
            {
                FileName = "ffmpeg",
                Arguments = new[] { "-y", "-i", request.Drive, "-c", "copy", Path.Combine(output, "dvd-title.mkv") },
            });
        }

        return plan;
    }

    private string Backup(DiscArchiveRequest request, DiscKind kind, string output, List<string> errors)
    {
        bool makeMkv = ShouldUseMakeMkv(request, kind);
        if (!makeMkv && kind == DiscKind.Bluray)
        {
            throw new InvalidOperationException(MissingMakeMkvHint);
        }

        foreach (ArchiveToolRequest step in BuildPlan(request, kind, output))
        {
            RunStep(step, errors);
        }

        return makeMkv ? "MakeMkv" : "OpenSource";
    }

    private string RipVideoDisc(DiscArchiveRequest request, DiscKind kind, string output, List<string> errors)
    {
        bool makeMkv = ShouldUseMakeMkv(request, kind);
        if (!makeMkv && kind == DiscKind.Bluray)
        {
            throw new InvalidOperationException(MissingMakeMkvHint);
        }

        IReadOnlyList<ArchiveToolRequest> plan = BuildPlan(request, kind, output);
        if (plan.Count == 0)
        {
            throw new InvalidOperationException(MissingMakeMkvHint);
        }

        foreach (ArchiveToolRequest step in plan)
        {
            RunStep(step, errors);
        }

        return makeMkv ? "MakeMkv" : "OpenSource";
    }

    private void RipAudioCd(DiscArchiveRequest request, string output, List<string> errors)
    {
        foreach (ArchiveToolRequest step in BuildAudioCdPlan(request, output))
        {
            RunStep(step, errors);
        }
    }

    private static List<ArchiveToolRequest> BuildAudioCdPlan(DiscArchiveRequest request, string output)
    {
        var plan = new List<ArchiveToolRequest>
        {
            new()
            {
                FileName = "cdparanoia",
                Arguments = new[] { "-B", "-d", request.Drive },
                WorkingDirectory = output,
            },
        };

        string format = request.AudioFormat.ToString().ToLowerInvariant();
        if (request.AudioFormat == DiscAudioFormat.Flac)
        {
            plan.Add(new ArchiveToolRequest
            {
                FileName = "flac",
                Arguments = new[] { "--best", "--delete-input", "*.wav" },
                WorkingDirectory = output,
            });
        }
        else if (request.AudioFormat == DiscAudioFormat.Opus)
        {
            plan.Add(new ArchiveToolRequest
            {
                FileName = "ffmpeg",
                Arguments = new[] { "-y", "-i", "track01.cdda.wav", "-c:a", "libopus", Path.Combine(output, "track01.opus") },
                WorkingDirectory = output,
            });
        }

        _ = format;
        return plan;
    }

    private bool ShouldUseMakeMkv(DiscArchiveRequest request, DiscKind kind)
    {
        if (request.Backend == DiscBackend.OpenSource)
        {
            return false;
        }

        if (request.Backend == DiscBackend.MakeMkv)
        {
            return true;
        }

        return _runner.ExistsOnPath("makemkvcon") && kind is DiscKind.Bluray or DiscKind.Dvd or DiscKind.Auto;
    }

    private void RunStep(ArchiveToolRequest step, List<string> errors)
    {
        ArchiveToolResult result = _runner.Run(step);
        if (!result.Succeeded)
        {
            errors.Add($"{step.FileName}: {result.StandardError}".Trim());
        }
    }

    private string GuessTitle(DiscArchiveRequest request, DiscKind kind)
    {
        try
        {
            IReadOnlyList<DiscDriveInfo> drives = _inspector.ListDrives();
            DiscDriveInfo? match = drives.FirstOrDefault(d => d.DiscIndex == request.DiscIndex || d.DevicePath == request.Drive);
            if (!string.IsNullOrWhiteSpace(match?.DiscTitle))
            {
                return match!.DiscTitle!;
            }
        }
        catch
        {
            // Fall through to a generic name.
        }

        return kind + "-" + request.DiscIndex;
    }

    private static IEnumerable<string> ExpandTitles(string titles)
    {
        if (string.Equals(titles, "all", StringComparison.OrdinalIgnoreCase))
        {
            yield return "all";
            yield break;
        }

        foreach (string part in titles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            yield return part;
        }
    }
}

public sealed class DiscArchiveService
{
    private readonly IDiscInspector _inspector;
    private readonly IDiscRipper _ripper;
    private readonly MediaArchiveService _media;

    public DiscArchiveService(IArchiveToolRunner runner)
    {
        _inspector = new DiscInspector(runner);
        _ripper = new DiscRipper(runner, _inspector);
        _media = new MediaArchiveService(runner);
    }

    public IReadOnlyList<DiscDriveInfo> ListDrives() => _inspector.ListDrives();

    public IReadOnlyList<DiscTitleInfo> ListTitles(string drive, int discIndex, int minLengthSeconds) =>
        _inspector.ListTitles(drive, discIndex, minLengthSeconds);

    public DiscArchiveResult Rip(DiscArchiveRequest request) => _ripper.Rip(request);

    public MediaArchiveVerifyResult Verify(string path) => _media.Verify(path);
}

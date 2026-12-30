// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Management.Automation;
using DotShell.Archive.Media;
using DotShell.Archive.Models;
using DotShell.Archive.Runtime;

namespace DotShell.Archive.Cmdlets;

[Cmdlet(VerbsData.Save, "DotMediaArchive", SupportsShouldProcess = true)]
[Alias("archive-media", "archive-video", "archive-audio", "archive-gallery", "archive-stream")]
[OutputType(typeof(MediaArchiveResult))]
public sealed class SaveDotMediaArchiveCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public Uri[] Url { get; set; } = Array.Empty<Uri>();

    [Parameter]
    [ValidateSet("Auto", "Video", "Audio", "Gallery", "Livestream")]
    public string Kind { get; set; } = "Auto";

    [Parameter]
    public string? OutputPath { get; set; }

    [Parameter]
    public string Quality { get; set; } = "best";

    [Parameter]
    public string? Container { get; set; }

    [Parameter]
    public bool EmbedMetadata { get; set; } = true;

    [Parameter]
    public SwitchParameter Subtitles { get; set; }

    [Parameter]
    public string? DownloadArchiveFile { get; set; }

    [Parameter]
    public SwitchParameter LiveFromStart { get; set; }

    [Parameter]
    public SwitchParameter WaitForLive { get; set; }

    [Parameter]
    public SwitchParameter AudioOnly { get; set; }

    [Parameter]
    public SwitchParameter Gallery { get; set; }

    [Parameter]
    public int MaxItems { get; set; }

    [Parameter]
    public string? RateLimit { get; set; }

    [Parameter]
    public string? CookiesFromBrowser { get; set; }

    [Parameter]
    public string? CookiesFile { get; set; }

    private readonly List<Uri> _urls = new();

    protected override void ProcessRecord()
    {
        _urls.AddRange(Url);
    }

    protected override void EndProcessing()
    {
        if (_urls.Count == 0)
        {
            ThrowTerminatingError(new ErrorRecord(
                new ArgumentException("At least one -Url is required."),
                "SaveDotMediaArchiveMissingUrl",
                ErrorCategory.InvalidArgument,
                null));
        }

        string output = OutputPath ?? ArchivePaths.GetMediaRoot();
        if (!ShouldProcess(string.Join(", ", _urls.Select(u => u.AbsoluteUri)), "Save-DotMediaArchive"))
        {
            return;
        }

        var request = new MediaArchiveRequest
        {
            Urls = _urls,
            Kind = Enum.Parse<MediaArchiveKind>(Kind, ignoreCase: true),
            OutputPath = output,
            Quality = Quality,
            Container = Container,
            EmbedMetadata = EmbedMetadata,
            Subtitles = Subtitles,
            DownloadArchiveFile = DownloadArchiveFile,
            LiveFromStart = LiveFromStart,
            WaitForLive = WaitForLive,
            AudioOnly = AudioOnly,
            Gallery = Gallery,
            MaxItems = MyInvocation.BoundParameters.ContainsKey(nameof(MaxItems)) ? MaxItems : null,
            RateLimit = RateLimit,
            CookiesFromBrowser = CookiesFromBrowser,
            CookiesFile = CookiesFile,
        };

        WriteObject(new MediaArchiveService(ArchiveRuntime.ToolRunner).Archive(request));
    }
}

[Cmdlet(VerbsCommon.Get, "DotMediaArchive")]
[OutputType(typeof(ArchiveManifest))]
public sealed class GetDotMediaArchiveCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string? Path { get; set; }

    protected override void ProcessRecord()
    {
        string directory = Path ?? ArchivePaths.GetMediaRoot();
        foreach (ArchiveManifest manifest in new MediaArchiveService(ArchiveRuntime.ToolRunner).List(directory))
        {
            WriteObject(manifest);
        }
    }
}

[Cmdlet(VerbsDiagnostic.Test, "DotMediaArchive")]
[OutputType(typeof(MediaArchiveVerifyResult))]
public sealed class TestDotMediaArchiveCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    protected override void ProcessRecord()
    {
        WriteObject(new MediaArchiveService(ArchiveRuntime.ToolRunner).Verify(Path));
    }
}

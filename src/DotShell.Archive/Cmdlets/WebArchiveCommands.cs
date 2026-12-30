// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Management.Automation;
using DotShell.Archive.Models;
using DotShell.Archive.Runtime;
using DotShell.Archive.Web;

namespace DotShell.Archive.Cmdlets;

internal static class WebArchiveServices
{
    internal static WebArchiveService Service() => new(
        ArchiveRuntime.HttpClient,
        ArchiveRuntime.RobotsTxtParser,
        ArchiveRuntime.HtmlAssetExtractor,
        ArchiveRuntime.HtmlLinkRewriter);
}

[Cmdlet(VerbsData.Save, "DotWebArchive", SupportsShouldProcess = true)]
[Alias("warc", "archive-site")]
[OutputType(typeof(WebArchiveResult))]
public sealed class SaveDotWebArchiveCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public Uri[] Url { get; set; } = Array.Empty<Uri>();

    [Parameter]
    public string? OutputPath { get; set; }

    [Parameter]
    [ValidateSet("WarcGz", "Warc", "Mirror", "Both")]
    public string Format { get; set; } = "WarcGz";

    [Parameter]
    public bool Deduplicate { get; set; } = true;

    [Parameter]
    public int MaxDepth { get; set; } = 2;

    [Parameter]
    public int MaxPages { get; set; } = 500;

    [Parameter]
    public long MaxBytes { get; set; }

    [Parameter]
    public string? IncludePattern { get; set; }

    [Parameter]
    public string? ExcludePattern { get; set; }

    [Parameter]
    public SwitchParameter SpanHosts { get; set; }

    [Parameter]
    public string[] AllowedDomains { get; set; } = Array.Empty<string>();

    [Parameter]
    public bool IncludeAssets { get; set; } = true;

    [Parameter]
    public int Concurrency { get; set; } = 4;

    [Parameter]
    public int DelayMs { get; set; } = 100;

    [Parameter]
    public SwitchParameter IgnoreRobotsTxt { get; set; }

    [Parameter]
    public string UserAgent { get; set; } = ArchiveDefaults.UserAgent;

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
                "SaveDotWebArchiveMissingUrl",
                ErrorCategory.InvalidArgument,
                null));
        }

        string output = OutputPath ?? Path.Combine(ArchivePaths.GetArchiveRoot(), "web", DateTime.UtcNow.ToString("yyyyMMddHHmmss"));
        if (!ShouldProcess(string.Join(", ", _urls.Select(u => u.AbsoluteUri)), "Save-DotWebArchive"))
        {
            return;
        }

        var options = new WebArchiveOptions
        {
            Urls = _urls,
            OutputPath = output,
            Format = Enum.Parse<WebArchiveFormat>(Format, ignoreCase: true),
            Deduplicate = Deduplicate,
            MaxDepth = MaxDepth,
            MaxPages = MaxPages,
            MaxBytes = MyInvocation.BoundParameters.ContainsKey(nameof(MaxBytes)) ? MaxBytes : null,
            IncludePattern = IncludePattern,
            ExcludePattern = ExcludePattern,
            SpanHosts = SpanHosts,
            AllowedDomains = AllowedDomains,
            IncludeAssets = IncludeAssets,
            Concurrency = Concurrency,
            DelayMs = DelayMs,
            IgnoreRobotsTxt = IgnoreRobotsTxt,
            UserAgent = UserAgent,
        };

        WriteObject(WebArchiveServices.Service().Save(options));
    }
}

[Cmdlet(VerbsCommon.Get, "DotWebArchive")]
[Alias("ls-warc")]
[OutputType(typeof(WebArchiveInfo))]
public sealed class GetDotWebArchiveCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    protected override void ProcessRecord()
    {
        WriteObject(WebArchiveServices.Service().Inspect(Path));
    }
}

[Cmdlet(VerbsCommon.Search, "DotWebArchive")]
[OutputType(typeof(WebArchiveSearchHit))]
public sealed class SearchDotWebArchiveCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    [Parameter]
    public string? UrlPattern { get; set; }

    [Parameter]
    public string? MimeType { get; set; }

    [Parameter]
    public int StatusCode { get; set; }

    [Parameter]
    public DateTimeOffset? Since { get; set; }

    [Parameter]
    public DateTimeOffset? Until { get; set; }

    protected override void ProcessRecord()
    {
        int? status = MyInvocation.BoundParameters.ContainsKey(nameof(StatusCode)) ? StatusCode : null;
        foreach (WebArchiveSearchHit hit in WebArchiveServices.Service().Search(Path, UrlPattern, MimeType, status, Since, Until))
        {
            WriteObject(hit);
        }
    }
}

[Cmdlet(VerbsData.Export, "DotWebArchive")]
[OutputType(typeof(WebArchiveExportItem))]
public sealed class ExportDotWebArchiveCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    [Parameter]
    public string? Url { get; set; }

    [Parameter]
    public string? Destination { get; set; }

    [Parameter]
    public SwitchParameter HtmlAndMediaOnly { get; set; }

    protected override void ProcessRecord()
    {
        foreach (WebArchiveExportItem item in WebArchiveServices.Service().Export(Path, Url, Destination, HtmlAndMediaOnly || string.IsNullOrEmpty(Url)))
        {
            WriteObject(item);
        }
    }
}

[Cmdlet(VerbsDiagnostic.Test, "DotWebArchive")]
[OutputType(typeof(WebArchiveVerifyResult))]
public sealed class TestDotWebArchiveCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    protected override void ProcessRecord()
    {
        WriteObject(WebArchiveServices.Service().Verify(Path));
    }
}

[Cmdlet(VerbsCommon.Get, "DotWaybackSnapshot")]
[OutputType(typeof(WaybackSnapshot))]
public sealed class GetDotWaybackSnapshotCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public Uri Url { get; set; } = null!;

    [Parameter]
    public SwitchParameter Cdx { get; set; }

    [Parameter]
    public DateTimeOffset? Since { get; set; }

    [Parameter]
    public DateTimeOffset? Until { get; set; }

    protected override void ProcessRecord()
    {
        if (Cdx)
        {
            foreach (WaybackCdxEntry entry in ArchiveRuntime.WaybackClient.SearchCdx(Url, Since, Until))
            {
                WriteObject(entry);
            }

            return;
        }

        WriteObject(ArchiveRuntime.WaybackClient.GetAvailability(Url));
    }
}

[Cmdlet(VerbsLifecycle.Submit, "DotWaybackUrl", SupportsShouldProcess = true)]
[OutputType(typeof(WaybackSubmitResult))]
public sealed class SubmitDotWaybackUrlCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public Uri Url { get; set; } = null!;

    protected override void ProcessRecord()
    {
        if (!ShouldProcess(Url.AbsoluteUri, "Submit to Wayback Machine Save Page Now"))
        {
            return;
        }

        WriteObject(ArchiveRuntime.WaybackClient.SavePageNow(Url));
    }
}

// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Management.Automation;
using DotShell.Docs.Models;
using DotShell.Docs.Runtime;
using DotShell.Docs.Services;

namespace DotShell.Docs.Cmdlets;

internal static class DocsCmdletServices
{
    internal static DocsetDiscoveryService Discovery() => new(DocsRuntime.IndexReader);

    internal static DocsetCatalogService Catalog() => new(DocsRuntime.CatalogClient);

    internal static DocsetSearchService Search() => new(DocsRuntime.IndexReader, Discovery());

    internal static DocsetInstallService Install() =>
        new(DocsRuntime.CatalogClient, DocsRuntime.ArchiveExtractor, Catalog(), Discovery());

    internal static DocsetOpenService Open() =>
        new(Search(), DocsRuntime.HtmlRenderer, DocsRuntime.BrowserLauncher);
}

[Cmdlet(VerbsCommon.Get, "DotDocset")]
[OutputType(typeof(DotDocset))]
public sealed class GetDotDocsetCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string[]? Name { get; set; }

    protected override void ProcessRecord()
    {
        foreach (DotDocset docset in DocsCmdletServices.Discovery().List(Name))
        {
            WriteObject(docset);
        }
    }
}

[Cmdlet(VerbsCommon.Find, "DotDocset")]
[OutputType(typeof(DotDocsetCatalogEntry))]
public sealed class FindDotDocsetCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string? Query { get; set; }

    [Parameter]
    public string? FeedUrl { get; set; }

    protected override void ProcessRecord()
    {
        try
        {
            foreach (DotDocsetCatalogEntry entry in DocsCmdletServices.Catalog().Find(Query, FeedUrl))
            {
                WriteObject(entry);
            }
        }
        catch (Exception ex)
        {
            WriteError(new ErrorRecord(ex, "FindDotDocsetFailed", ErrorCategory.ConnectionError, FeedUrl ?? Query));
        }
    }
}

[Cmdlet(VerbsLifecycle.Install, "DotDocset", SupportsShouldProcess = true)]
[OutputType(typeof(DotDocset))]
public sealed class InstallDotDocsetCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string? Name { get; set; }

    [Parameter]
    public string? ArchiveUrl { get; set; }

    [Parameter]
    public string? LocalPath { get; set; }

    [Parameter]
    public SwitchParameter Force { get; set; }

    protected override void ProcessRecord()
    {
        string target = Name ?? ArchiveUrl ?? LocalPath ?? "docset";
        if (!ShouldProcess(target, "Install docset"))
        {
            return;
        }

        try
        {
            WriteObject(DocsCmdletServices.Install().Install(Name, ArchiveUrl, LocalPath, Force));
        }
        catch (Exception ex)
        {
            ThrowTerminatingError(new ErrorRecord(ex, "InstallDotDocsetFailed", ErrorCategory.InvalidOperation, target));
        }
    }
}

[Cmdlet(VerbsLifecycle.Uninstall, "DotDocset", SupportsShouldProcess = true)]
public sealed class UninstallDotDocsetCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string[] Name { get; set; } = Array.Empty<string>();

    protected override void ProcessRecord()
    {
        foreach (string name in Name)
        {
            if (!ShouldProcess(name, "Uninstall docset"))
            {
                continue;
            }

            try
            {
                DocsCmdletServices.Install().Uninstall(name);
            }
            catch (Exception ex)
            {
                WriteError(new ErrorRecord(ex, "UninstallDotDocsetFailed", ErrorCategory.InvalidOperation, name));
            }
        }
    }
}

[Cmdlet(VerbsCommon.Search, "DotDoc")]
[Alias("doc", "sdoc")]
[OutputType(typeof(DotDocEntry))]
public sealed class SearchDotDocCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Query { get; set; } = string.Empty;

    [Parameter]
    public string[]? Docset { get; set; }

    [Parameter]
    public string[]? Type { get; set; }

    [Parameter]
    public int Limit { get; set; } = 50;

    protected override void ProcessRecord()
    {
        foreach (DotDocEntry entry in DocsCmdletServices.Search().Search(Query, Docset, Type, Limit))
        {
            WriteObject(entry);
        }
    }
}

[Cmdlet(VerbsCommon.Open, "DotDoc")]
[Alias("odoc")]
[OutputType(typeof(string))]
public sealed class OpenDotDocCommand : PSCmdlet
{
    [Parameter(ValueFromPipeline = true, Position = 0)]
    public DotDocEntry? Entry { get; set; }

    [Parameter]
    public string? Query { get; set; }

    [Parameter]
    public string? Docset { get; set; }

    [Parameter]
    public SwitchParameter Browser { get; set; }

    [Parameter]
    public SwitchParameter Raw { get; set; }

    [Parameter]
    public SwitchParameter Plain { get; set; }

    protected override void ProcessRecord()
    {
        try
        {
            DocsetOpenService opener = DocsCmdletServices.Open();
            DotDocEntry resolved = opener.Resolve(Entry, Query, Docset);
            WriteObject(opener.Open(resolved, Browser, Raw, Plain));
        }
        catch (Exception ex)
        {
            WriteError(new ErrorRecord(ex, "OpenDotDocFailed", ErrorCategory.InvalidOperation, Entry ?? (object?)Query));
        }
    }
}

[Cmdlet(VerbsCommon.New, "DotDocset", SupportsShouldProcess = true)]
[Alias("mkdocset")]
[OutputType(typeof(DocsetBuildResult))]
public sealed class NewDotDocsetCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public Uri Url { get; set; } = null!;

    [Parameter(Mandatory = true, Position = 1)]
    public string Name { get; set; } = string.Empty;

    [Parameter]
    public string? Identifier { get; set; }

    [Parameter]
    public string? PlatformFamily { get; set; }

    [Parameter]
    public string? OutputPath { get; set; }

    [Parameter]
    public int MaxDepth { get; set; } = 3;

    [Parameter]
    public int MaxPages { get; set; } = 500;

    [Parameter]
    public string[]? IncludePattern { get; set; }

    [Parameter]
    public string[]? ExcludePattern { get; set; }

    [Parameter]
    public int Concurrency { get; set; } = 4;

    [Parameter]
    public int DelayMs { get; set; } = 100;

    [Parameter]
    public SwitchParameter IgnoreRobotsTxt { get; set; }

    [Parameter]
    public SwitchParameter IncludeAssets { get; set; }

    [Parameter]
    public SwitchParameter Force { get; set; }

    protected override void ProcessRecord()
    {
        string output = string.IsNullOrWhiteSpace(OutputPath)
            ? DocsetSearchPaths.GetUserDocsetDirectory()
            : OutputPath;

        if (!ShouldProcess(Url.ToString(), $"Build docset '{Name}'"))
        {
            return;
        }

        try
        {
            var request = new DocsetBuildRequest
            {
                Url = Url,
                Name = Name,
                Identifier = Identifier,
                PlatformFamily = PlatformFamily,
                OutputDirectory = output,
                MaxDepth = MaxDepth,
                MaxPages = MaxPages,
                IncludePatterns = IncludePattern ?? Array.Empty<string>(),
                ExcludePatterns = ExcludePattern ?? Array.Empty<string>(),
                Concurrency = Concurrency,
                DelayMs = DelayMs,
                IgnoreRobotsTxt = IgnoreRobotsTxt,
                IncludeAssets = IncludeAssets,
                Force = Force,
            };

            DocsetBuildResult result = DocsRuntime.CreateBuilder().Build(request, (count, status) =>
            {
                WriteProgress(new ProgressRecord(0, "New-DotDocset", status)
                {
                    PercentComplete = Math.Min(99, count),
                });
            });

            WriteProgress(new ProgressRecord(0, "New-DotDocset", "Complete") { RecordType = ProgressRecordType.Completed });
            WriteObject(result);
        }
        catch (Exception ex)
        {
            ThrowTerminatingError(new ErrorRecord(ex, "NewDotDocsetFailed", ErrorCategory.InvalidOperation, Url));
        }
    }
}

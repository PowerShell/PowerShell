// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Management.Automation;
using DotShell.Org.Models;
using DotShell.Org.Runtime;
using DotShell.Org.Services;

namespace DotShell.Org.Cmdlets;

internal static class CmdletServices
{
    internal static OrgWorkspace Workspace() => new(OrgRuntime.Files);

    internal static string? ResolvePathValue(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is FileSystemInfo info)
        {
            return info.FullName;
        }

        if (value is OrgNode node)
        {
            return node.Path;
        }

        if (value is PSObject psObject)
        {
            object? path = psObject.Properties["Path"]?.Value ?? psObject.Properties["FullName"]?.Value;
            if (path is not null)
            {
                return path.ToString();
            }

            return psObject.BaseObject?.ToString();
        }

        return value.ToString();
    }
}

[Cmdlet(VerbsCommon.Get, "DotOrgNode")]
[Alias("org")]
[OutputType(typeof(OrgNode))]
public sealed class GetDotOrgNodeCommand : PSCmdlet
{
    [Parameter(Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("FullName")]
    public string? Path { get; set; }

    [Parameter]
    public string? Todo { get; set; }

    [Parameter]
    public string? Tag { get; set; }

    [Parameter]
    public string? Priority { get; set; }

    [Parameter]
    public string? Property { get; set; }

    [Parameter]
    public SwitchParameter Scheduled { get; set; }

    [Parameter]
    public SwitchParameter Deadline { get; set; }

    [Parameter]
    public int Level { get; set; }

    [Parameter]
    public string? Search { get; set; }

    protected override void ProcessRecord()
    {
        try
        {
            var service = new OrgQueryService(CmdletServices.Workspace());
            foreach (OrgNode node in service.Query(Path, new OrgQuery
            {
                Todo = Todo,
                Tag = Tag,
                Priority = Priority,
                Property = Property,
                Scheduled = Scheduled,
                Deadline = Deadline,
                Level = Level > 0 ? Level : null,
                Search = Search,
            }))
            {
                WriteObject(node);
            }
        }
        catch (Exception ex)
        {
            ThrowTerminatingError(new ErrorRecord(ex, "GetDotOrgNodeFailed", ErrorCategory.InvalidOperation, Path));
        }
    }
}

[Cmdlet(VerbsCommon.Get, "DotOrgAgenda")]
[Alias("agenda")]
[OutputType(typeof(OrgAgendaEntry))]
public sealed class GetDotOrgAgendaCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string? Path { get; set; }

    [Parameter]
    public int Days { get; set; } = 7;

    [Parameter]
    public SwitchParameter Today { get; set; }

    [Parameter]
    public SwitchParameter Overdue { get; set; }

    [Parameter]
    public SwitchParameter TodoOnly { get; set; }

    [Parameter]
    public string? Tag { get; set; }

    [Parameter]
    public string? Priority { get; set; }

    protected override void ProcessRecord()
    {
        try
        {
            var service = new OrgAgendaService(CmdletServices.Workspace(), OrgRuntime.Clock);
            foreach (OrgAgendaEntry entry in service.Build(Path, new OrgAgendaQuery
            {
                Days = Days,
                Today = Today,
                Overdue = Overdue,
                TodoOnly = TodoOnly,
                Tag = Tag,
                Priority = Priority,
            }))
            {
                WriteObject(entry);
            }
        }
        catch (Exception ex)
        {
            ThrowTerminatingError(new ErrorRecord(ex, "GetDotOrgAgendaFailed", ErrorCategory.InvalidOperation, Path));
        }
    }
}

[Cmdlet(VerbsCommon.Add, "DotOrgCapture", SupportsShouldProcess = true)]
[Alias("capture")]
[OutputType(typeof(OrgCaptureResult))]
public sealed class AddDotOrgCaptureCommand : PSCmdlet
{
    [Parameter]
    [ValidateSet("todo", "note", "journal", "meeting", "link")]
    public string Template { get; set; } = "todo";

    [Parameter(Mandatory = true, Position = 0)]
    public string Title { get; set; } = string.Empty;

    [Parameter]
    public string? Body { get; set; }

    [Parameter]
    public string? Tag { get; set; }

    [Parameter]
    public string? Priority { get; set; }

    [Parameter]
    public string? Scheduled { get; set; }

    [Parameter]
    public string? Deadline { get; set; }

    [Parameter]
    public string? File { get; set; }

    [Parameter]
    public string? Url { get; set; }

    protected override void ProcessRecord()
    {
        string target = File ?? (Template == "journal" ? OrgPaths.JournalFile : OrgPaths.InboxFile);
        if (!ShouldProcess(target, $"Capture {Template}"))
        {
            return;
        }

        var service = new OrgCaptureService(OrgRuntime.Files, OrgRuntime.Clock);
        WriteObject(service.Capture(new OrgCaptureRequest
        {
            Template = Template,
            Title = Title,
            Body = Body,
            Tag = Tag,
            Priority = Priority,
            Scheduled = Scheduled,
            Deadline = Deadline,
            File = File,
            Url = Url,
        }, whatIf: false));
    }
}

[Cmdlet(VerbsCommon.Set, "DotOrgTodo", SupportsShouldProcess = true)]
[OutputType(typeof(OrgTodoChangeResult))]
public sealed class SetDotOrgTodoCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    [Alias("FullName")]
    public string Path { get; set; } = string.Empty;

    [Parameter(Mandatory = true, Position = 1)]
    public string State { get; set; } = "DONE";

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public int Line { get; set; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    [Alias("Title")]
    public string? Headline { get; set; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Id { get; set; }

    protected override void ProcessRecord()
    {
        string resolved = OrgPaths.Expand(Path);
        if (!ShouldProcess(resolved, $"Set TODO {State}"))
        {
            return;
        }

        var service = new OrgTodoService(CmdletServices.Workspace(), OrgRuntime.Clock);
        WriteObject(service.SetTodo(resolved, State, Line > 0 ? Line : null, Headline, Id, whatIf: false));
    }
}

[Cmdlet(VerbsLifecycle.Start, "DotOrgClock", SupportsShouldProcess = true)]
[OutputType(typeof(OrgClockResult))]
public sealed class StartDotOrgClockCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    public string Path { get; set; } = string.Empty;

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public int Line { get; set; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    [Alias("Title")]
    public string? Headline { get; set; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Id { get; set; }

    protected override void ProcessRecord()
    {
        string resolved = OrgPaths.Expand(Path);
        if (!ShouldProcess(resolved, "Start clock"))
        {
            return;
        }

        var service = new OrgClockService(CmdletServices.Workspace(), OrgRuntime.Clock);
        WriteObject(service.Start(resolved, Line > 0 ? Line : null, Headline, Id, whatIf: false));
    }
}

[Cmdlet(VerbsLifecycle.Stop, "DotOrgClock", SupportsShouldProcess = true)]
[OutputType(typeof(OrgClockResult))]
public sealed class StopDotOrgClockCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    public string Path { get; set; } = string.Empty;

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public int Line { get; set; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    [Alias("Title")]
    public string? Headline { get; set; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Id { get; set; }

    protected override void ProcessRecord()
    {
        string resolved = OrgPaths.Expand(Path);
        if (!ShouldProcess(resolved, "Stop clock"))
        {
            return;
        }

        var service = new OrgClockService(CmdletServices.Workspace(), OrgRuntime.Clock);
        WriteObject(service.Stop(resolved, Line > 0 ? Line : null, Headline, Id, whatIf: false));
    }
}

[Cmdlet(VerbsCommon.Get, "DotOrgClockReport")]
[OutputType(typeof(OrgClockReportEntry))]
public sealed class GetDotOrgClockReportCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string? Path { get; set; }

    [Parameter]
    [ValidateSet("file", "headline", "tag")]
    public string GroupBy { get; set; } = "file";

    [Parameter]
    public DateTime? Since { get; set; }

    [Parameter]
    public DateTime? Until { get; set; }

    protected override void ProcessRecord()
    {
        var service = new OrgClockService(CmdletServices.Workspace(), OrgRuntime.Clock);
        foreach (OrgClockReportEntry entry in service.Report(Path, GroupBy, Since, Until))
        {
            WriteObject(entry);
        }
    }
}

[Cmdlet(VerbsLifecycle.Invoke, "DotOrgBabel", SupportsShouldProcess = true)]
[Alias("org-babel")]
[OutputType(typeof(OrgBabelResult))]
public sealed class InvokeDotOrgBabelCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string? Path { get; set; }

    [Parameter]
    public string? Name { get; set; }

    [Parameter]
    public string? Language { get; set; }

    [Parameter]
    public SwitchParameter UpdateResults { get; set; }

    protected override void ProcessRecord()
    {
        string target = Path ?? OrgPaths.Directory;
        if (!ShouldProcess(target, "Execute Babel blocks"))
        {
            return;
        }

        var service = new OrgBabelService(CmdletServices.Workspace(), OrgRuntime.Babel);
        foreach (OrgBabelResult result in service.Execute(Path, Name, Language, UpdateResults, whatIf: false))
        {
            WriteObject(result);
        }
    }
}

[Cmdlet(VerbsData.Export, "DotOrgTangle", SupportsShouldProcess = true)]
[Alias("tangle")]
[OutputType(typeof(OrgTangleResult))]
public sealed class ExportDotOrgTangleCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string? Path { get; set; }

    protected override void ProcessRecord()
    {
        string target = Path ?? OrgPaths.Directory;
        if (!ShouldProcess(target, "Tangle Org source blocks"))
        {
            return;
        }

        var workspace = CmdletServices.Workspace();
        var service = new OrgTangleService(workspace, OrgRuntime.Files);
        foreach (OrgTangleResult result in service.Tangle(Path, whatIf: false))
        {
            WriteObject(result);
        }
    }
}

[Cmdlet(VerbsData.Export, "DotOrg", SupportsShouldProcess = true)]
[Alias("org-export")]
[OutputType(typeof(OrgExportResult))]
public sealed class ExportDotOrgCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string? Path { get; set; }

    [Parameter]
    [ValidateSet("Markdown", "Html", "Json", "Ics")]
    public string Format { get; set; } = "Markdown";

    [Parameter]
    public string? OutputPath { get; set; }

    protected override void ProcessRecord()
    {
        string target = OutputPath ?? Path ?? OrgPaths.Directory;
        if (!ShouldProcess(target, $"Export {Format}"))
        {
            return;
        }

        var workspace = CmdletServices.Workspace();
        var service = new OrgExportService(workspace, OrgRuntime.Files, OrgRuntime.Clock);
        WriteObject(service.Export(Path, Format, OutputPath, whatIf: false));
    }
}

[Cmdlet(VerbsData.ConvertFrom, "DotOrgTable")]
[OutputType(typeof(PSObject))]
public sealed class ConvertFromDotOrgTableCommand : PSCmdlet
{
    [Parameter(Position = 0, ValueFromPipeline = true)]
    public string? InputObject { get; set; }

    [Parameter]
    public string? Path { get; set; }

    private readonly List<string> _pipeline = new();

    protected override void ProcessRecord()
    {
        if (!string.IsNullOrEmpty(InputObject))
        {
            _pipeline.Add(InputObject);
        }
    }

    protected override void EndProcessing()
    {
        var service = new OrgTableService(CmdletServices.Workspace());
        string? text = _pipeline.Count > 0 ? string.Join('\n', _pipeline) : null;
        foreach (IReadOnlyDictionary<string, string> row in service.Convert(Path, text))
        {
            var obj = new PSObject();
            foreach (KeyValuePair<string, string> pair in row)
            {
                obj.Properties.Add(new PSNoteProperty(pair.Key, pair.Value));
            }

            WriteObject(obj);
        }
    }
}

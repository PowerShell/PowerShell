// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Management.Automation;
using DotShell.Edit.Models;
using DotShell.Edit.Runtime;
using DotShell.Edit.Services;

namespace DotShell.Edit.Cmdlets;

internal static class CmdletServices
{
    internal static EditorLaunchService Editor() => new(EditorRuntime.Runner);

    internal static FormatService Formatter() => new(EditorRuntime.Runner);

    internal static FindFileService Finder() => new(EditorRuntime.Runner);

    internal static SearchTextService Searcher() => new(EditorRuntime.Runner);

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

        if (value is PSObject psObject)
        {
            object? fullName = psObject.Properties["FullName"]?.Value;
            if (fullName is not null && fullName is not PSObject)
            {
                return fullName.ToString();
            }

            object? path = psObject.Properties["Path"]?.Value;
            if (path is not null)
            {
                return path.ToString();
            }

            return psObject.BaseObject?.ToString();
        }

        return value.ToString();
    }

    internal static int? ResolveLineNumber(object? value)
    {
        if (value is PSObject psObject)
        {
            object? line = psObject.Properties["LineNumber"]?.Value;
            if (line is not null && int.TryParse(line.ToString(), out int parsed))
            {
                return parsed;
            }
        }

        return null;
    }
}

[Cmdlet(VerbsData.Edit, "DotFile")]
[Alias("edit", "ed")]
public sealed class EditDotFileCommand : PSCmdlet
{
    private readonly List<string> _paths = new();
    private int? _pipelineLine;

    [Parameter(ValueFromPipeline = true, ValueFromPipelineByPropertyName = true, Position = 0)]
    [Alias("FullName")]
    public object[]? Path { get; set; }

    [Parameter]
    [Alias("LineNumber")]
    public int Line { get; set; }

    [Parameter]
    public SwitchParameter Diff { get; set; }

    [Parameter]
    public SwitchParameter ReadOnly { get; set; }

    [Parameter]
    public SwitchParameter NoTree { get; set; }

    [Parameter]
    public string? Editor { get; set; }

    protected override void ProcessRecord()
    {
        if (Path is null || Path.Length == 0)
        {
            return;
        }

        foreach (object item in Path)
        {
            string? resolved = CmdletServices.ResolvePathValue(item);
            if (!string.IsNullOrWhiteSpace(resolved))
            {
                _paths.Add(resolved);
            }

            _pipelineLine ??= CmdletServices.ResolveLineNumber(item);
        }
    }

    protected override void EndProcessing()
    {
        if (_paths.Count == 0)
        {
            _paths.Add(SessionState.Path.CurrentFileSystemLocation.Path);
        }

        int? line = Line > 0 ? Line : _pipelineLine;
        try
        {
            var result = CmdletServices.Editor().Launch(new EditorLaunchRequest
            {
                Paths = _paths,
                Line = line,
                Diff = Diff,
                ReadOnly = ReadOnly,
                NoTree = NoTree,
                Editor = Editor,
                WorkingDirectory = SessionState.Path.CurrentFileSystemLocation.Path,
            });

            if (!result.Succeeded)
            {
                WriteError(new ErrorRecord(
                    new InvalidOperationException($"Editor exited with code {result.ExitCode}."),
                    "EditDotFileFailed",
                    ErrorCategory.InvalidResult,
                    _paths));
            }
        }
        catch (Exception ex)
        {
            ThrowTerminatingError(new ErrorRecord(ex, "EditDotFileFailed", ErrorCategory.InvalidOperation, _paths));
        }
    }
}

[Cmdlet(VerbsCommon.Format, "DotFile", SupportsShouldProcess = true)]
[OutputType(typeof(DotFormatResult))]
public sealed class FormatDotFileCommand : PSCmdlet
{
    [Parameter(Mandatory = true, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true, Position = 0)]
    [Alias("FullName")]
    public object[] Path { get; set; } = Array.Empty<object>();

    [Parameter]
    public SwitchParameter Check { get; set; }

    [Parameter]
    public string? Formatter { get; set; }

    protected override void ProcessRecord()
    {
        foreach (object item in Path)
        {
            string? resolved = CmdletServices.ResolvePathValue(item);
            if (string.IsNullOrWhiteSpace(resolved))
            {
                continue;
            }

            if (!ShouldProcess(resolved, Check ? "Check format" : "Format"))
            {
                WriteObject(new DotFormatResult
                {
                    Path = resolved,
                    Formatter = Formatter,
                    Changed = false,
                    Success = true,
                });
                continue;
            }

            WriteObject(CmdletServices.Formatter().Format(resolved, Check, Formatter, whatIf: false));
        }
    }
}

[Cmdlet(VerbsCommon.Find, "DotFile")]
[Alias("ff")]
[OutputType(typeof(DotFileMatch))]
public sealed class FindDotFileCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string? Path { get; set; }

    [Parameter(Position = 1)]
    public string? Pattern { get; set; }

    [Parameter]
    public string[]? Extension { get; set; }

    [Parameter]
    public SwitchParameter Hidden { get; set; }

    protected override void ProcessRecord()
    {
        try
        {
            foreach (DotFileMatch match in CmdletServices.Finder().Find(Path, Pattern, Extension, Hidden))
            {
                WriteObject(match);
            }
        }
        catch (Exception ex)
        {
            ThrowTerminatingError(new ErrorRecord(ex, "FindDotFileFailed", ErrorCategory.InvalidOperation, Path));
        }
    }
}

[Cmdlet(VerbsCommon.Search, "DotText")]
[Alias("fg")]
[OutputType(typeof(DotTextMatch))]
public sealed class SearchDotTextCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Pattern { get; set; } = string.Empty;

    [Parameter(Position = 1)]
    public string? Path { get; set; }

    [Parameter]
    public string[]? Glob { get; set; }

    [Parameter]
    public SwitchParameter CaseSensitive { get; set; }

    protected override void ProcessRecord()
    {
        try
        {
            foreach (DotTextMatch match in CmdletServices.Searcher().Search(Pattern, Path, Glob, CaseSensitive))
            {
                WriteObject(match);
            }
        }
        catch (Exception ex)
        {
            ThrowTerminatingError(new ErrorRecord(ex, "SearchDotTextFailed", ErrorCategory.InvalidOperation, Pattern));
        }
    }
}

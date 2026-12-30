// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Management.Automation;
using DotShell.Archive.Disc;
using DotShell.Archive.Models;
using DotShell.Archive.Runtime;

namespace DotShell.Archive.Cmdlets;

[Cmdlet(VerbsCommon.Get, "DotDiscDrive")]
[Alias("ls-disc")]
[OutputType(typeof(DiscDriveInfo))]
public sealed class GetDotDiscDriveCommand : PSCmdlet
{
    protected override void ProcessRecord()
    {
        foreach (DiscDriveInfo drive in new DiscArchiveService(ArchiveRuntime.ToolRunner).ListDrives())
        {
            WriteObject(drive);
        }
    }
}

[Cmdlet(VerbsCommon.Get, "DotDiscTitle")]
[OutputType(typeof(DiscTitleInfo))]
public sealed class GetDotDiscTitleCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string Drive { get; set; } = "/dev/sr0";

    [Parameter]
    public int DiscIndex { get; set; }

    [Parameter]
    public int MinLengthSeconds { get; set; } = 120;

    protected override void ProcessRecord()
    {
        foreach (DiscTitleInfo title in new DiscArchiveService(ArchiveRuntime.ToolRunner).ListTitles(Drive, DiscIndex, MinLengthSeconds))
        {
            WriteObject(title);
        }
    }
}

[Cmdlet(VerbsData.Save, "DotDiscArchive", SupportsShouldProcess = true)]
[Alias("rip-disc", "rip-dvd", "rip-bluray", "rip-cd")]
[OutputType(typeof(DiscArchiveResult))]
public sealed class SaveDotDiscArchiveCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string Drive { get; set; } = "/dev/sr0";

    [Parameter]
    public int DiscIndex { get; set; }

    [Parameter]
    [ValidateSet("Auto", "Bluray", "Dvd", "AudioCd")]
    public string Kind { get; set; } = "Auto";

    [Parameter]
    public string? OutputPath { get; set; }

    [Parameter]
    public string Titles { get; set; } = "all";

    [Parameter]
    public int MinLengthSeconds { get; set; } = 120;

    [Parameter]
    public SwitchParameter Backup { get; set; }

    [Parameter]
    [ValidateSet("flac", "wav", "opus")]
    public string AudioFormat { get; set; } = "flac";

    [Parameter]
    [ValidateSet("Auto", "MakeMkv", "OpenSource")]
    public string Backend { get; set; } = "Auto";

    protected override void ProcessRecord()
    {
        string target = OutputPath ?? Drive;
        if (!ShouldProcess(target, "Save-DotDiscArchive"))
        {
            return;
        }

        var request = new DiscArchiveRequest
        {
            Drive = Drive,
            DiscIndex = DiscIndex,
            Kind = Enum.Parse<DiscKind>(Kind, ignoreCase: true),
            OutputPath = OutputPath,
            Titles = Titles,
            MinLengthSeconds = MinLengthSeconds,
            Backup = Backup,
            AudioFormat = Enum.Parse<DiscAudioFormat>(AudioFormat, ignoreCase: true),
            Backend = Enum.Parse<DiscBackend>(Backend, ignoreCase: true),
        };

        try
        {
            WriteObject(new DiscArchiveService(ArchiveRuntime.ToolRunner).Rip(request));
        }
        catch (Exception ex)
        {
            ThrowTerminatingError(new ErrorRecord(ex, "SaveDotDiscArchiveFailed", ErrorCategory.InvalidOperation, Drive));
        }
    }
}

using System.Management.Automation;

namespace HelloCsharp;

[Cmdlet(VerbsCommon.Get, "HelloCsharp")]
[OutputType(typeof(string))]
public sealed class GetHelloCsharpCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string Name { get; set; } = "Dot Shell";

    protected override void ProcessRecord()
    {
        WriteObject($"Hello, {Name}, from a C# Dot Shell package.");
    }
}

// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Parsing;
using DotShell.Deploy.Runtime;

namespace DotShell.Deploy.Services;

public sealed class FleetDiscoveryService
{
    private readonly NixCli _cli;

    public FleetDiscoveryService(NixCli cli)
    {
        _cli = cli;
    }

    public IReadOnlyList<DotFleetNode> GetNodes(
        string flake = ".",
        IReadOnlyList<string>? names = null,
        IReadOnlyList<string>? tags = null,
        IReadOnlyList<string>? excludeTags = null)
    {
        using JsonDocument document = _cli.RunNixJson("eval", "--json", $"{flake}#dotDeploy");
        (_, IReadOnlyList<DotFleetNode> nodes) = FleetMetadataParser.Parse(document.RootElement.GetRawText(), flake);
        return FleetMetadataParser.Filter(nodes, names, tags, excludeTags);
    }
}

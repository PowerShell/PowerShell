// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Nix.Runtime;

namespace DotShell.Nix.Services;

public sealed class NixPackageInfo
{
    public required string Attribute { get; init; }
    public string? Name { get; init; }
    public string? Version { get; init; }
    public string? Description { get; init; }
}

public sealed class NixPackageService
{
    private readonly NixCli _cli;

    public NixPackageService(NixCli cli)
    {
        _cli = cli;
    }

    public IReadOnlyList<NixPackageInfo> Find(string query, string flake = "nixpkgs")
    {
        using JsonDocument document = _cli.RunNixJson("search", "--json", "--no-update-lock-file", flake, query);
        var results = new List<NixPackageInfo>();
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            JsonElement value = property.Value;
            results.Add(new NixPackageInfo
            {
                Attribute = property.Name,
                Name = TryGetString(value, "pname") ?? TryGetString(value, "name"),
                Version = TryGetString(value, "version"),
                Description = TryGetString(value, "description"),
            });
        }

        return results;
    }

    private static string? TryGetString(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value)
            ? value.GetString()
            : null;
    }
}

// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Nix.Runtime;

namespace DotShell.Nix.Services;

public sealed class NixDevEnvService
{
    private readonly NixCli _cli;

    public NixDevEnvService(NixCli cli)
    {
        _cli = cli;
    }

    public IReadOnlyDictionary<string, string> GetEnvironment(string flake = ".")
    {
        using JsonDocument document = _cli.RunNixJson("print-dev-env", "--json", "--no-update-lock-file", flake);
        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!document.RootElement.TryGetProperty("variables", out JsonElement variables) || variables.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("nix print-dev-env returned no variables.");
        }

        foreach (JsonProperty property in variables.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (property.Value.TryGetProperty("type", out JsonElement type) && type.GetString() == "exported" &&
                property.Value.TryGetProperty("value", out JsonElement value) && value.ValueKind == JsonValueKind.String)
            {
                merged[property.Name] = value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString();
            }
        }

        merged.TryAdd("IN_NIX_SHELL", "impure");
        return merged;
    }
}

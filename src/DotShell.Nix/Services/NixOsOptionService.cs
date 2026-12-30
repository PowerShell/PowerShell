// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Nix.Abstractions;
using DotShell.Nix.Runtime;

namespace DotShell.Nix.Services;

public sealed class NixOsOptionInfo
{
    public required string Name { get; init; }
    public string? Value { get; init; }
    public string? Description { get; init; }
    public string Source { get; init; } = "nixos-option";
}

public sealed class NixOsOptionService
{
    private readonly NixCli _cli;

    public NixOsOptionService(NixCli cli)
    {
        _cli = cli;
    }

    public NixOsOptionInfo Get(string option, string? flake = null, string? configuration = null)
    {
        if (!string.IsNullOrWhiteSpace(flake) && !string.IsNullOrWhiteSpace(configuration))
        {
            string attr = $"{flake}#nixosConfigurations.{configuration}.config.{option}";
            using JsonDocument document = _cli.RunNixJson("eval", "--json", "--no-update-lock-file", attr);
            return new NixOsOptionInfo
            {
                Name = option,
                Value = document.RootElement.ToString(),
                Source = "nix eval",
            };
        }

        NixCommandResult result = _cli.Run("nixos-option", new[] { option });
        NixCli.EnsureSuccess(result, "nixos-option");
        return ParseNixosOption(option, result.StandardOutput);
    }

    private static NixOsOptionInfo ParseNixosOption(string option, string output)
    {
        string? value = null;
        string? description = null;
        using var reader = new StringReader(output);
        string? line;
        string? pending = null;
        while ((line = reader.ReadLine()) is not null)
        {
            if (pending == "value" && !string.IsNullOrWhiteSpace(line) && !line.Contains(':'))
            {
                value = line.Trim();
                pending = null;
                continue;
            }

            if (pending == "description" && !string.IsNullOrWhiteSpace(line) && !line.StartsWith("Defined", StringComparison.OrdinalIgnoreCase))
            {
                description = line.Trim();
                pending = null;
                continue;
            }

            if (line.StartsWith("Value:", StringComparison.OrdinalIgnoreCase))
            {
                value = line["Value:".Length..].Trim();
                pending = string.IsNullOrEmpty(value) ? "value" : null;
            }
            else if (line.StartsWith("Description:", StringComparison.OrdinalIgnoreCase))
            {
                description = line["Description:".Length..].Trim();
                pending = string.IsNullOrEmpty(description) ? "description" : null;
            }
        }

        return new NixOsOptionInfo
        {
            Name = option,
            Value = value ?? output.Trim(),
            Description = description,
            Source = "nixos-option",
        };
    }
}

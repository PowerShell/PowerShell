// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Nix.Runtime;

namespace DotShell.Nix.Services;

public sealed class NixProfileElement
{
    public required string Name { get; init; }
    public string? StorePath { get; init; }
    public string? OriginalUrl { get; init; }
}

public sealed class NixProfileService
{
    private readonly NixCli _cli;

    public NixProfileService(NixCli cli)
    {
        _cli = cli;
    }

    public IReadOnlyList<NixProfileElement> List()
    {
        string profile = DotShellProfilePaths.GetUserProfileDirectory();
        using JsonDocument document = _cli.RunNixJson("profile", "list", "--json", "--profile", profile);
        return ParseElements(document);
    }

    public NixProfileElement Install(string installable)
    {
        ImperativeInstallPolicy.EnsureAllowed();
        string profile = DotShellProfilePaths.GetUserProfileDirectory();
        Directory.CreateDirectory(Path.GetDirectoryName(profile)!);
        var result = _cli.RunNix("profile", "install", "--profile", profile, "--no-update-lock-file", installable);
        NixCli.EnsureSuccess(result, "nix profile install");
        return new NixProfileElement { Name = installable, OriginalUrl = installable };
    }

    public void Uninstall(string name)
    {
        ImperativeInstallPolicy.EnsureAllowed();
        string profile = DotShellProfilePaths.GetUserProfileDirectory();
        var result = _cli.RunNix("profile", "remove", "--profile", profile, name);
        NixCli.EnsureSuccess(result, "nix profile remove");
    }

    private static IReadOnlyList<NixProfileElement> ParseElements(JsonDocument document)
    {
        var results = new List<NixProfileElement>();
        JsonElement root = document.RootElement;
        JsonElement elements = root;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("elements", out JsonElement nested))
        {
            elements = nested;
        }

        if (elements.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in elements.EnumerateObject())
            {
                results.Add(FromElement(property.Name, property.Value));
            }
        }
        else if (elements.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement item in elements.EnumerateArray())
            {
                results.Add(FromElement(index.ToString(), item));
                index++;
            }
        }

        return results;
    }

    private static NixProfileElement FromElement(string name, JsonElement value)
    {
        string? storePath = null;
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.TryGetProperty("storePaths", out JsonElement storePaths) && storePaths.ValueKind == JsonValueKind.Array && storePaths.GetArrayLength() > 0)
            {
                storePath = storePaths[0].GetString();
            }
            else if (value.TryGetProperty("storePath", out JsonElement single))
            {
                storePath = single.GetString();
            }
        }

        return new NixProfileElement
        {
            Name = name,
            StorePath = storePath,
            OriginalUrl = value.ValueKind == JsonValueKind.Object && value.TryGetProperty("originalUrl", out JsonElement url) ? url.GetString() : null,
        };
    }
}

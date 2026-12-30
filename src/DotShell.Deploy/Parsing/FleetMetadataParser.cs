// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Deploy.Domain;

namespace DotShell.Deploy.Parsing;

public static class FleetMetadataParser
{
    public static (DotDeployDefaults Defaults, IReadOnlyList<DotFleetNode> Nodes) Parse(string json, string flake = ".")
    {
        using JsonDocument document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        JsonElement root = document.RootElement;

        DotDeployDefaults defaults = ParseDefaults(root);
        var nodes = new List<DotFleetNode>();

        if (root.TryGetProperty("nodes", out JsonElement nodesElement) && nodesElement.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in nodesElement.EnumerateObject())
            {
                nodes.Add(ParseNode(property.Name, property.Value, defaults, flake));
            }
        }

        return (defaults, nodes);
    }

    public static IReadOnlyList<DotFleetNode> Filter(
        IEnumerable<DotFleetNode> nodes,
        IReadOnlyList<string>? names,
        IReadOnlyList<string>? tags,
        IReadOnlyList<string>? excludeTags)
    {
        IEnumerable<DotFleetNode> query = nodes;

        if (names is { Count: > 0 })
        {
            var set = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            query = query.Where(node => set.Contains(node.Name));
        }

        if (tags is { Count: > 0 })
        {
            query = query.Where(node => tags.All(tag => node.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)));
        }

        if (excludeTags is { Count: > 0 })
        {
            query = query.Where(node => !excludeTags.Any(tag => node.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)));
        }

        return query.ToList();
    }

    private static DotDeployDefaults ParseDefaults(JsonElement root)
    {
        if (!root.TryGetProperty("meta", out JsonElement meta)
            || !meta.TryGetProperty("defaults", out JsonElement defaults)
            || defaults.ValueKind != JsonValueKind.Object)
        {
            return new DotDeployDefaults();
        }

        return new DotDeployDefaults
        {
            SshUser = GetString(defaults, "sshUser") ?? "root",
            SshOpts = GetStringList(defaults, "sshOpts"),
            BuildOnTarget = GetBool(defaults, "buildOnTarget"),
            MagicRollback = GetBool(defaults, "magicRollback", true),
            AutoRollback = GetBool(defaults, "autoRollback", true),
            ConfirmTimeout = GetInt(defaults, "confirmTimeout", 30),
            ActivationTimeout = GetInt(defaults, "activationTimeout", 240),
            AllowLocalDeployment = GetBool(defaults, "allowLocalDeployment"),
        };
    }

    private static DotFleetNode ParseNode(string name, JsonElement element, DotDeployDefaults defaults, string flake)
    {
        var profiles = new Dictionary<string, DotFleetProfile>(StringComparer.Ordinal);
        if (element.TryGetProperty("profiles", out JsonElement profilesElement) && profilesElement.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty profile in profilesElement.EnumerateObject())
            {
                profiles[profile.Name] = ParseProfile(profile.Name, profile.Value, defaults);
            }
        }

        var keys = new Dictionary<string, DotFleetKey>(StringComparer.Ordinal);
        if (element.TryGetProperty("keys", out JsonElement keysElement) && keysElement.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty key in keysElement.EnumerateObject())
            {
                keys[key.Name] = ParseKey(key.Name, key.Value);
            }
        }

        DotFleetInstall? install = null;
        if (element.TryGetProperty("install", out JsonElement installElement) && installElement.ValueKind == JsonValueKind.Object)
        {
            install = new DotFleetInstall
            {
                DiskoConfig = GetString(installElement, "diskoConfig"),
                DiskoMode = GetString(installElement, "diskoMode") ?? "format,mount",
                KexecUrl = GetString(installElement, "kexecUrl"),
                ExtraFiles = GetString(installElement, "extraFiles"),
                HardwareConfigPath = GetString(installElement, "hardwareConfigPath"),
            };
        }

        return new DotFleetNode
        {
            Name = GetString(element, "name") ?? name,
            Hostname = GetString(element, "hostname") ?? name,
            Tags = GetStringList(element, "tags"),
            SshUser = GetString(element, "sshUser") ?? defaults.SshUser,
            SshPort = GetInt(element, "sshPort", 22),
            SshOpts = element.TryGetProperty("sshOpts", out _) ? GetStringList(element, "sshOpts") : defaults.SshOpts,
            BuildOnTarget = GetBool(element, "buildOnTarget", defaults.BuildOnTarget),
            Substituters = GetStringList(element, "substituters"),
            MagicRollback = GetBool(element, "magicRollback", defaults.MagicRollback),
            AutoRollback = GetBool(element, "autoRollback", defaults.AutoRollback),
            ConfirmTimeout = GetInt(element, "confirmTimeout", defaults.ConfirmTimeout),
            ActivationTimeout = GetInt(element, "activationTimeout", defaults.ActivationTimeout),
            AllowLocalDeployment = GetBool(element, "allowLocalDeployment", defaults.AllowLocalDeployment),
            Profiles = profiles,
            Keys = keys,
            Install = install,
            Flake = flake,
        };
    }

    private static DotFleetProfile ParseProfile(string name, JsonElement element, DotDeployDefaults defaults)
    {
        return new DotFleetProfile
        {
            Name = GetString(element, "name") ?? name,
            Type = GetString(element, "type") ?? (name == "system" ? "nixos" : "custom"),
            ProfilePath = GetString(element, "profilePath")
                ?? (name == "system" ? "/nix/var/nix/profiles/system" : $"/nix/var/nix/profiles/{name}"),
            User = GetString(element, "user") ?? (name == "system" ? "root" : defaults.SshUser),
            Path = GetString(element, "path") ?? string.Empty,
            ActivateScript = GetString(element, "activateScript"),
            MagicRollback = GetBool(element, "magicRollback", defaults.MagicRollback),
            AutoRollback = GetBool(element, "autoRollback", defaults.AutoRollback),
            ConfirmTimeout = GetInt(element, "confirmTimeout", defaults.ConfirmTimeout),
            ActivationTimeout = GetInt(element, "activationTimeout", defaults.ActivationTimeout),
        };
    }

    private static DotFleetKey ParseKey(string name, JsonElement element)
    {
        string source = GetString(element, "source") ?? InferKeySource(element);
        return new DotFleetKey
        {
            Name = GetString(element, "name") ?? name,
            Source = source,
            DestDir = GetString(element, "destDir") ?? "/run/keys",
            User = GetString(element, "user") ?? "root",
            Group = GetString(element, "group") ?? "root",
            Permissions = GetString(element, "permissions") ?? "0400",
            UploadAt = GetString(element, "uploadAt") ?? "pre-activation",
            RestartUnits = GetStringList(element, "restartUnits"),
            KeyFile = GetString(element, "keyFile"),
            KeyCommand = GetString(element, "keyCommand"),
            HasText = GetBool(element, "hasText") || string.Equals(source, "text", StringComparison.Ordinal),
        };
    }

    private static string InferKeySource(JsonElement element)
    {
        int count = 0;
        string source = "text";
        if (!string.IsNullOrEmpty(GetString(element, "keyFile")))
        {
            count++;
            source = "keyFile";
        }

        if (!string.IsNullOrEmpty(GetString(element, "keyCommand")))
        {
            count++;
            source = "keyCommand";
        }

        if (GetBool(element, "hasText") || element.TryGetProperty("text", out _))
        {
            count++;
            source = "text";
        }

        if (count != 1)
        {
            throw new InvalidOperationException("Each key must set exactly one of keyFile, keyCommand, or text.");
        }

        return source;
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
    }

    private static bool GetBool(JsonElement element, string name, bool fallback = false)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return fallback;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(value.GetString(), out bool parsed) && parsed,
            _ => fallback,
        };
    }

    private static int GetInt(JsonElement element, string name, int fallback)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return fallback;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number))
        {
            return number;
        }

        return int.TryParse(value.ToString(), out int parsed) ? parsed : fallback;
    }

    private static IReadOnlyList<string> GetStringList(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        var items = new List<string>();
        foreach (JsonElement item in value.EnumerateArray())
        {
            string? text = item.ValueKind == JsonValueKind.String ? item.GetString() : item.ToString();
            if (!string.IsNullOrEmpty(text))
            {
                items.Add(text);
            }
        }

        return items;
    }
}

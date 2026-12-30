// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.RegularExpressions;

namespace DotShell.Nix.Packaging;

internal sealed class DotPackageManifest
{
    public string RawText { get; init; } = string.Empty;

    public Dictionary<string, string> Scalars { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasHashtableSyntax { get; init; }

    public string? this[string key] => Scalars.TryGetValue(key, out string? value) ? value : null;
}

internal static class DotPackageManifestReader
{
    private static readonly Regex ScalarPattern = new(
        @"^\s*(?<key>[A-Za-z][A-Za-z0-9_]*)\s*=\s*(?:'(?<sq>[^']*)'|""(?<dq>[^""]*)""|(?<bare>[^\s#]+))",
        RegexOptions.Compiled | RegexOptions.Multiline);

    internal static DotPackageManifest Read(string text)
    {
        var manifest = new DotPackageManifest
        {
            RawText = text,
            HasHashtableSyntax = text.Contains("@{", StringComparison.Ordinal) && text.Contains('}'),
        };

        foreach (Match match in ScalarPattern.Matches(text))
        {
            string key = match.Groups["key"].Value;
            string value = match.Groups["sq"].Success
                ? match.Groups["sq"].Value
                : match.Groups["dq"].Success
                    ? match.Groups["dq"].Value
                    : match.Groups["bare"].Value.TrimEnd(',');
            manifest.Scalars[key] = value;
        }

        return manifest;
    }

    internal static string? FindManifestPath(string directory, string moduleName)
    {
        foreach (string extension in new[] { ".dsd", ".psd1" })
        {
            string candidate = Path.Combine(directory, moduleName + extension);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        foreach (string extension in new[] { "*.dsd", "*.psd1" })
        {
            string[] matches = Directory.GetFiles(directory, extension);
            if (matches.Length > 0)
            {
                return matches[0];
            }
        }

        return null;
    }
}

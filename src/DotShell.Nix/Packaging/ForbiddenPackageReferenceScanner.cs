// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Packaging;

internal static class ForbiddenPackageReferenceScanner
{
    private static readonly string[] Needles =
    {
        "Install-Module",
        "Install-PSResource",
        "PowerShellGet",
        "PSGallery",
        "nuget.org",
        "www.powershellgallery.com",
    };

    private static readonly string[] Extensions =
    {
        ".dsd", ".psd1", ".dsm", ".psm1", ".ds", ".ps1", ".csproj", ".nix", ".json", ".md",
    };

    internal static IReadOnlyList<string> Scan(string root)
    {
        var hits = new List<string>();
        if (!Directory.Exists(root))
        {
            return hits;
        }

        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            string extension = Path.GetExtension(file);
            if (!Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (IOException)
            {
                continue;
            }

            foreach (string needle in Needles)
            {
                if (text.Contains(needle, StringComparison.OrdinalIgnoreCase))
                {
                    hits.Add($"{Path.GetRelativePath(root, file)} references {needle}");
                }
            }
        }

        return hits;
    }
}

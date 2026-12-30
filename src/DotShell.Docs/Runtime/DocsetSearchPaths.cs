// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Models;

namespace DotShell.Docs.Runtime;

public static class DocsetSearchPaths
{
    public const string DocsetPathEnvVar = "DOTSHELL_DOCSET_PATH";
    public const string ExtraFeedsEnvVar = "DOTSHELL_DOCSET_FEED_URLS";
    public const string NixOsSystemDocsets = "/run/current-system/sw/share/dotshell/docsets";

    public static string GetHomeDirectory()
    {
        string? home = Environment.GetEnvironmentVariable("HOME");
        return string.IsNullOrEmpty(home)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : home;
    }

    public static string GetXdgDataHome()
    {
        string? dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return string.IsNullOrEmpty(dataHome)
            ? Path.Combine(GetHomeDirectory(), ".local", "share")
            : dataHome;
    }

    public static string GetUserDocsetDirectory()
    {
        return Path.Combine(GetXdgDataHome(), "dotshell", "docsets");
    }

    public static string GetZealDocsetDirectory()
    {
        return Path.Combine(GetHomeDirectory(), ".local", "share", "Zeal", "Zeal", "docsets");
    }

    /// <summary>
    /// Candidate docset roots in priority order. Nonexistent directories are skipped by callers.
    /// </summary>
    public static IReadOnlyList<DocsetSearchRoot> GetCandidateRoots()
    {
        var roots = new List<DocsetSearchRoot>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(string? path, string source)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            string full = Path.GetFullPath(path);
            if (seen.Add(full))
            {
                roots.Add(new DocsetSearchRoot { Path = full, Source = source });
            }
        }

        string? envPath = Environment.GetEnvironmentVariable(DocsetPathEnvVar);
        if (!string.IsNullOrWhiteSpace(envPath))
        {
            foreach (string part in envPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                Add(part, "Environment");
            }
        }

        Add(GetUserDocsetDirectory(), "User");
        Add(NixOsSystemDocsets, "NixOS");
        Add(GetZealDocsetDirectory(), "Zeal");
        return roots;
    }

    public static IReadOnlyList<DocsetSearchRoot> GetExistingRoots()
    {
        return GetCandidateRoots().Where(root => Directory.Exists(root.Path)).ToArray();
    }

    public static IReadOnlyList<string> GetExtraFeedUrls()
    {
        string? value = Environment.GetEnvironmentVariable(ExtraFeedsEnvVar);
        if (string.IsNullOrWhiteSpace(value))
        {
            return Array.Empty<string>();
        }

        return value.Split(new[] { Path.PathSeparator, ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}

// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Runtime;

public static class DotPackageSearchPaths
{
    public const string SystemModules = "/run/current-system/sw/share/dotshell/Modules";

    public static IReadOnlyList<string> GetDiscoveryRoots(string? modulePath = null)
    {
        var roots = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !seen.Add(path))
            {
                return;
            }

            roots.Add(path);
        }

        string? env = modulePath ?? Environment.GetEnvironmentVariable("DOTSHELL_MODULE_PATH");
        if (!string.IsNullOrWhiteSpace(env))
        {
            foreach (string part in env.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                Add(part);
            }
        }

        Add(SystemModules);
        Add(DotShellProfilePaths.GetUserProfileModulesDirectory());
        return roots;
    }
}

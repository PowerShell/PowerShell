// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;

namespace System.Management.Automation
{
    /// <summary>
    /// NixOS-centric Dot Shell filesystem layout and module discovery paths.
    /// Paths are included only when they exist so missing optional locations are ignored.
    /// </summary>
    internal static class DotShellPaths
    {
        internal const string ProductDirectoryName = "dotshell";

        internal const string ModulePathEnvVar = "DOTSHELL_MODULE_PATH";

        internal const string AllowImperativeInstallEnvVar = "DOTSHELL_ALLOW_IMPERATIVE_INSTALL";

        internal const string SystemProfilePath = "/etc/dotshell/profile.ds";

        internal const string NixOsSystemModules = "/run/current-system/sw/share/dotshell/Modules";

        internal const string NixOsSystemGenerations = "/nix/var/nix/profiles/system";

        internal static string GetHomeDirectory()
        {
            string home = Environment.GetEnvironmentVariable("HOME");
            return string.IsNullOrEmpty(home) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : home;
        }

        internal static string GetXdgConfigHome()
        {
            return GetXdgDirectory("XDG_CONFIG_HOME", Path.Combine(GetHomeDirectory(), ".config"));
        }

        internal static string GetXdgDataHome()
        {
            return GetXdgDirectory("XDG_DATA_HOME", Path.Combine(GetHomeDirectory(), ".local", "share"));
        }

        internal static string GetXdgStateHome()
        {
            return GetXdgDirectory("XDG_STATE_HOME", Path.Combine(GetHomeDirectory(), ".local", "state"));
        }

        internal static string GetXdgCacheHome()
        {
            return GetXdgDirectory("XDG_CACHE_HOME", Path.Combine(GetHomeDirectory(), ".cache"));
        }

        internal static string ConfigDirectory => Path.Combine(GetXdgConfigHome(), ProductDirectoryName);

        internal static string DataDirectory => Path.Combine(GetXdgDataHome(), ProductDirectoryName);

        internal static string StateDirectory => Path.Combine(GetXdgStateHome(), ProductDirectoryName);

        internal static string CacheDirectory => Path.Combine(GetXdgCacheHome(), ProductDirectoryName);

        internal static string UserModulesDirectory => Path.Combine(DataDirectory, "Modules");

        internal static string UserNixProfileDirectory => Path.Combine(DataDirectory, "profile");

        /// <summary>
        /// Candidate module roots for a NixOS host, in discovery order.
        /// </summary>
        internal static IEnumerable<string> GetNixOsModuleCandidates()
        {
            yield return NixOsSystemModules;

            string user = Environment.UserName;
            if (!string.IsNullOrEmpty(user))
            {
                yield return Path.Combine("/etc/profiles/per-user", user, "share", ProductDirectoryName, "Modules");
            }

            yield return Path.Combine(GetHomeDirectory(), ".nix-profile", "share", ProductDirectoryName, "Modules");
            yield return Path.Combine(UserNixProfileDirectory, "share", ProductDirectoryName, "Modules");
            yield return "/nix/var/nix/profiles/default/share/dotshell/Modules";

            string appBase = null;
            try
            {
                appBase = Utils.DefaultPowerShellAppBase;
            }
            catch (Exception)
            {
                // App base is unavailable during very early startup.
            }

            if (!string.IsNullOrEmpty(appBase))
            {
                // Bundled layout used by the Nix package: $out/bin/dotsh with modules in $out/share/dotshell/Modules
                yield return Path.GetFullPath(Path.Combine(appBase, "..", "share", ProductDirectoryName, "Modules"));
                yield return Path.Combine(appBase, "share", ProductDirectoryName, "Modules");
            }
        }

        internal static IEnumerable<string> GetExistingNixOsModulePaths()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string candidate in GetNixOsModuleCandidates())
            {
                if (string.IsNullOrEmpty(candidate) || !seen.Add(candidate))
                {
                    continue;
                }

                if (Directory.Exists(candidate))
                {
                    yield return candidate;
                }
            }
        }

        internal static string MergeModulePath(string currentModulePath)
        {
            var parts = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddRange(string value)
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    return;
                }

                foreach (string part in value.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (seen.Add(part))
                    {
                        parts.Add(part);
                    }
                }
            }

            AddRange(Environment.GetEnvironmentVariable(ModulePathEnvVar));
            AddRange(currentModulePath);

            foreach (string nixPath in GetExistingNixOsModulePaths())
            {
                if (seen.Add(nixPath))
                {
                    parts.Add(nixPath);
                }
            }

            return string.Join(Path.PathSeparator, parts);
        }

        private static string GetXdgDirectory(string variableName, string fallback)
        {
            string value = Environment.GetEnvironmentVariable(variableName);
            return string.IsNullOrEmpty(value) ? fallback : value;
        }
    }
}

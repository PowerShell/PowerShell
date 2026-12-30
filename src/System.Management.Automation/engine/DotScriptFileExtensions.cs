// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System;
using System.IO;

namespace System.Management.Automation
{
    /// <summary>
    /// Canonical DotScript and PowerShell-compatible file extensions.
    /// DotScript extensions are preferred; legacy PowerShell extensions remain valid.
    /// </summary>
    internal static class DotScriptFileExtensions
    {
        internal const string Script = ".ds";

        internal const string ScriptModule = ".dsm";

        internal const string Manifest = ".dsd";

        internal const string LegacyScript = ".ps1";

        internal const string LegacyScriptModule = ".psm1";

        internal const string LegacyManifest = ".psd1";

        internal static readonly string[] ScriptExtensions = { Script, LegacyScript };

        internal static readonly string[] ScriptModuleExtensions = { ScriptModule, LegacyScriptModule };

        internal static readonly string[] ManifestExtensions = { Manifest, LegacyManifest };

        internal static bool EqualsExtension(string extension, string expected)
        {
            return !string.IsNullOrEmpty(extension)
                && extension.Equals(expected, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsScriptExtension(string extension)
        {
            return EqualsExtension(extension, Script) || EqualsExtension(extension, LegacyScript);
        }

        internal static bool IsScriptModuleExtension(string extension)
        {
            return EqualsExtension(extension, ScriptModule) || EqualsExtension(extension, LegacyScriptModule);
        }

        internal static bool IsManifestExtension(string extension)
        {
            return EqualsExtension(extension, Manifest) || EqualsExtension(extension, LegacyManifest);
        }

        internal static bool IsScriptPath(string path)
        {
            return HasAnyExtension(path, ScriptExtensions);
        }

        internal static bool IsScriptModulePath(string path)
        {
            return HasAnyExtension(path, ScriptModuleExtensions);
        }

        internal static bool IsManifestPath(string path)
        {
            return HasAnyExtension(path, ManifestExtensions);
        }

        internal static bool IsRunnableScriptPath(string path)
        {
            return IsScriptPath(path);
        }

        internal static string GetExtension(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            if (path.EndsWith(StringLiterals.PowerShellNgenAssemblyExtension, StringComparison.OrdinalIgnoreCase))
            {
                return StringLiterals.PowerShellNgenAssemblyExtension;
            }

            return Path.GetExtension(path);
        }

        /// <summary>
        /// Returns the first existing manifest path for <paramref name="basePath"/> without an extension.
        /// Prefers <c>.dsd</c> over <c>.psd1</c>.
        /// </summary>
        internal static string FindExistingManifest(string basePathWithoutExtension)
        {
            foreach (string extension in ManifestExtensions)
            {
                string candidate = basePathWithoutExtension + extension;
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>
        /// Resolves a profile path, preferring the DotScript file and falling back to the legacy PowerShell profile.
        /// </summary>
        internal static string ResolveExistingProfile(string preferredDotScriptPath)
        {
            if (string.IsNullOrEmpty(preferredDotScriptPath))
            {
                return preferredDotScriptPath;
            }

            if (File.Exists(preferredDotScriptPath))
            {
                return preferredDotScriptPath;
            }

            if (preferredDotScriptPath.EndsWith(Script, StringComparison.OrdinalIgnoreCase))
            {
                string legacy = string.Concat(preferredDotScriptPath.AsSpan(0, preferredDotScriptPath.Length - Script.Length), LegacyScript);
                if (File.Exists(legacy))
                {
                    return legacy;
                }
            }

            return preferredDotScriptPath;
        }

        private static bool HasAnyExtension(string path, string[] extensions)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            foreach (string extension in extensions)
            {
                if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}

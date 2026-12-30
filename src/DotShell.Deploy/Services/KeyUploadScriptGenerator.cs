// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Security.Cryptography;
using System.Text;
using DotShell.Deploy.Domain;

namespace DotShell.Deploy.Services;

/// <summary>
/// Pure generation of remote key-install scripts and local SHA-256 hashing.
/// Secrets travel on SSH stdin and never appear in argv.
/// </summary>
public static class KeyUploadScriptGenerator
{
    public static string HashFileScript(string destinationPath)
    {
        return $"if [ -f '{Escape(destinationPath)}' ]; then sha256sum '{Escape(destinationPath)}' | awk '{{print $1}}'; fi";
    }

    public static string InstallFromStdinScript(DotFleetKey key)
    {
        string dest = key.DestinationPath;
        return $"""
            set -eu
            umask 077
            mkdir -p '{Escape(key.DestDir)}'
            TMP=$(mktemp '{Escape(key.DestDir)}/.{Escape(key.Name)}.XXXXXX')
            cat > "$TMP"
            chown '{Escape(key.User)}:{Escape(key.Group)}' "$TMP"
            chmod '{Escape(key.Permissions)}' "$TMP"
            mv -f "$TMP" '{Escape(dest)}'
            sha256sum '{Escape(dest)}' | awk '{{print $1}}'
            """;
    }

    public static string RestartUnitsScript(IReadOnlyList<string> units)
    {
        if (units.Count == 0)
        {
            return "true";
        }

        var builder = new StringBuilder("set -eu");
        foreach (string unit in units)
        {
            builder.Append(" ; systemctl restart '").Append(Escape(unit)).Append('\'');
        }

        return builder.ToString();
    }

    public static string ComputeSha256(byte[] content)
    {
        byte[] hash = SHA256.HashData(content);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string Escape(string value) => value.Replace("'", "'\"'\"'");
}

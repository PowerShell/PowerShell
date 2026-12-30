// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Archive.Runtime;

public static class ArchivePaths
{
    public const string ArchiveDirEnvVar = "DOTSHELL_ARCHIVE_DIR";

    public static string GetArchiveRoot()
    {
        string? configured = Environment.GetEnvironmentVariable(ArchiveDirEnvVar);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        string? dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrEmpty(dataHome))
        {
            string home = Environment.GetEnvironmentVariable("HOME")
                ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            dataHome = Path.Combine(home, ".local", "share");
        }

        return Path.Combine(dataHome, "dotshell", "archives");
    }

    public static string GetMediaRoot() => Path.Combine(GetArchiveRoot(), "media");

    public static string GetDiscRoot(string discTitle)
    {
        string safe = SanitizeFileName(string.IsNullOrWhiteSpace(discTitle) ? "disc" : discTitle);
        return Path.Combine(GetArchiveRoot(), "discs", safe);
    }

    public static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(ch => invalid.Contains(ch) || ch is '/' or '\\' ? '_' : ch).ToArray();
        string sanitized = new string(chars).Trim();
        return string.IsNullOrEmpty(sanitized) ? "archive" : sanitized;
    }
}

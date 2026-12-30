// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Runtime;

public static class OrgPaths
{
    public const string DirectoryEnvVar = "DOTSHELL_ORG_DIR";

    public const string InboxEnvVar = "DOTSHELL_ORG_INBOX";

    public const string TodoKeywordsEnvVar = "DOTSHELL_ORG_TODO_KEYWORDS";

    public static string Directory
    {
        get
        {
            string? configured = Environment.GetEnvironmentVariable(DirectoryEnvVar);
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return Expand(configured);
            }

            return Path.Combine(HomeDirectory(), "org");
        }
    }

    public static string InboxFile
    {
        get
        {
            string? configured = Environment.GetEnvironmentVariable(InboxEnvVar);
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return Expand(configured.Replace("$DOTSHELL_ORG_DIR", Directory, StringComparison.Ordinal));
            }

            return Path.Combine(Directory, "inbox.org");
        }
    }

    public static string JournalFile => Path.Combine(Directory, "journal.org");

    public static string Expand(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return path;
        }

        if (path.StartsWith("~/", StringComparison.Ordinal) || path == "~")
        {
            return Path.Combine(HomeDirectory(), path.Length == 1 ? string.Empty : path[2..]);
        }

        return Path.GetFullPath(path);
    }

    public static string HomeDirectory()
    {
        string? home = Environment.GetEnvironmentVariable("HOME");
        return string.IsNullOrEmpty(home)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : home;
    }
}

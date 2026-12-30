// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Runtime;

public static class DotShellProfilePaths
{
    public static string GetUserProfileDirectory()
    {
        string? dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrEmpty(dataHome))
        {
            string home = Environment.GetEnvironmentVariable("HOME")
                ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            dataHome = Path.Combine(home, ".local", "share");
        }

        return Path.Combine(dataHome, "dotshell", "profile");
    }

    public static string GetUserProfileModulesDirectory()
    {
        return Path.Combine(GetUserProfileDirectory(), "share", "dotshell", "Modules");
    }
}

// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Docs.Runtime;

public static class ImperativeInstallPolicy
{
    public const string EnvironmentVariable = "DOTSHELL_ALLOW_IMPERATIVE_INSTALL";

    public static bool IsAllowed()
    {
        string? value = Environment.GetEnvironmentVariable(EnvironmentVariable);
        return !string.Equals(value, "0", StringComparison.Ordinal);
    }

    public static void EnsureAllowed()
    {
        if (!IsAllowed())
        {
            throw new InvalidOperationException(
                "Imperative Dot Shell docset installs are disabled on this NixOS host (DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0). " +
                "Declare docsets with programs.dotshell.docs.docsets or home-manager programs.dotshell.docs.docsets instead. " +
                "To generate a .docset bundle for lib.mkDotDocset, pass -OutputPath to New-DotDocset.");
        }
    }
}

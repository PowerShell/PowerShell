// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public static class DeployAction
{
    public const string Switch = "switch";
    public const string Boot = "boot";
    public const string Test = "test";
    public const string DryActivate = "dry-activate";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Switch, Boot, Test, DryActivate,
    };

    public static bool UsesMagicRollback(string action) =>
        string.Equals(action, Switch, StringComparison.OrdinalIgnoreCase)
        || string.Equals(action, Test, StringComparison.OrdinalIgnoreCase);
}

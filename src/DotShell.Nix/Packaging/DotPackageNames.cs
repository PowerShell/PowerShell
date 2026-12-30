// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using DotShell.Nix.Models;

namespace DotShell.Nix.Packaging;

internal static class DotPackageNames
{
    internal static string ToModuleName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Package name is required.", nameof(name));
        }

        var builder = new StringBuilder();
        bool capitalize = true;
        foreach (char ch in name.Trim())
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(capitalize ? char.ToUpperInvariant(ch) : ch);
                capitalize = false;
            }
            else
            {
                capitalize = true;
            }
        }

        if (builder.Length == 0)
        {
            throw new ArgumentException($"Package name '{name}' does not contain a usable module identifier.", nameof(name));
        }

        return builder.ToString();
    }

    internal static string ToPname(string name)
    {
        string moduleName = ToModuleName(name);
        var builder = new StringBuilder();
        for (int i = 0; i < moduleName.Length; i++)
        {
            char ch = moduleName[i];
            if (char.IsUpper(ch) && i > 0)
            {
                builder.Append('-');
            }

            builder.Append(char.ToLowerInvariant(ch));
        }

        return builder.ToString();
    }

    internal static string KindLiteral(DotPackageKind kind) => kind switch
    {
        DotPackageKind.Binary => "binary",
        DotPackageKind.Hybrid => "hybrid",
        _ => "script",
    };
}

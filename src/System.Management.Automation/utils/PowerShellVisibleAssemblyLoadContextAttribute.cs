// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Runtime.Loader;

namespace System.Management.Automation
{
    /// <summary>
    /// Marks an <see cref="AssemblyLoadContext"/> as visible to PowerShell type resolution.
    /// </summary>
    /// <remarks>
    /// Assemblies loaded into a custom <see cref="AssemblyLoadContext"/> are not visible to PowerShell
    /// type resolution by default, to avoid type identity issues. Apply this attribute to an
    /// <see cref="AssemblyLoadContext"/> implementation to opt in to type resolution for the assemblies
    /// loaded into that context.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class PowerShellVisibleAssemblyLoadContextAttribute : Attribute
    {
    }
}

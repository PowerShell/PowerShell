// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Domain;

namespace DotShell.Deploy.Services;

public static class LocalDeploymentGuard
{
    public static void EnsureAllowed(DotFleetNode node)
    {
        if (node.AllowLocalDeployment)
        {
            return;
        }

        if (IsLocal(node.Hostname) || IsLocal(node.Name))
        {
            throw new InvalidOperationException(
                $"Local deployment to '{node.Name}' is disabled. Set dotDeploy.meta.defaults.allowLocalDeployment = true to override.");
        }
    }

    public static bool IsLocal(string host)
    {
        return host is "localhost" or "127.0.0.1" or "::1"
            || string.Equals(host, Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }
}

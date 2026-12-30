// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Nix.Runtime;

namespace DotShell.Nix.Services;

public sealed class NixFlakeService
{
    private readonly NixCli _cli;

    public NixFlakeService(NixCli cli)
    {
        _cli = cli;
    }

    public void UpdateLock(string flake = ".")
    {
        var result = _cli.RunNix("flake", "update", "--flake", flake);
        NixCli.EnsureSuccess(result, "nix flake update");
    }

    public JsonDocument GetMetadata(string flake = ".")
    {
        return _cli.RunNixJson("flake", "metadata", "--json", "--no-update-lock-file", flake);
    }

    public JsonDocument Eval(string expression, string? flake = null)
    {
        if (string.IsNullOrEmpty(flake))
        {
            return _cli.RunNixJson("eval", "--json", "--expr", expression);
        }

        return _cli.RunNixJson("eval", "--json", "--no-update-lock-file", $"{flake}#{expression}");
    }

    public JsonDocument GetStoreInfo(string path)
    {
        return _cli.RunNixJson("path-info", "--json", path);
    }
}

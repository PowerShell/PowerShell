// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using DotShell.Deploy.Abstractions;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Runtime;

namespace DotShell.Deploy.Services;

public sealed class KeyUploadService
{
    private readonly SshCli _ssh;
    private readonly KeyMaterialResolver _resolver;

    public KeyUploadService(SshCli ssh, KeyMaterialResolver resolver)
    {
        _ssh = ssh;
        _resolver = resolver;
    }

    public IReadOnlyList<DotKeyUploadResult> Upload(
        IReadOnlyList<DotFleetNode> nodes,
        IReadOnlyList<string>? keyNames = null,
        bool force = false,
        string? uploadAt = null)
    {
        var results = new List<DotKeyUploadResult>();
        foreach (DotFleetNode node in nodes)
        {
            foreach (DotFleetKey key in SelectKeys(node, keyNames, uploadAt))
            {
                results.Add(UploadOne(node, key, force));
            }
        }

        return results;
    }

    public static IEnumerable<DotFleetKey> SelectKeys(DotFleetNode node, IReadOnlyList<string>? keyNames, string? uploadAt)
    {
        IEnumerable<DotFleetKey> keys = node.Keys.Values;
        if (keyNames is { Count: > 0 })
        {
            var set = new HashSet<string>(keyNames, StringComparer.OrdinalIgnoreCase);
            keys = keys.Where(key => set.Contains(key.Name));
        }

        if (!string.IsNullOrEmpty(uploadAt))
        {
            keys = keys.Where(key => string.Equals(key.UploadAt, uploadAt, StringComparison.OrdinalIgnoreCase));
        }

        return keys;
    }

    private DotKeyUploadResult UploadOne(DotFleetNode node, DotFleetKey key, bool force)
    {
        byte[] content = _resolver.Resolve(node, key);
        string localHash = KeyUploadScriptGenerator.ComputeSha256(content);

        ProcessResult remoteHashResult = _ssh.Run(node, KeyUploadScriptGenerator.HashFileScript(key.DestinationPath));
        string remoteHash = remoteHashResult.StandardOutput.Trim();

        if (!force && string.Equals(localHash, remoteHash, StringComparison.OrdinalIgnoreCase))
        {
            return new DotKeyUploadResult
            {
                Node = node,
                KeyName = key.Name,
                DestinationPath = key.DestinationPath,
                Sha256 = localHash,
                Uploaded = false,
                SkippedUnchanged = true,
                ExitCode = 0,
            };
        }

        ProcessResult upload = _ssh.Run(node, KeyUploadScriptGenerator.InstallFromStdinScript(key), stdin: content);
        var restarted = new List<string>();
        if (upload.Succeeded && key.RestartUnits.Count > 0)
        {
            ProcessResult restart = _ssh.Run(node, KeyUploadScriptGenerator.RestartUnitsScript(key.RestartUnits));
            if (restart.Succeeded)
            {
                restarted.AddRange(key.RestartUnits);
            }
            else
            {
                return new DotKeyUploadResult
                {
                    Node = node,
                    KeyName = key.Name,
                    DestinationPath = key.DestinationPath,
                    Sha256 = localHash,
                    Uploaded = true,
                    RestartedUnits = restarted,
                    ExitCode = restart.ExitCode,
                    Error = restart.StandardError,
                };
            }
        }

        string uploadedHash = upload.StandardOutput.Trim();
        return new DotKeyUploadResult
        {
            Node = node,
            KeyName = key.Name,
            DestinationPath = key.DestinationPath,
            Sha256 = string.IsNullOrEmpty(uploadedHash) ? localHash : uploadedHash.Split('\n').Last().Trim(),
            Uploaded = upload.Succeeded,
            ExitCode = upload.ExitCode,
            Error = upload.StandardError,
            RestartedUnits = restarted,
        };
    }
}

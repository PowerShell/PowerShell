// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using DotShell.Org.Abstractions;
using DotShell.Org.Models;
using DotShell.Org.Runtime;

namespace DotShell.Org.Services;

public sealed class OrgTangleService
{
    private readonly OrgWorkspace _workspace;
    private readonly IOrgFileStore _files;

    public OrgTangleService(OrgWorkspace workspace, IOrgFileStore files)
    {
        _workspace = workspace;
        _files = files;
    }

    public IReadOnlyList<OrgTangleResult> Tangle(string? path, bool whatIf)
    {
        var buckets = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        var meta = new Dictionary<string, (string Source, string? Name, string? Mode, bool Mkdirp)>(StringComparer.Ordinal);

        foreach (OrgDocument document in _workspace.LoadMany(path))
        {
            foreach (OrgSourceBlock block in document.SourceBlocks.Concat(document.Flatten().SelectMany(node => node.SourceBlocks)))
            {
                    string? tangle = block.TanglePath;
                    if (string.IsNullOrWhiteSpace(tangle) ||
                        string.Equals(tangle, "yes", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.Equals(tangle, "yes", StringComparison.OrdinalIgnoreCase))
                        {
                            tangle = Path.ChangeExtension(document.Path, block.Language);
                        }
                        else
                        {
                            continue;
                        }
                    }

                    string target = ResolveTarget(document.Path, tangle);
                    if (!buckets.TryGetValue(target, out StringBuilder? builder))
                    {
                        builder = new StringBuilder();
                        buckets[target] = builder;
                    }
                    else if (builder.Length > 0 && builder[^1] != '\n')
                    {
                        builder.Append('\n');
                    }

                    builder.Append(block.Code);
                    if (!block.Code.EndsWith('\n'))
                    {
                        builder.Append('\n');
                    }

                    bool mkdirp = block.Arguments.TryGetValue("mkdirp", out string? mkdir) &&
                                  (string.Equals(mkdir, "yes", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(mkdir, "t", StringComparison.OrdinalIgnoreCase));
                    block.Arguments.TryGetValue("tangle-mode", out string? mode);
                    meta[target] = (document.Path, block.Name, mode, mkdirp);
            }
        }

        var results = new List<OrgTangleResult>();
        foreach (KeyValuePair<string, StringBuilder> pair in buckets)
        {
            (string source, string? name, string? mode, bool mkdirp) = meta[pair.Key];
            string content = pair.Value.ToString();
            if (!whatIf)
            {
                string? directory = Path.GetDirectoryName(pair.Key);
                if (!string.IsNullOrEmpty(directory) && (mkdirp || !_files.DirectoryExists(directory)))
                {
                    if (mkdirp || directory is not null)
                    {
                        _files.CreateDirectory(directory);
                    }
                }

                _files.WriteAllText(pair.Key, content);
                TrySetMode(pair.Key, mode);
            }

            results.Add(new OrgTangleResult
            {
                SourcePath = source,
                TargetPath = pair.Key,
                BlockName = name,
                BytesWritten = Encoding.UTF8.GetByteCount(content),
            });
        }

        return results;
    }

    private static string ResolveTarget(string sourcePath, string tangle)
    {
        if (tangle.StartsWith("~/", StringComparison.Ordinal) || tangle == "~")
        {
            return OrgPaths.Expand(tangle);
        }

        if (Path.IsPathRooted(tangle))
        {
            return tangle;
        }

        string? directory = Path.GetDirectoryName(sourcePath);
        return Path.GetFullPath(Path.Combine(directory ?? OrgPaths.Directory, tangle));
    }

    private static void TrySetMode(string path, string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode) || OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            string text = mode.StartsWith('o') || mode.StartsWith('#') ? mode.TrimStart('o') : mode;
            if (text.StartsWith('#'))
            {
                text = text[1..];
            }

            if (Convert.ToInt32(text, 8) is int parsed)
            {
                File.SetUnixFileMode(path, (UnixFileMode)parsed);
            }
        }
        catch (Exception)
        {
            // Mode is best-effort; tangled content is already written.
        }
    }
}

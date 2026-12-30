// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Abstractions;
using DotShell.Org.Models;
using DotShell.Org.Parser;
using DotShell.Org.Runtime;

namespace DotShell.Org.Services;

public sealed class OrgWorkspace
{
    private readonly IOrgFileStore _files;
    private readonly OrgParser _parser = new();
    private readonly OrgSerializer _serializer = new();

    public OrgWorkspace(IOrgFileStore files)
    {
        _files = files;
    }

    public IReadOnlyList<string> ResolveFiles(string? path)
    {
        string target = string.IsNullOrWhiteSpace(path) ? OrgPaths.Directory : OrgPaths.Expand(path);
        return _files.EnumerateOrgFiles(target);
    }

    public OrgDocument Load(string path)
    {
        string full = OrgPaths.Expand(path);
        if (!_files.FileExists(full))
        {
            throw new FileNotFoundException($"Org file '{full}' was not found.", full);
        }

        return _parser.Parse(_files.ReadAllText(full), full);
    }

    public IReadOnlyList<OrgDocument> LoadMany(string? path)
    {
        var documents = new List<OrgDocument>();
        foreach (string file in ResolveFiles(path))
        {
            documents.Add(Load(file));
        }

        return documents;
    }

    public void Save(OrgDocument document)
    {
        _files.WriteAllText(document.Path, _serializer.Serialize(document));
    }

    public OrgNode FindHeadline(OrgDocument document, int? line, string? title, string? id)
    {
        foreach (OrgNode node in document.Flatten())
        {
            if (line is > 0 && node.LineNumber == line)
            {
                return node;
            }

            if (!string.IsNullOrWhiteSpace(id) &&
                string.Equals(node.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }

            if (!string.IsNullOrWhiteSpace(title) &&
                string.Equals(node.Title, title, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }
        }

        throw new InvalidOperationException("No matching Org headline was found.");
    }
}

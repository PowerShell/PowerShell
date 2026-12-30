// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Models;
using DotShell.Org.Parser;

namespace DotShell.Org.Services;

public sealed class OrgTableService
{
    private readonly OrgWorkspace _workspace;
    private readonly OrgParser _parser = new();

    public OrgTableService(OrgWorkspace workspace)
    {
        _workspace = workspace;
    }

    public IReadOnlyList<IReadOnlyDictionary<string, string>> Convert(string? path, string? text)
    {
        var tables = new List<OrgTable>();
        if (!string.IsNullOrWhiteSpace(text) && text.Contains('|'))
        {
            OrgDocument document = _parser.Parse("* Table\n" + text, path ?? string.Empty);
            tables.AddRange(document.Flatten().SelectMany(node => node.Tables));
        }
        else
        {
            foreach (OrgDocument document in _workspace.LoadMany(path))
            {
                tables.AddRange(document.Flatten().SelectMany(node => node.Tables));
                if (document.PreambleLines.Any(line => line.TrimStart().StartsWith('|')))
                {
                    OrgDocument preamble = _parser.Parse("* Preamble\n" + string.Join('\n', document.PreambleLines));
                    tables.AddRange(preamble.Flatten().SelectMany(node => node.Tables));
                }
            }
        }

        var rows = new List<IReadOnlyDictionary<string, string>>();
        foreach (OrgTable table in tables)
        {
            IReadOnlyList<string> headers = UniqueHeaders(table.Headers);
            foreach (string[] data in table.DataRows)
            {
                var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < headers.Count; i++)
                {
                    row[headers[i]] = i < data.Length ? data[i] : string.Empty;
                }

                rows.Add(row);
            }
        }

        return rows;
    }

    private static IReadOnlyList<string> UniqueHeaders(IReadOnlyList<string> headers)
    {
        var names = new List<string>();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string header in headers)
        {
            string name = string.IsNullOrWhiteSpace(header) ? "Column" : header;
            if (seen.TryGetValue(name, out int count))
            {
                seen[name] = count + 1;
                name = name + (count + 1);
            }
            else
            {
                seen[name] = 1;
            }

            names.Add(name);
        }

        return names;
    }
}

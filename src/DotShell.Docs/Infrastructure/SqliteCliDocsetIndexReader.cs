// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Diagnostics;
using System.Text.Json;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Models;

namespace DotShell.Docs.Infrastructure;

/// <summary>
/// Reads <c>docSet.dsidx</c> through the <c>sqlite3</c> CLI so NixOS hosts avoid native SQLite bundle issues.
/// </summary>
public sealed class SqliteCliDocsetIndexReader : IDocsetIndexReader
{
    public int CountEntries(string indexPath)
    {
        EnsureIndex(indexPath);
        string schema = DetectSchema(indexPath);
        string sql = schema == "ztoken"
            ? "SELECT COUNT(*) AS n FROM ZTOKEN;"
            : "SELECT COUNT(*) AS n FROM searchIndex;";
        using JsonDocument document = QueryJson(indexPath, sql);
        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() == 0)
        {
            return 0;
        }

        JsonElement row = document.RootElement[0];
        return row.TryGetProperty("n", out JsonElement n) ? n.GetInt32() : 0;
    }

    public IReadOnlyList<DocsetIndexHit> Search(string indexPath, string query, IReadOnlyList<string>? types, int limit)
    {
        EnsureIndex(indexPath);
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<DocsetIndexHit>();
        }

        int fetchLimit = Math.Max(limit * 8, 200);
        string schema = DetectSchema(indexPath);
        string escaped = EscapeLike(query);
        string typeFilter = BuildTypeFilter(types, schema);
        string sql = schema == "ztoken"
            ? $"""
               SELECT t.ZTOKENNAME AS name, tt.ZTYPENAME AS type,
                      CASE
                        WHEN m.ZANCHOR IS NULL OR m.ZANCHOR = '' THEN f.ZPATH
                        ELSE f.ZPATH || '#' || m.ZANCHOR
                      END AS path
               FROM ZTOKEN t
               JOIN ZTOKENTYPE tt ON t.ZTOKENTYPE = tt.Z_PK
               JOIN ZTOKENMETAINFORMATION m ON t.ZTOKENMETAINFORMATION = m.Z_PK
               JOIN ZFILEPATH f ON m.ZFILE = f.Z_PK
               WHERE t.ZTOKENNAME LIKE '%{escaped}%' ESCAPE '\' {typeFilter}
               LIMIT {fetchLimit};
               """
            : $"""
               SELECT name, type, path
               FROM searchIndex
               WHERE name LIKE '%{escaped}%' ESCAPE '\' {typeFilter}
               LIMIT {fetchLimit};
               """;

        using JsonDocument document = QueryJson(indexPath, sql);
        var hits = new List<DocsetIndexHit>();
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement row in document.RootElement.EnumerateArray())
            {
                hits.Add(new DocsetIndexHit
                {
                    Name = GetString(row, "name") ?? string.Empty,
                    Type = GetString(row, "type") ?? string.Empty,
                    Path = GetString(row, "path") ?? string.Empty,
                });
            }
        }

        return Rank(hits, query).Take(Math.Max(limit, 0)).ToArray();
    }

    internal static IEnumerable<DocsetIndexHit> Rank(IEnumerable<DocsetIndexHit> hits, string query)
    {
        return hits
            .Select(hit => (hit, score: Score(hit.Name, query)))
            .Where(pair => pair.score < int.MaxValue)
            .OrderBy(pair => pair.score)
            .ThenBy(pair => pair.hit.Name.Length)
            .ThenBy(pair => pair.hit.Name, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.hit);
    }

    internal static int Score(string name, string query)
    {
        if (name.Equals(query, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        if (name.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }

        return int.MaxValue;
    }

    private static string DetectSchema(string indexPath)
    {
        using JsonDocument document = QueryJson(
            indexPath,
            "SELECT name FROM sqlite_master WHERE type='table' AND name IN ('searchIndex','ZTOKEN');");

        bool hasSearchIndex = false;
        bool hasZToken = false;
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement row in document.RootElement.EnumerateArray())
            {
                string? name = GetString(row, "name");
                if (string.Equals(name, "searchIndex", StringComparison.OrdinalIgnoreCase))
                {
                    hasSearchIndex = true;
                }
                else if (string.Equals(name, "ZTOKEN", StringComparison.OrdinalIgnoreCase))
                {
                    hasZToken = true;
                }
            }
        }

        if (hasSearchIndex)
        {
            return "searchIndex";
        }

        if (hasZToken)
        {
            return "ztoken";
        }

        throw new InvalidDataException($"Docset index '{indexPath}' has neither searchIndex nor ZTOKEN tables.");
    }

    private static string BuildTypeFilter(IReadOnlyList<string>? types, string schema)
    {
        if (types is null || types.Count == 0)
        {
            return string.Empty;
        }

        string column = schema == "ztoken" ? "tt.ZTYPENAME" : "type";
        string list = string.Join(", ", types.Select(t => $"'{EscapeLiteral(t)}' COLLATE NOCASE"));
        // SQLite COLLATE applies to the comparison; use LOWER for case-insensitive IN matching.
        string lowered = string.Join(", ", types.Select(t => $"'{EscapeLiteral(t.ToLowerInvariant())}'"));
        _ = list;
        return $" AND LOWER({column}) IN ({lowered})";
    }

    private static JsonDocument QueryJson(string indexPath, string sql)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "sqlite3",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("-json");
        startInfo.ArgumentList.Add("-readonly");
        startInfo.ArgumentList.Add(indexPath);
        startInfo.ArgumentList.Add(sql);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start sqlite3. Install sqlite on this host to search docsets.");

        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"sqlite3 failed ({process.ExitCode}): {stderr}".Trim());
        }

        if (string.IsNullOrWhiteSpace(stdout))
        {
            return JsonDocument.Parse("[]");
        }

        return JsonDocument.Parse(stdout);
    }

    private static void EnsureIndex(string indexPath)
    {
        if (!File.Exists(indexPath))
        {
            throw new FileNotFoundException("Docset index docSet.dsidx was not found.", indexPath);
        }
    }

    private static string EscapeLike(string value)
    {
        return EscapeLiteral(value)
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
    }

    private static string EscapeLiteral(string value)
    {
        return value.Replace("'", "''", StringComparison.Ordinal);
    }

    private static string? GetString(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.Null => null,
            _ => value.ToString(),
        };
    }
}

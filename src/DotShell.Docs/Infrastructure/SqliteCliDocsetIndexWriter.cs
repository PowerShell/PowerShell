// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Diagnostics;
using System.Text;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Models;

namespace DotShell.Docs.Infrastructure;

public sealed class SqliteCliDocsetIndexWriter : IDocsetIndexWriter
{
    public void Write(string indexPath, IReadOnlyList<HtmlSymbol> symbols)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(indexPath)!);
        if (File.Exists(indexPath))
        {
            File.Delete(indexPath);
        }

        var sql = new StringBuilder();
        sql.AppendLine("CREATE TABLE searchIndex(id INTEGER PRIMARY KEY, name TEXT, type TEXT, path TEXT);");
        sql.AppendLine("CREATE UNIQUE INDEX anchor ON searchIndex (name, type, path);");
        foreach (HtmlSymbol symbol in symbols)
        {
            sql.Append("INSERT OR IGNORE INTO searchIndex(name, type, path) VALUES ('")
                .Append(Escape(symbol.Name)).Append("', '")
                .Append(Escape(symbol.Type)).Append("', '")
                .Append(Escape(symbol.Path)).AppendLine("');");
        }

        string sqlPath = indexPath + ".sql";
        File.WriteAllText(sqlPath, sql.ToString());
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "sqlite3",
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            startInfo.ArgumentList.Add(indexPath);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start sqlite3 to write docSet.dsidx.");
            process.StandardInput.Write(sql.ToString());
            process.StandardInput.Close();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"sqlite3 failed to write index: {stderr}".Trim());
            }
        }
        finally
        {
            if (File.Exists(sqlPath))
            {
                File.Delete(sqlPath);
            }
        }
    }

    private static string Escape(string value)
    {
        return value.Replace("'", "''", StringComparison.Ordinal);
    }
}

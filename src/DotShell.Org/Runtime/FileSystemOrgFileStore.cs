// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Abstractions;

namespace DotShell.Org.Runtime;

public sealed class FileSystemOrgFileStore : IOrgFileStore
{
    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public string ReadAllText(string path) => File.ReadAllText(path);

    public void WriteAllText(string path, string contents)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, contents);
    }

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public IReadOnlyList<string> EnumerateOrgFiles(string path)
    {
        if (FileExists(path))
        {
            return new[] { Path.GetFullPath(path) };
        }

        if (!DirectoryExists(path))
        {
            return Array.Empty<string>();
        }

        return Directory.GetFiles(path, "*.org", SearchOption.AllDirectories)
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

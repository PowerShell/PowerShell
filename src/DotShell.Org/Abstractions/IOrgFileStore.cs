// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Abstractions;

/// <summary>
/// Filesystem port for reading and writing Org files.
/// </summary>
public interface IOrgFileStore
{
    bool FileExists(string path);

    bool DirectoryExists(string path);

    string ReadAllText(string path);

    void WriteAllText(string path, string contents);

    void CreateDirectory(string path);

    IReadOnlyList<string> EnumerateOrgFiles(string path);
}

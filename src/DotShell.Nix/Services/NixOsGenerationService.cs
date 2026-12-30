// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Services;

public sealed class NixOsGeneration
{
    public required int Number { get; init; }
    public DateTimeOffset? Date { get; init; }
    public bool Current { get; init; }
    public string? StorePath { get; init; }
    public string? NixOsVersion { get; init; }
    public string? KernelVersion { get; init; }
}

public interface INixOsGenerationStore
{
    IReadOnlyList<NixOsGeneration> List();
}

public sealed class FileSystemNixOsGenerationStore : INixOsGenerationStore
{
    public const string ProfilesDirectory = "/nix/var/nix/profiles";
    public const string SystemProfile = "/nix/var/nix/profiles/system";

    public IReadOnlyList<NixOsGeneration> List()
    {
        if (!Directory.Exists(ProfilesDirectory))
        {
            return Array.Empty<NixOsGeneration>();
        }

        string? currentTarget = TryResolve(SystemProfile);
        var generations = new List<NixOsGeneration>();

        foreach (string link in Directory.EnumerateFileSystemEntries(ProfilesDirectory, "system-*-link"))
        {
            string name = Path.GetFileName(link);
            // system-<n>-link
            string[] parts = name.Split('-');
            if (parts.Length < 3 || !int.TryParse(parts[1], out int number))
            {
                continue;
            }

            string? storePath = TryResolve(link);
            DateTimeOffset? date = null;
            try
            {
                date = File.GetLastWriteTimeUtc(link);
            }
            catch (IOException)
            {
            }

            generations.Add(new NixOsGeneration
            {
                Number = number,
                Date = date,
                Current = storePath is not null && string.Equals(storePath, currentTarget, StringComparison.Ordinal),
                StorePath = storePath,
                NixOsVersion = TryReadVersion(storePath),
                KernelVersion = TryReadKernel(storePath),
            });
        }

        generations.Sort(static (left, right) => right.Number.CompareTo(left.Number));
        return generations;
    }

    private static string? TryResolve(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? (Directory.Exists(path) || File.Exists(path) ? Path.GetFullPath(path) : null);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static string? TryReadVersion(string? storePath)
    {
        if (string.IsNullOrEmpty(storePath))
        {
            return null;
        }

        string versionFile = Path.Combine(storePath, "nixos-version");
        return File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim() : null;
    }

    private static string? TryReadKernel(string? storePath)
    {
        if (string.IsNullOrEmpty(storePath))
        {
            return null;
        }

        string kernelDir = Path.Combine(storePath, "kernel-modules", "lib", "modules");
        if (!Directory.Exists(kernelDir))
        {
            return null;
        }

        return Directory.EnumerateDirectories(kernelDir).Select(Path.GetFileName).FirstOrDefault();
    }
}

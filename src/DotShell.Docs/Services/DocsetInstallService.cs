// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Abstractions;
using DotShell.Docs.Infrastructure;
using DotShell.Docs.Models;
using DotShell.Docs.Runtime;

namespace DotShell.Docs.Services;

public sealed class DocsetInstallService
{
    private readonly IDocsetCatalogClient _client;
    private readonly IDocsetArchiveExtractor _extractor;
    private readonly DocsetCatalogService _catalog;
    private readonly DocsetDiscoveryService _discovery;

    public DocsetInstallService(
        IDocsetCatalogClient client,
        IDocsetArchiveExtractor extractor,
        DocsetCatalogService catalog,
        DocsetDiscoveryService discovery)
    {
        _client = client;
        _extractor = extractor;
        _catalog = catalog;
        _discovery = discovery;
    }

    public DotDocset Install(string? name, string? archiveUrl, string? localPath, bool force)
    {
        ImperativeInstallPolicy.EnsureAllowed();

        string userStore = DocsetSearchPaths.GetUserDocsetDirectory();
        Directory.CreateDirectory(userStore);

        if (!string.IsNullOrWhiteSpace(localPath))
        {
            return InstallFromLocal(localPath, userStore, force, name);
        }

        string url = archiveUrl ?? string.Empty;
        string resolvedName = name ?? string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException("Install-DotDocset requires -Name, -ArchiveUrl, or -LocalPath.");
            }

            DotDocsetCatalogEntry entry = _catalog.ResolveByName(name);
            url = entry.ArchiveUrl
                ?? throw new InvalidOperationException($"Catalog entry '{entry.Name}' does not include an archive URL.");
            resolvedName = entry.Name;
        }

        if (string.IsNullOrWhiteSpace(resolvedName))
        {
            resolvedName = GuessNameFromUrl(url);
        }

        EnsureNotInstalledOrForce(resolvedName, force);

        string tempFile = Path.Combine(Path.GetTempPath(), "dotshell-docset-" + Guid.NewGuid().ToString("N") + GuessExtension(url));
        try
        {
            _client.DownloadFile(new Uri(url, UriKind.Absolute), tempFile);
            string extracted = _extractor.Extract(tempFile, userStore);
            MaybeRename(extracted, resolvedName, userStore);
            return _discovery.GetRequired(resolvedName);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    public void Uninstall(string name)
    {
        ImperativeInstallPolicy.EnsureAllowed();
        DotDocset docset = _discovery.GetRequired(name);

        if (DocsetDiscoveryService.IsReadOnlySystemDocset(docset.Path)
            || !DocsetDiscoveryService.IsUserInstalled(docset.Path))
        {
            throw new InvalidOperationException(
                $"Docset '{docset.Name}' is a read-only Nix store or system docset at '{docset.Path}'. " +
                "Remove it from programs.dotshell.docs.docsets and rebuild the system instead of using Uninstall-DotDocset.");
        }

        Directory.Delete(docset.Path, recursive: true);
    }

    private DotDocset InstallFromLocal(string localPath, string userStore, bool force, string? name)
    {
        string full = Path.GetFullPath(localPath);
        if (Directory.Exists(full))
        {
            string bundleName = name ?? Path.GetFileNameWithoutExtension(full);
            EnsureNotInstalledOrForce(bundleName, force);
            SafeDocsetArchiveExtractor.CopyDocsetDirectory(full, userStore);
            return _discovery.GetRequired(bundleName);
        }

        if (!File.Exists(full))
        {
            throw new FileNotFoundException("Local docset path was not found.", full);
        }

        string resolvedName = name ?? GuessNameFromUrl(full);
        EnsureNotInstalledOrForce(resolvedName, force);
        string extracted = _extractor.Extract(full, userStore);
        MaybeRename(extracted, resolvedName, userStore);
        return _discovery.GetRequired(resolvedName);
    }

    private void EnsureNotInstalledOrForce(string name, bool force)
    {
        IReadOnlyList<DotDocset> matches = _discovery.List(new[] { name });
        DotDocset? existing = matches.Count > 0 ? matches[0] : null;
        if (existing is null)
        {
            return;
        }

        if (!force)
        {
            throw new InvalidOperationException($"Docset '{name}' is already installed. Use -Force to replace it.");
        }

        if (!DocsetDiscoveryService.IsUserInstalled(existing.Path))
        {
            throw new InvalidOperationException(
                $"Docset '{name}' is installed from a read-only source at '{existing.Path}' and cannot be replaced imperatively.");
        }

        Directory.Delete(existing.Path, recursive: true);
    }

    private static void MaybeRename(string extracted, string desiredName, string userStore)
    {
        if (string.IsNullOrWhiteSpace(desiredName))
        {
            return;
        }

        string desired = Path.Combine(userStore, desiredName.EndsWith(".docset", StringComparison.OrdinalIgnoreCase) ? desiredName : desiredName + ".docset");
        if (string.Equals(Path.GetFullPath(extracted), Path.GetFullPath(desired), StringComparison.Ordinal))
        {
            return;
        }

        if (Directory.Exists(desired))
        {
            Directory.Delete(desired, recursive: true);
        }

        Directory.Move(extracted, desired);
    }

    private static string GuessNameFromUrl(string url)
    {
        string file = url;
        try
        {
            file = Path.GetFileName(new Uri(url, UriKind.RelativeOrAbsolute).IsAbsoluteUri ? new Uri(url).AbsolutePath : url);
        }
        catch (UriFormatException)
        {
            file = Path.GetFileName(url);
        }

        file = file.Replace(".tar.gz", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(".tgz", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(".zip", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(".docset", string.Empty, StringComparison.OrdinalIgnoreCase);
        return string.IsNullOrWhiteSpace(file) ? "docset" : file;
    }

    private static string GuessExtension(string url)
    {
        if (url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return ".zip";
        }

        if (url.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
        {
            return ".tar.gz";
        }

        return ".tgz";
    }
}

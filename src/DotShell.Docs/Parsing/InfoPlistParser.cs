// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Xml.Linq;
using DotShell.Docs.Models;

namespace DotShell.Docs.Parsing;

public static class InfoPlistParser
{
    public static DocsetInfo ParseFile(string plistPath)
    {
        if (!File.Exists(plistPath))
        {
            throw new FileNotFoundException("Docset Info.plist was not found.", plistPath);
        }

        return Parse(File.ReadAllText(plistPath), fallbackName: Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(plistPath)) ?? "docset"));
    }

    public static DocsetInfo Parse(string xml, string fallbackName = "docset")
    {
        XDocument document = XDocument.Parse(xml, LoadOptions.None);
        XElement? dict = document.Root?.Name.LocalName == "plist"
            ? document.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "dict")
            : document.Root?.Name.LocalName == "dict" ? document.Root : null;

        if (dict is null)
        {
            throw new InvalidDataException("Info.plist does not contain a plist dictionary.");
        }

        Dictionary<string, string> values = ReadDict(dict);
        string bundleName = FirstNonEmpty(values, "CFBundleName", "CFBundleDisplayName") ?? TrimDocsetSuffix(fallbackName);
        string identifier = FirstNonEmpty(values, "CFBundleIdentifier") ?? bundleName;
        values.TryGetValue("DocSetPlatformFamily", out string? family);
        values.TryGetValue("dashIndexFilePath", out string? dashIndex);

        return new DocsetInfo
        {
            BundleName = bundleName,
            BundleIdentifier = identifier,
            PlatformFamily = string.IsNullOrWhiteSpace(family) ? null : family,
            DashIndexFilePath = string.IsNullOrWhiteSpace(dashIndex) ? null : dashIndex,
        };
    }

    private static Dictionary<string, string> ReadDict(XElement dict)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string? pendingKey = null;
        foreach (XElement child in dict.Elements())
        {
            if (child.Name.LocalName == "key")
            {
                pendingKey = child.Value.Trim();
                continue;
            }

            if (pendingKey is null)
            {
                continue;
            }

            values[pendingKey] = ReadValue(child);
            pendingKey = null;
        }

        return values;
    }

    private static string ReadValue(XElement element)
    {
        return element.Name.LocalName switch
        {
            "true" => "true",
            "false" => "false",
            _ => element.Value.Trim(),
        };
    }

    private static string? FirstNonEmpty(Dictionary<string, string> values, params string[] keys)
    {
        foreach (string key in keys)
        {
            if (values.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static string TrimDocsetSuffix(string name)
    {
        return name.EndsWith(".docset", StringComparison.OrdinalIgnoreCase)
            ? name[..^".docset".Length]
            : name;
    }
}

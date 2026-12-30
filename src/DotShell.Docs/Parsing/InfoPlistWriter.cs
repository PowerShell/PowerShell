// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Security;
using System.Text;

namespace DotShell.Docs.Parsing;

public static class InfoPlistWriter
{
    public static string Write(string bundleName, string identifier, string platformFamily, string dashIndexFilePath = "index.html")
    {
        var xml = new StringBuilder();
        xml.AppendLine("""<?xml version="1.0" encoding="UTF-8"?>""");
        xml.AppendLine("""<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">""");
        xml.AppendLine("""<plist version="1.0">""");
        xml.AppendLine("<dict>");
        Append(xml, "CFBundleIdentifier", identifier);
        Append(xml, "CFBundleName", bundleName);
        Append(xml, "DocSetPlatformFamily", platformFamily);
        Append(xml, "dashIndexFilePath", dashIndexFilePath);
        xml.AppendLine("  <key>isDashDocset</key>");
        xml.AppendLine("  <true/>");
        xml.AppendLine("</dict>");
        xml.AppendLine("</plist>");
        return xml.ToString();
    }

    public static string DeriveIdentifier(string name)
    {
        var chars = name.Trim().ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
        string slug = new string(chars).Trim('-');
        while (slug.Contains("--", StringComparison.Ordinal))
        {
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        }

        return string.IsNullOrEmpty(slug) ? "docset" : slug;
    }

    private static void Append(StringBuilder xml, string key, string value)
    {
        xml.Append("  <key>").Append(SecurityElement.Escape(key)).AppendLine("</key>");
        xml.Append("  <string>").Append(SecurityElement.Escape(value)).AppendLine("</string>");
    }
}

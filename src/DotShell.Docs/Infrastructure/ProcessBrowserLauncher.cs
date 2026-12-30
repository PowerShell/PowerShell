// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Diagnostics;
using DotShell.Docs.Abstractions;

namespace DotShell.Docs.Infrastructure;

public sealed class ProcessBrowserLauncher : IBrowserLauncher
{
    public void Open(string uri)
    {
        string? browser = Environment.GetEnvironmentVariable("BROWSER");
        string fileName;
        var arguments = new List<string>();

        if (!string.IsNullOrWhiteSpace(browser))
        {
            string[] parts = browser.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            fileName = parts[0];
            arguments.AddRange(parts.Skip(1));
        }
        else if (OperatingSystem.IsMacOS())
        {
            fileName = "open";
        }
        else if (OperatingSystem.IsWindows())
        {
            fileName = "cmd";
            arguments.Add("/c");
            arguments.Add("start");
            arguments.Add(string.Empty);
        }
        else
        {
            fileName = "xdg-open";
        }

        arguments.Add(uri);

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to launch browser '{fileName}'.");
    }
}

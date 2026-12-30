// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Diagnostics;
using DotShell.Archive.Abstractions;
using DotShell.Archive.Models;

namespace DotShell.Archive.Runtime;

public sealed class ProcessArchiveToolRunner : IArchiveToolRunner
{
    public ArchiveToolResult Run(ArchiveToolRequest request)
    {
        if (!string.IsNullOrEmpty(request.PipeFromFileName))
        {
            return RunPiped(request);
        }

        return RunSingle(request.FileName, request.Arguments, request.WorkingDirectory, request.Environment, stdin: null);
    }

    public bool ExistsOnPath(string fileName)
    {
        if (Path.IsPathRooted(fileName))
        {
            return File.Exists(fileName);
        }

        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        foreach (string directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(directory, fileName);
            if (File.Exists(candidate))
            {
                return true;
            }
        }

        return false;
    }

    private static ArchiveToolResult RunPiped(ArchiveToolRequest request)
    {
        var producerInfo = CreateStartInfo(request.PipeFromFileName!, request.PipeFromArguments ?? Array.Empty<string>(), request.WorkingDirectory, request.Environment, redirectStdin: false);
        producerInfo.RedirectStandardOutput = true;
        var consumerInfo = CreateStartInfo(request.FileName, request.Arguments, request.WorkingDirectory, request.Environment, redirectStdin: true);

        using var producer = Process.Start(producerInfo)
            ?? throw new InvalidOperationException($"Failed to start '{request.PipeFromFileName}'.");
        using var consumer = Process.Start(consumerInfo)
            ?? throw new InvalidOperationException($"Failed to start '{request.FileName}'.");

        Task copy = producer.StandardOutput.BaseStream.CopyToAsync(consumer.StandardInput.BaseStream)
            .ContinueWith(_ => consumer.StandardInput.Close(), TaskScheduler.Default);
        string stdout = consumer.StandardOutput.ReadToEnd();
        string stderr = consumer.StandardError.ReadToEnd() + producer.StandardError.ReadToEnd();
        producer.WaitForExit();
        consumer.WaitForExit();
        copy.GetAwaiter().GetResult();

        int exit = consumer.ExitCode != 0 ? consumer.ExitCode : producer.ExitCode;
        return new ArchiveToolResult
        {
            ExitCode = exit,
            StandardOutput = stdout,
            StandardError = stderr,
        };
    }

    private static ArchiveToolResult RunSingle(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        IReadOnlyDictionary<string, string>? environment,
        string? stdin)
    {
        var startInfo = CreateStartInfo(fileName, arguments, workingDirectory, environment, redirectStdin: stdin is not null);
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start '{fileName}'.");

        if (stdin is not null)
        {
            process.StandardInput.Write(stdin);
            process.StandardInput.Close();
        }

        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return new ArchiveToolResult
        {
            ExitCode = process.ExitCode,
            StandardOutput = stdout,
            StandardError = stderr,
        };
    }

    private static ProcessStartInfo CreateStartInfo(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        IReadOnlyDictionary<string, string>? environment,
        bool redirectStdin)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = redirectStdin,
            UseShellExecute = false,
        };

        if (!string.IsNullOrEmpty(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            foreach (KeyValuePair<string, string> pair in environment)
            {
                startInfo.Environment[pair.Key] = pair.Value;
            }
        }

        return startInfo;
    }
}

// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Diagnostics;
using DotShell.Deploy.Abstractions;

namespace DotShell.Deploy.Runtime;

public sealed class ProcessRunner : IProcessRunner
{
    public ProcessResult Run(ProcessRequest request)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = request.FileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = request.StandardInput is not null,
            UseShellExecute = false,
        };

        if (!string.IsNullOrEmpty(request.WorkingDirectory))
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (string argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (request.Environment is not null)
        {
            foreach (KeyValuePair<string, string> pair in request.Environment)
            {
                startInfo.Environment[pair.Key] = pair.Value;
            }
        }

        var stopwatch = Stopwatch.StartNew();
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start '{request.FileName}'.");

        if (request.StandardInput is not null)
        {
            process.StandardInput.BaseStream.Write(request.StandardInput, 0, request.StandardInput.Length);
            process.StandardInput.Close();
        }

        string stdout = string.Empty;
        string stderr = string.Empty;
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        bool exited;
        if (request.Timeout is TimeSpan timeout)
        {
            exited = process.WaitForExit((int)Math.Clamp(timeout.TotalMilliseconds, 1, int.MaxValue));
        }
        else
        {
            process.WaitForExit();
            exited = true;
        }

        if (!exited)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }

            stdout = stdoutTask.GetAwaiter().GetResult();
            stderr = stderrTask.GetAwaiter().GetResult();
            stopwatch.Stop();
            return new ProcessResult
            {
                ExitCode = -1,
                StandardOutput = stdout,
                StandardError = string.IsNullOrEmpty(stderr) ? "Process timed out." : stderr,
                TimedOut = true,
                Duration = stopwatch.Elapsed,
            };
        }

        stdout = stdoutTask.GetAwaiter().GetResult();
        stderr = stderrTask.GetAwaiter().GetResult();
        stopwatch.Stop();

        return new ProcessResult
        {
            ExitCode = process.ExitCode,
            StandardOutput = stdout,
            StandardError = stderr,
            Duration = stopwatch.Elapsed,
        };
    }
}

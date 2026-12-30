// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DotShell.Edit.Abstractions;
using DotShell.Edit.Models;
using DotShell.Edit.Services;
using Xunit;

namespace PSTests.Parallel
{
    public sealed class FakeEditorRunner : IEditorProcessRunner
    {
        public HashSet<string> Commands { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<EditorProcessRequest> Requests { get; } = new();

        public Func<EditorProcessRequest, EditorProcessResult> Handler { get; set; } =
            _ => new EditorProcessResult { ExitCode = 0, StandardOutput = string.Empty, StandardError = string.Empty };

        public EditorProcessResult Run(EditorProcessRequest request)
        {
            Requests.Add(request);
            return Handler(request);
        }

        public bool CommandExists(string fileName) => Commands.Contains(fileName);
    }

    public static class DotShellEditTests
    {
        [Fact]
        public static void EditPrefersDotshellEditorAndPassesLineDiffAndReadOnly()
        {
            var runner = new FakeEditorRunner();
            runner.Commands.Add("dotshell-editor");
            runner.Commands.Add("nvim");

            var service = new EditorLaunchService(runner);
            Assert.Equal("dotshell-editor", service.ResolveEditor(null));

            IReadOnlyList<string> arguments = service.BuildArguments(new EditorLaunchRequest
            {
                Paths = new[] { "a.nix", "b.nix" },
                Line = 12,
                Diff = true,
                ReadOnly = true,
            });

            Assert.Equal(new[] { "-d", "-R", "+12", "a.nix", "b.nix" }, arguments);
        }

        [Fact]
        public static void EditFallsBackToEnvironmentThenNvim()
        {
            string previousEditor = Environment.GetEnvironmentVariable("EDITOR");
            string previousDot = Environment.GetEnvironmentVariable("DOTSHELL_EDITOR");
            Environment.SetEnvironmentVariable("DOTSHELL_EDITOR", null);
            Environment.SetEnvironmentVariable("EDITOR", "custom-editor");
            try
            {
                var runner = new FakeEditorRunner();
                runner.Commands.Add("nvim");
                Assert.Equal("custom-editor", new EditorLaunchService(runner).ResolveEditor(null));
            }
            finally
            {
                Environment.SetEnvironmentVariable("EDITOR", previousEditor);
                Environment.SetEnvironmentVariable("DOTSHELL_EDITOR", previousDot);
            }
        }

        [Fact]
        public static void EditLaunchIsInteractiveAndHonorsNoTree()
        {
            var runner = new FakeEditorRunner();
            runner.Commands.Add("dotshell-editor");

            new EditorLaunchService(runner).Launch(new EditorLaunchRequest
            {
                Paths = new[] { "/tmp/project" },
                NoTree = true,
            });

            EditorProcessRequest request = Assert.Single(runner.Requests);
            Assert.True(request.Interactive);
            Assert.Equal("dotshell-editor", request.FileName);
            Assert.Equal("/tmp/project", Assert.Single(request.Arguments));
            Assert.Equal("1", request.Environment?["DOTSHELL_EDITOR_NO_TREE"]);
        }

        [Fact]
        public static void FormatDetectsFormatterAndSupportsCheck()
        {
            var runner = new FakeEditorRunner();
            runner.Commands.Add("nixfmt");
            runner.Handler = _ => new EditorProcessResult
            {
                ExitCode = 1,
                StandardOutput = string.Empty,
                StandardError = "would reformat",
            };

            var service = new FormatService(runner);
            Assert.Equal("nixfmt", service.DetectFormatter("flake.nix", null));

            DotFormatResult result = service.Format("/tmp/flake.nix", check: true, formatter: null, whatIf: false);
            Assert.False(result.Success);
            Assert.True(result.Changed);
            Assert.Equal("nixfmt", result.Formatter);
            Assert.Contains(runner.Requests, r => r.FileName == "nixfmt" && r.Arguments.Contains("--check"));
        }

        [Fact]
        public static void FormatReportsMissingFormatterWithoutThrowing()
        {
            var runner = new FakeEditorRunner();
            DotFormatResult result = new FormatService(runner).Format("/tmp/notes.md", check: false, formatter: null, whatIf: false);
            Assert.False(result.Success);
            Assert.Contains("prettier", result.Error);
        }

        [Fact]
        public static void FindUsesFdWhenPresentAndFallsBackOtherwise()
        {
            var withFd = new FakeEditorRunner();
            withFd.Commands.Add("fd");
            withFd.Handler = _ => new EditorProcessResult
            {
                ExitCode = 0,
                StandardOutput = "/tmp/src/main.nix\n",
                StandardError = string.Empty,
            };

            IReadOnlyList<DotFileMatch> fdMatches = new FindFileService(withFd).Find("/tmp/src", "main", new[] { "nix" }, hidden: false);
            Assert.Single(fdMatches);
            Assert.Equal("main.nix", fdMatches[0].Name);
            Assert.Contains(withFd.Requests, r => r.FileName == "fd" && r.Arguments.Contains("--extension") && r.Arguments.Contains("nix"));

            string temp = Path.Combine(Path.GetTempPath(), "dotshell-edit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            File.WriteAllText(Path.Combine(temp, "hello.nix"), "{ }");
            File.WriteAllText(Path.Combine(temp, "skip.txt"), "no");
            try
            {
                var fallback = new FakeEditorRunner();
                IReadOnlyList<DotFileMatch> matches = new FindFileService(fallback).Find(temp, "hello", new[] { "nix" }, hidden: false);
                Assert.Single(matches);
                Assert.Empty(fallback.Requests);
            }
            finally
            {
                Directory.Delete(temp, recursive: true);
            }
        }

        [Fact]
        public static void SearchParsesRipgrepJsonIntoStructuredMatches()
        {
            var runner = new FakeEditorRunner();
            runner.Commands.Add("rg");
            runner.Handler = _ => new EditorProcessResult
            {
                ExitCode = 0,
                StandardOutput = """
                    {"type":"begin","data":{"path":{"text":"flake.nix"}}}
                    {"type":"match","data":{"path":{"text":"flake.nix"},"lines":{"text":"  description = \"Dot Shell\";\n"},"line_number":2,"submatches":[{"match":{"text":"Dot Shell"},"start":18,"end":27}]}}
                    {"type":"end","data":{"path":{"text":"flake.nix"}}}
                    """,
                StandardError = string.Empty,
            };

            IReadOnlyList<DotTextMatch> matches = new SearchTextService(runner).Search("Dot Shell", ".", new[] { "*.nix" }, caseSensitive: true);
            DotTextMatch match = Assert.Single(matches);
            Assert.Equal("flake.nix", match.Path);
            Assert.Equal(2, match.LineNumber);
            Assert.Equal(19, match.Column);
            Assert.Equal("Dot Shell", match.MatchText);
            Assert.Contains(runner.Requests, r => r.FileName == "rg" && r.Arguments.Contains("--json") && r.Arguments.Contains("--glob"));
        }
    }
}

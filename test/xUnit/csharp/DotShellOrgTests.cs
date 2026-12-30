// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DotShell.Org.Abstractions;
using DotShell.Org.Models;
using DotShell.Org.Parser;
using DotShell.Org.Runtime;
using DotShell.Org.Services;
using Xunit;

namespace PSTests.Parallel
{
    public sealed class FakeOrgClock : IOrgClock
    {
        public DateTime Now { get; set; } = new DateTime(2026, 12, 30, 12, 0, 0);
    }

    public sealed class FakeBabelExecutor : IBabelExecutor
    {
        public List<BabelExecutionRequest> Requests { get; } = new();

        public BabelExecutionResult Execute(BabelExecutionRequest request)
        {
            Requests.Add(request);
            return new BabelExecutionResult
            {
                ExitCode = 0,
                StandardOutput = request.Language + ":" + request.Code.Trim(),
                StandardError = string.Empty,
            };
        }
    }

    public static class DotShellOrgTests
    {
        private const string Sample = """
            #+TITLE: Dot Shell Notes
            #+AUTHOR: Ada
            #+TODO: TODO IN-PROGRESS WAITING | DONE CANCELED
            #+FILETAGS: :work:
            #+PROPERTY: Effort_ALL 0:15 1:00

            * TODO [#A] Write parser :nix:
            SCHEDULED: <2026-12-30 Wed 09:00 +1w> DEADLINE: <2027-01-05 Tue>
            :PROPERTIES:
            :ID: parser-1
            :EFFORT: 1:00
            :CATEGORY: work
            :CUSTOM_ID: parser
            :END:
            :LOGBOOK:
            CLOCK: [2026-12-29 Tue 10:00]--[2026-12-29 Tue 11:30] =>  1:30
            :END:
            Body with [[https://example.com][example]] and [[file:notes.org]].
            - [ ] first
            - [X] second
            - [-] third
            | col1 | col2 |
            |------+------|
            | a    | b    |
            #+NAME: hello
            #+BEGIN_SRC python :results output :tangle /tmp/hello.py :mkdirp yes :var x=1
            print("hello")
            #+END_SRC
            #+RESULTS: hello
            : hello
            ** WAITING Nested child
            Child body
            """;

        [Fact]
        public static void ParserReadsHeadlinesPlanningDrawersTablesLinksAndBabel()
        {
            OrgDocument document = new OrgParser().Parse(Sample, "/tmp/notes.org");
            Assert.Equal("Dot Shell Notes", document.Title);
            Assert.Equal("Ada", document.Author);
            Assert.Contains("IN-PROGRESS", document.TodoConfig.TodoStates);
            Assert.Contains("CANCELED", document.TodoConfig.DoneStates);
            Assert.Contains("work", document.FileTags);

            OrgNode parent = document.Headlines[0];
            Assert.Equal("TODO", parent.Todo);
            Assert.Equal("A", parent.Priority);
            Assert.Equal("Write parser", parent.Title);
            Assert.Contains("nix", parent.Tags);
            Assert.Contains("work", parent.InheritedTags);
            Assert.Equal("parser-1", parent.Id);
            Assert.Equal("1:00", parent.Properties["EFFORT"]);
            Assert.Equal("work", parent.Properties["CATEGORY"]);
            Assert.Equal("parser", parent.Properties["CUSTOM_ID"]);
            Assert.NotNull(parent.Scheduled);
            Assert.True(parent.Scheduled!.Active);
            Assert.Equal(new DateTime(2026, 12, 30, 9, 0, 0), parent.Scheduled.Start);
            Assert.Equal("+1w", parent.Scheduled.Repeater!.Raw);
            Assert.Equal(OrgRepeaterKind.Cumulative, parent.Scheduled.Repeater.Kind);
            Assert.NotNull(parent.Deadline);
            Assert.Single(parent.Logbook.Clocks);
            Assert.Equal(TimeSpan.FromMinutes(90), parent.Logbook.Clocks[0].Duration);
            Assert.Equal(2, parent.Links.Count);
            Assert.Equal("https://example.com", parent.Links[0].Target);
            Assert.Equal("example", parent.Links[0].Description);
            Assert.Equal(3, parent.Lists.Count);
            Assert.Equal(OrgCheckboxState.Unchecked, parent.Lists[0].Checkbox);
            Assert.Equal(OrgCheckboxState.Checked, parent.Lists[1].Checkbox);
            Assert.Equal(OrgCheckboxState.Partial, parent.Lists[2].Checkbox);
            Assert.Equal("[1/3]", parent.Cookie);
            Assert.Single(parent.Tables);
            Assert.Equal(new[] { "col1", "col2" }, parent.Tables[0].Headers);
            Assert.Equal("a", parent.Tables[0].DataRows.First()[0]);
            Assert.Single(parent.SourceBlocks);
            Assert.Equal("hello", parent.SourceBlocks[0].Name);
            Assert.Equal("python", parent.SourceBlocks[0].Language);
            Assert.Equal("/tmp/hello.py", parent.SourceBlocks[0].TanglePath);
            Assert.Equal("yes", parent.SourceBlocks[0].Arguments["mkdirp"]);
            Assert.Equal("output", parent.SourceBlocks[0].Arguments["results"]);
            Assert.Contains("print", parent.SourceBlocks[0].Code);

            OrgNode child = Assert.Single(parent.Children);
            Assert.Equal("WAITING", child.Todo);
            Assert.Contains("work", child.InheritedTags);
            Assert.Contains("nix", child.InheritedTags);
        }

        [Fact]
        public static void ParserRoundTripsSerializedDocument()
        {
            var parser = new OrgParser();
            OrgDocument original = parser.Parse(Sample, "/tmp/notes.org");
            string serialized = new OrgSerializer().Serialize(original);
            OrgDocument roundTrip = parser.Parse(serialized, "/tmp/notes.org");
            OrgNode node = roundTrip.Headlines[0];
            Assert.Equal("Write parser", node.Title);
            Assert.Equal("parser-1", node.Id);
            Assert.Equal("+1w", node.Scheduled!.Repeater!.Raw);
            Assert.Single(node.Children);
            Assert.Equal("WAITING", node.Children[0].Todo);
        }

        [Fact]
        public static void TimestampParserReadsRangesRepeatersAndInactiveStamps()
        {
            OrgTimestamp inactive = OrgTimestampParser.Parse("[2026-12-30 Wed 08:15]")!;
            Assert.False(inactive.Active);
            Assert.True(inactive.HasTime);

            OrgTimestamp restart = OrgTimestampParser.Parse("<2026-12-30 Wed .+1d>")!;
            Assert.Equal(OrgRepeaterKind.Restart, restart.Repeater!.Kind);

            OrgTimestamp catchUp = OrgTimestampParser.Parse("<2026-01-15 Thu ++1m>")!;
            Assert.Equal(OrgRepeaterKind.CatchUp, catchUp.Repeater!.Kind);

            OrgTimestamp range = OrgTimestampParser.Parse("<2026-12-30 Wed>--<2026-12-31 Thu>")!;
            Assert.Equal(new DateTime(2026, 12, 31), range.End);
        }

        [Fact]
        public static void QueryFiltersByTodoTagPriorityPropertyAndSearch()
        {
            using TempOrgDir dir = TempOrgDir.Create(Sample);
            var service = new OrgQueryService(new OrgWorkspace(new FileSystemOrgFileStore()));
            Assert.Single(service.Query(dir.File, new OrgQuery { Todo = "TODO" }));
            Assert.Equal(2, service.Query(dir.File, new OrgQuery { Tag = "work" }).Count);
            Assert.Single(service.Query(dir.File, new OrgQuery { Tag = "nix", Priority = "A" }));
            Assert.Single(service.Query(dir.File, new OrgQuery { Property = "ID=parser-1" }));
            Assert.Single(service.Query(dir.File, new OrgQuery { Scheduled = true, Deadline = true }));
            Assert.Single(service.Query(dir.File, new OrgQuery { Search = "example.com" }));
            Assert.Single(service.Query(dir.File, new OrgQuery { Level = 2 }));
        }

        [Fact]
        public static void AgendaBuildsTodayWeeklyOverdueAndHonorsFilters()
        {
            string text = """
                * TODO Overdue task
                DEADLINE: <2026-12-28 Mon>
                * TODO Today task
                SCHEDULED: <2026-12-30 Wed>
                * TODO Upcoming task
                DEADLINE: <2027-01-02 Sat>
                * TODO Later task
                SCHEDULED: <2027-02-01 Mon>
                * TODO Unscheduled inbox :home:
                * DONE Finished
                DEADLINE: <2026-12-30 Wed>
                """;
            using TempOrgDir dir = TempOrgDir.Create(text);
            var clock = new FakeOrgClock();
            var service = new OrgAgendaService(new OrgWorkspace(new FileSystemOrgFileStore()), clock);

            IReadOnlyList<OrgAgendaEntry> week = service.Build(dir.Directory, new OrgAgendaQuery { Days = 7 });
            Assert.Contains(week, e => e.Kind == OrgAgendaKind.OverdueDeadline && e.Title == "Overdue task");
            Assert.Contains(week, e => e.Kind == OrgAgendaKind.Today && e.Title == "Today task");
            Assert.Contains(week, e => e.Kind == OrgAgendaKind.Upcoming && e.Title == "Upcoming task");
            Assert.Contains(week, e => e.Kind == OrgAgendaKind.UnscheduledTodo && e.Title == "Unscheduled inbox");
            Assert.DoesNotContain(week, e => e.Title == "Later task");
            Assert.DoesNotContain(week, e => e.Title == "Finished");

            IReadOnlyList<OrgAgendaEntry> today = service.Build(dir.Directory, new OrgAgendaQuery { Today = true });
            Assert.All(today, e => Assert.Equal(OrgAgendaKind.Today, e.Kind));

            IReadOnlyList<OrgAgendaEntry> overdue = service.Build(dir.Directory, new OrgAgendaQuery { Overdue = true });
            Assert.All(overdue, e => Assert.Equal(OrgAgendaKind.OverdueDeadline, e.Kind));

            IReadOnlyList<OrgAgendaEntry> tagged = service.Build(dir.Directory, new OrgAgendaQuery { Tag = "home" });
            Assert.Single(tagged);
            Assert.Equal("Unscheduled inbox", tagged[0].Title);
        }

        [Theory]
        [InlineData("todo")]
        [InlineData("note")]
        [InlineData("journal")]
        [InlineData("meeting")]
        [InlineData("link")]
        public static void CaptureTemplatesAppendTimestampedEntries(string template)
        {
            using TempOrgDir dir = TempOrgDir.Create(string.Empty, createFile: false);
            Environment.SetEnvironmentVariable("DOTSHELL_ORG_DIR", dir.Directory);
            Environment.SetEnvironmentVariable("DOTSHELL_ORG_INBOX", Path.Combine(dir.Directory, "inbox.org"));
            try
            {
                var service = new OrgCaptureService(new FileSystemOrgFileStore(), new FakeOrgClock());
                OrgCaptureResult result = service.Capture(new OrgCaptureRequest
                {
                    Template = template,
                    Title = "Captured",
                    Body = "Details",
                    Tag = "nix",
                    Priority = "B",
                    Url = "https://example.com",
                }, whatIf: false);

                Assert.True(File.Exists(result.Path));
                string written = File.ReadAllText(result.Path);
                Assert.Contains("Captured", written);
                Assert.Contains("Details", written);
                if (template == "journal")
                {
                    Assert.EndsWith("journal.org", result.Path);
                    Assert.Contains("2026-12-30", written);
                }
                else
                {
                    Assert.EndsWith("inbox.org", result.Path);
                }

                if (template == "todo")
                {
                    Assert.Contains("* TODO [#B] Captured :nix:", written);
                }

                if (template == "link")
                {
                    Assert.Contains("[[https://example.com][Captured]]", written);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("DOTSHELL_ORG_DIR", null);
                Environment.SetEnvironmentVariable("DOTSHELL_ORG_INBOX", null);
            }
        }

        [Fact]
        public static void SetTodoWritesClosedAndAdvancesRepeaters()
        {
            using TempOrgDir dir = TempOrgDir.Create("""
                * TODO Once
                * TODO Weekly
                SCHEDULED: <2026-12-30 Wed +1w>
                * TODO Restart
                SCHEDULED: <2026-12-20 Sun .+1d>
                * TODO Catch up
                DEADLINE: <2026-10-15 Thu ++1m>
                """);
            var clock = new FakeOrgClock();
            var service = new OrgTodoService(new OrgWorkspace(new FileSystemOrgFileStore()), clock);

            OrgTodoChangeResult closed = service.SetTodo(dir.File, "DONE", 1, null, null, whatIf: false);
            Assert.Equal("DONE", closed.NewState);
            Assert.Contains("CLOSED: [2026-12-30 Wed 12:00]", File.ReadAllText(dir.File));

            OrgTodoChangeResult weekly = service.SetTodo(dir.File, "DONE", null, "Weekly", null, whatIf: false);
            Assert.True(weekly.Repeated);
            Assert.Equal("TODO", weekly.NewState);
            Assert.Equal(new DateTime(2027, 1, 6), weekly.NextScheduled);
            Assert.Contains("+1w", File.ReadAllText(dir.File));
            Assert.Contains("State \"DONE\"", File.ReadAllText(dir.File));

            OrgTodoChangeResult restart = service.SetTodo(dir.File, "DONE", null, "Restart", null, whatIf: false);
            Assert.Equal(new DateTime(2026, 12, 31), restart.NextScheduled);

            OrgTodoChangeResult catchUp = service.SetTodo(dir.File, "DONE", null, "Catch up", null, whatIf: false);
            Assert.Equal(new DateTime(2027, 1, 15), catchUp.NextDeadline);
        }

        [Fact]
        public static void ClockStartStopAndReportSumDurations()
        {
            using TempOrgDir dir = TempOrgDir.Create("* TODO Timed :work:\n");
            var clock = new FakeOrgClock();
            var service = new OrgClockService(new OrgWorkspace(new FileSystemOrgFileStore()), clock);
            service.Start(dir.File, 1, null, null, whatIf: false);
            clock.Now = clock.Now.AddMinutes(45);
            OrgClockResult stopped = service.Stop(dir.File, 1, null, null, whatIf: false);
            Assert.Equal("0:45", stopped.Duration);
            Assert.Contains("=>  0:45", File.ReadAllText(dir.File));

            IReadOnlyList<OrgClockReportEntry> byFile = service.Report(dir.File, "file", null, null);
            Assert.Equal(45, Assert.Single(byFile).Minutes);
            IReadOnlyList<OrgClockReportEntry> byHeadline = service.Report(dir.File, "headline", null, null);
            Assert.Equal("Timed", Assert.Single(byHeadline).Key);
            IReadOnlyList<OrgClockReportEntry> byTag = service.Report(dir.File, "tag", null, null);
            Assert.Equal("work", Assert.Single(byTag).Key);
        }

        [Fact]
        public static void BabelUsesMockExecutorAndUpdatesResults()
        {
            using TempOrgDir dir = TempOrgDir.Create("""
                * Babel
                #+NAME: greet
                #+BEGIN_SRC python :results output
                print(1)
                #+END_SRC
                """);
            var executor = new FakeBabelExecutor();
            var service = new OrgBabelService(new OrgWorkspace(new FileSystemOrgFileStore()), executor);
            OrgBabelResult result = Assert.Single(service.Execute(dir.File, "greet", "python", updateResults: true, whatIf: false));
            Assert.Equal("python:print(1)", result.Output);
            Assert.Single(executor.Requests);
            string updated = File.ReadAllText(dir.File);
            Assert.Contains("#+RESULTS:", updated);
            Assert.Contains("python:print(1)", updated);

            executor.Requests.Clear();
            service.Execute(dir.File, "greet", null, updateResults: true, whatIf: false);
            string replaced = File.ReadAllText(dir.File);
            Assert.Equal(1, CountOccurrences(replaced, "#+RESULTS:"));
        }

        [Fact]
        public static void TangleExtractsMultipleBlocksAndHonorsMkdirp()
        {
            using TempOrgDir dir = TempOrgDir.Create("""
                #+BEGIN_SRC conf :tangle out/a.conf :mkdirp yes
                alpha
                #+END_SRC
                #+BEGIN_SRC conf :tangle out/a.conf
                beta
                #+END_SRC
                #+BEGIN_SRC nix :tangle out/b.nix :mkdirp yes :tangle-mode (identity #o444)
                { }
                #+END_SRC
                """);
            var workspace = new OrgWorkspace(new FileSystemOrgFileStore());
            IReadOnlyList<OrgTangleResult> results = new OrgTangleService(workspace, new FileSystemOrgFileStore()).Tangle(dir.File, whatIf: false);
            Assert.Equal(2, results.Count);
            string tangled = File.ReadAllText(Path.Combine(dir.Directory, "out", "a.conf"));
            Assert.Contains("alpha", tangled);
            Assert.Contains("beta", tangled);
            Assert.True(File.Exists(Path.Combine(dir.Directory, "out", "b.nix")));
        }

        [Fact]
        public static void ExportersProduceMarkdownHtmlJsonAndRfc5545Ics()
        {
            using TempOrgDir dir = TempOrgDir.Create(Sample);
            var workspace = new OrgWorkspace(new FileSystemOrgFileStore());
            var service = new OrgExportService(workspace, new FileSystemOrgFileStore(), new FakeOrgClock());

            string markdown = service.Export(dir.File, "Markdown", null, whatIf: false).Content;
            Assert.Contains("Write parser", markdown);
            Assert.Contains("[example](https://example.com)", markdown);

            string html = service.Export(dir.File, "Html", null, whatIf: false).Content;
            Assert.Contains("<html", html);
            Assert.Contains("Write parser", html);

            string json = service.Export(dir.File, "Json", null, whatIf: false).Content;
            Assert.Contains("parser-1", json);

            string ics = service.Export(dir.File, "Ics", null, whatIf: false).Content;
            Assert.StartsWith("BEGIN:VCALENDAR", ics);
            Assert.Contains("VERSION:2.0", ics);
            Assert.Contains("BEGIN:VEVENT", ics);
            Assert.Contains("BEGIN:VTODO", ics);
            Assert.Contains("END:VCALENDAR", ics);
            Assert.Contains("\r\n", ics);
            Assert.Contains("UID:", ics);
            Assert.Contains("DTSTAMP:", ics);
        }

        [Fact]
        public static void ConvertFromOrgTableEmitsHeaderedRows()
        {
            var service = new OrgTableService(new OrgWorkspace(new FileSystemOrgFileStore()));
            IReadOnlyList<IReadOnlyDictionary<string, string>> rows = service.Convert(null, """
                | Name | Lang |
                |------+------|
                | dotshell | nix |
                | org | emacs |
                """);
            Assert.Equal(2, rows.Count);
            Assert.Equal("dotshell", rows[0]["Name"]);
            Assert.Equal("emacs", rows[1]["Lang"]);
        }

        private static int CountOccurrences(string text, string value)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += value.Length;
            }

            return count;
        }

        private sealed class TempOrgDir : IDisposable
        {
            public string Directory { get; }

            public string File { get; }

            private TempOrgDir(string directory, string file)
            {
                Directory = directory;
                File = file;
            }

            public static TempOrgDir Create(string contents, bool createFile = true)
            {
                string directory = Path.Combine(Path.GetTempPath(), "dotshell-org-" + Guid.NewGuid().ToString("N"));
                System.IO.Directory.CreateDirectory(directory);
                string file = Path.Combine(directory, "notes.org");
                if (createFile)
                {
                    System.IO.File.WriteAllText(file, contents);
                }

                return new TempOrgDir(directory, file);
            }

            public void Dispose()
            {
                if (System.IO.Directory.Exists(Directory))
                {
                    System.IO.Directory.Delete(Directory, recursive: true);
                }
            }
        }
    }
}

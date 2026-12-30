// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Infrastructure;
using DotShell.Docs.Models;
using DotShell.Docs.Parsing;
using DotShell.Docs.Runtime;
using DotShell.Docs.Services;
using Xunit;

namespace PSTests.Parallel
{
    public sealed class FakeDocsetCatalogClient : IDocsetCatalogClient
    {
        public Dictionary<string, string> Strings { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Requested { get; } = new();

        public string DownloadString(Uri uri)
        {
            Requested.Add(uri.ToString());
            if (Strings.TryGetValue(uri.ToString(), out string value))
            {
                return value;
            }

            throw new InvalidOperationException("Unexpected catalog URL: " + uri);
        }

        public void DownloadFile(Uri uri, string destinationPath)
        {
            Requested.Add(uri.ToString());
            if (Files.TryGetValue(uri.ToString(), out byte[] value))
            {
                File.WriteAllBytes(destinationPath, value);
                return;
            }

            throw new InvalidOperationException("Unexpected archive URL: " + uri);
        }
    }

    public sealed class FakeDocsetHttpClient : IDocsetHttpClient
    {
        public Dictionary<string, HttpFetchResult> Responses { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Requested { get; } = new();

        public HttpFetchResult Get(Uri uri)
        {
            Requested.Add(uri.ToString());
            string key = uri.GetLeftPart(UriPartial.Path);
            if (Responses.TryGetValue(uri.ToString(), out HttpFetchResult exact))
            {
                return exact;
            }

            if (Responses.TryGetValue(key, out HttpFetchResult byPath))
            {
                return byPath;
            }

            return new HttpFetchResult
            {
                Uri = uri,
                StatusCode = 404,
                ContentType = "text/plain",
                Body = Encoding.UTF8.GetBytes("missing"),
            };
        }

        public void MapHtml(string url, string html)
        {
            Responses[url] = new HttpFetchResult
            {
                Uri = new Uri(url),
                StatusCode = 200,
                ContentType = "text/html",
                Body = Encoding.UTF8.GetBytes(html),
            };
        }

        public void MapText(string url, string text, string contentType = "text/plain")
        {
            Responses[url] = new HttpFetchResult
            {
                Uri = new Uri(url),
                StatusCode = 200,
                ContentType = contentType,
                Body = Encoding.UTF8.GetBytes(text),
            };
        }
    }

    public sealed class FakeBrowserLauncher : IBrowserLauncher
    {
        public string LastUri { get; private set; }

        public void Open(string uri) => LastUri = uri;
    }

    internal static class DocsetFixture
    {
        public static string CreateSearchIndexDocset(string root, string name = "Nix")
        {
            string bundle = Path.Combine(root, name + ".docset");
            string documents = Path.Combine(bundle, "Contents", "Resources", "Documents");
            Directory.CreateDirectory(documents);
            File.WriteAllText(Path.Combine(bundle, "Contents", "Info.plist"), SamplePlist(name, name.ToLowerInvariant(), name.ToLowerInvariant()));
            File.WriteAllText(Path.Combine(documents, "mkDerivation.html"),
                "<html><head><title>mkDerivation</title></head><body><h1>mkDerivation</h1><p>Build a derivation &amp; install it.</p><pre>mkDerivation { }</pre><ul><li>name</li></ul><p><a href=\"#inputs\">inputs</a></p><a id=\"inputs\"></a><h2>Inputs</h2></body></html>");
            File.WriteAllText(Path.Combine(documents, "index.html"), "<html><body><h1>Nix manual</h1></body></html>");

            string index = Path.Combine(bundle, "Contents", "Resources", "docSet.dsidx");
            RunSqlite(index, """
                CREATE TABLE searchIndex(id INTEGER PRIMARY KEY, name TEXT, type TEXT, path TEXT);
                CREATE UNIQUE INDEX anchor ON searchIndex (name, type, path);
                INSERT INTO searchIndex(name, type, path) VALUES ('mkDerivation', 'Function', 'mkDerivation.html');
                INSERT INTO searchIndex(name, type, path) VALUES ('mkDerivation inputs', 'Section', 'mkDerivation.html#inputs');
                INSERT INTO searchIndex(name, type, path) VALUES ('hello', 'Function', 'mkDerivation.html');
                """);
            return bundle;
        }

        public static string CreateZTokenDocset(string root, string name = "Python")
        {
            string bundle = Path.Combine(root, name + ".docset");
            string documents = Path.Combine(bundle, "Contents", "Resources", "Documents");
            Directory.CreateDirectory(documents);
            File.WriteAllText(Path.Combine(bundle, "Contents", "Info.plist"), SamplePlist(name, "python", "python", "index.html"));
            File.WriteAllText(Path.Combine(documents, "os.html"), "<html><body><h1 id=\"path\">os.path</h1></body></html>");

            string index = Path.Combine(bundle, "Contents", "Resources", "docSet.dsidx");
            RunSqlite(index, """
                CREATE TABLE ZTOKEN (Z_PK INTEGER PRIMARY KEY, ZTOKENNAME TEXT, ZTOKENTYPE INTEGER, ZTOKENMETAINFORMATION INTEGER);
                CREATE TABLE ZTOKENTYPE (Z_PK INTEGER PRIMARY KEY, ZTYPENAME TEXT);
                CREATE TABLE ZTOKENMETAINFORMATION (Z_PK INTEGER PRIMARY KEY, ZFILE INTEGER, ZANCHOR TEXT);
                CREATE TABLE ZFILEPATH (Z_PK INTEGER PRIMARY KEY, ZPATH TEXT);
                INSERT INTO ZTOKENTYPE(Z_PK, ZTYPENAME) VALUES (1, 'Function');
                INSERT INTO ZFILEPATH(Z_PK, ZPATH) VALUES (1, 'os.html');
                INSERT INTO ZTOKENMETAINFORMATION(Z_PK, ZFILE, ZANCHOR) VALUES (1, 1, 'path');
                INSERT INTO ZTOKEN(Z_PK, ZTOKENNAME, ZTOKENTYPE, ZTOKENMETAINFORMATION) VALUES (1, 'os.path', 1, 1);
                """);
            return bundle;
        }

        public static string SamplePlist(string name, string identifier, string family, string dashIndex = null)
        {
            string dash = dashIndex is null ? string.Empty : $"<key>dashIndexFilePath</key><string>{dashIndex}</string>";
            return $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <plist version="1.0">
                <dict>
                  <key>CFBundleName</key><string>{name}</string>
                  <key>CFBundleIdentifier</key><string>{identifier}</string>
                  <key>DocSetPlatformFamily</key><string>{family}</string>
                  {dash}
                  <key>isDashDocset</key><true/>
                </dict>
                </plist>
                """;
        }

        public static void RunSqlite(string db, string sql)
        {
            var start = new ProcessStartInfo
            {
                FileName = "sqlite3",
                RedirectStandardInput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            start.ArgumentList.Add(db);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("sqlite3 missing");
            process.StandardInput.Write(sql);
            process.StandardInput.Close();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(stderr);
            }
        }

        public static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dotshell-docs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static class DotShellDocsTests
    {
        private static readonly object EnvLock = new();

        [Fact]
        public static void InfoPlistParserReadsDashKeys()
        {
            DocsetInfo info = InfoPlistParser.Parse(DocsetFixture.SamplePlist("Nix", "nix", "nixpkgs", "index.html"));
            Assert.Equal("Nix", info.BundleName);
            Assert.Equal("nix", info.BundleIdentifier);
            Assert.Equal("nixpkgs", info.PlatformFamily);
            Assert.Equal("index.html", info.DashIndexFilePath);
        }

        [Fact]
        public static void SearchIndexSchemaIsQueryable()
        {
            string root = DocsetFixture.TempDir();
            try
            {
                string bundle = DocsetFixture.CreateSearchIndexDocset(root);
                var reader = new SqliteCliDocsetIndexReader();
                string index = DocPathResolver.GetIndexPath(bundle);
                Assert.Equal(3, reader.CountEntries(index));
                IReadOnlyList<DocsetIndexHit> hits = reader.Search(index, "mkDeriv", types: null, limit: 10);
                Assert.Equal("mkDerivation", hits[0].Name);
                Assert.Contains(hits, h => h.Name == "mkDerivation inputs");
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public static void ZTokenSchemaIsQueryable()
        {
            string root = DocsetFixture.TempDir();
            try
            {
                string bundle = DocsetFixture.CreateZTokenDocset(root);
                var reader = new SqliteCliDocsetIndexReader();
                IReadOnlyList<DocsetIndexHit> hits = reader.Search(DocPathResolver.GetIndexPath(bundle), "os.path", types: new[] { "Function" }, limit: 5);
                DocsetIndexHit hit = Assert.Single(hits);
                Assert.Equal("os.path", hit.Name);
                Assert.Contains("os.html#path", hit.Path);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public static void DiscoveryHonorsSearchPathPriority()
        {
            lock (EnvLock)
            {
                string envRoot = DocsetFixture.TempDir();
                string userRoot = DocsetFixture.TempDir();
                DocsetFixture.CreateSearchIndexDocset(envRoot, "EnvNix");
                DocsetFixture.CreateSearchIndexDocset(userRoot, "UserNix");

                string previousPath = Environment.GetEnvironmentVariable(DocsetSearchPaths.DocsetPathEnvVar);
                string previousData = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                Environment.SetEnvironmentVariable(DocsetSearchPaths.DocsetPathEnvVar, envRoot);
                Environment.SetEnvironmentVariable("XDG_DATA_HOME", userRoot);
                try
                {
                    // User store is $XDG_DATA_HOME/dotshell/docsets
                    string userStore = Path.Combine(userRoot, "dotshell", "docsets");
                    Directory.CreateDirectory(userStore);
                    DocsetFixture.CreateSearchIndexDocset(userStore, "UserNix");

                    var listed = new DocsetDiscoveryService(new SqliteCliDocsetIndexReader()).List();
                    Assert.Contains(listed, d => d.Name == "EnvNix" && d.Source == "Environment");
                    Assert.Contains(listed, d => d.Name == "UserNix" && d.Source == "User");
                    Assert.True(listed.ToList().FindIndex(d => d.Name == "EnvNix") < listed.ToList().FindIndex(d => d.Name == "UserNix"));
                }
                finally
                {
                    Environment.SetEnvironmentVariable(DocsetSearchPaths.DocsetPathEnvVar, previousPath);
                    Environment.SetEnvironmentVariable("XDG_DATA_HOME", previousData);
                    Directory.Delete(envRoot, recursive: true);
                    Directory.Delete(userRoot, recursive: true);
                }
            }
        }

        [Fact]
        public static void ArchiveExtractorRejectsZipSlip()
        {
            string root = DocsetFixture.TempDir();
            try
            {
                string zipPath = Path.Combine(root, "evil.zip");
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    ZipArchiveEntry entry = zip.CreateEntry("../escape.txt");
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write("nope");
                }

                var extractor = new SafeDocsetArchiveExtractor();
                var ex = Assert.Throws<InvalidDataException>(() => extractor.Extract(zipPath, Path.Combine(root, "out")));
                Assert.Contains("path traversal", ex.Message, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public static void ImperativeInstallIsRefusedWhenDisabled()
        {
            lock (EnvLock)
            {
                string previous = Environment.GetEnvironmentVariable(ImperativeInstallPolicy.EnvironmentVariable);
                Environment.SetEnvironmentVariable(ImperativeInstallPolicy.EnvironmentVariable, "0");
                try
                {
                    var catalog = new FakeDocsetCatalogClient();
                    var discovery = new DocsetDiscoveryService(new SqliteCliDocsetIndexReader());
                    var service = new DocsetInstallService(catalog, new SafeDocsetArchiveExtractor(), new DocsetCatalogService(catalog), discovery);
                    var ex = Assert.Throws<InvalidOperationException>(() => service.Install("Nix", "https://example.invalid/nix.tgz", null, force: false));
                    Assert.Contains("DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0", ex.Message);
                    Assert.Contains("programs.dotshell.docs.docsets", ex.Message);
                    Assert.Empty(catalog.Requested);
                }
                finally
                {
                    Environment.SetEnvironmentVariable(ImperativeInstallPolicy.EnvironmentVariable, previous);
                }
            }
        }

        [Fact]
        public static void HtmlRendererHandlesHeadingsCodeEntitiesAndAnchors()
        {
            var renderer = new TerminalDocHtmlRenderer();
            string html = "<html><body><h1>Hello</h1><p>A &amp; B</p><pre>code block</pre><a id=\"spot\"></a><h2>Later</h2></body></html>";
            string rendered = renderer.Render(html, new DocHtmlRenderOptions { Plain = true });
            Assert.Contains("HELLO", rendered);
            Assert.Contains("A & B", rendered);
            Assert.Contains("code block", rendered);

            string sliced = renderer.Render(html, new DocHtmlRenderOptions { Plain = true, Anchor = "spot" });
            Assert.Contains("LATER", sliced);
            Assert.DoesNotContain("HELLO", sliced);
        }

        [Fact]
        public static void SearchThenOpenPipelineWorks()
        {
            lock (EnvLock)
            {
                string root = DocsetFixture.TempDir();
                string previous = Environment.GetEnvironmentVariable(DocsetSearchPaths.DocsetPathEnvVar);
                Environment.SetEnvironmentVariable(DocsetSearchPaths.DocsetPathEnvVar, root);
                try
                {
                    DocsetFixture.CreateSearchIndexDocset(root, "Nix");
                    var search = new DocsetSearchService(new SqliteCliDocsetIndexReader(), new DocsetDiscoveryService(new SqliteCliDocsetIndexReader()));
                    IReadOnlyList<DotDocEntry> hits = search.Search("mkDerivation", new[] { "Nix" }, types: null, limit: 5);
                    Assert.True(hits.Count > 0, "Expected Search-DotDoc to find mkDerivation.");
                    DotDocEntry entry = hits[0];
                    Assert.Equal("mkDerivation", entry.Name);
                    Assert.True(File.Exists(entry.FullPath));

                    var opener = new DocsetOpenService(search, new TerminalDocHtmlRenderer(), new FakeBrowserLauncher());
                    string text = opener.Open(opener.Resolve(entry, null, null), browser: false, raw: false, plain: true);
                    Assert.Contains("MKDERIVATION", text);
                    Assert.Contains("Build a derivation & install it.", text);
                }
                finally
                {
                    Environment.SetEnvironmentVariable(DocsetSearchPaths.DocsetPathEnvVar, previous);
                    Directory.Delete(root, recursive: true);
                }
            }
        }

        [Fact]
        public static void CatalogFindUsesInjectedClientOnly()
        {
            var client = new FakeDocsetCatalogClient();
            client.Strings[DocsetCatalogService.DefaultCatalogUrl] = """[{"name":"Nix","urls":["https://example.test/nix.xml"],"description":"Nix manual"}]""";
            client.Strings["https://example.test/nix.xml"] = """
                <entry><version>2.0</version><url>https://example.test/nix.tgz</url></entry>
                """;
            var entries = new DocsetCatalogService(client).Find("Nix", feedUrl: null);
            DotDocsetCatalogEntry entry = Assert.Single(entries);
            Assert.Equal("Nix", entry.Name);
            Assert.Equal("https://example.test/nix.tgz", entry.ArchiveUrl);
            Assert.Equal("2.0", entry.Version);
        }

        [Fact]
        public static void RobotsTxtDisallowIsHonored()
        {
            var rules = new RobotsTxtParser().Parse("""
                User-agent: *
                Disallow: /guide/private
                Allow: /guide/private/ok
                User-agent: DotShell
                Disallow: /guide/secret
                """);
            Assert.False(rules.IsAllowed(new Uri("https://docs.example.com/guide/private/page.html")));
            Assert.True(rules.IsAllowed(new Uri("https://docs.example.com/guide/private/ok/index.html")));
            Assert.False(rules.IsAllowed(new Uri("https://docs.example.com/guide/secret.html")));
            Assert.True(rules.IsAllowed(new Uri("https://docs.example.com/guide/intro.html")));
        }

        [Fact]
        public static void CrawlerStaysOnOriginAndPathPrefix()
        {
            var http = SeedSite();
            var crawler = new DocsetCrawler(http, new RobotsTxtParser());
            CrawlResult result = crawler.Crawl(new DocsetBuildRequest
            {
                Url = new Uri("https://docs.example.com/guide/"),
                Name = "Example",
                OutputDirectory = Path.GetTempPath(),
                MaxDepth = 3,
                MaxPages = 50,
                DelayMs = 0,
                Concurrency = 1,
                IgnoreRobotsTxt = true,
            });

            Assert.Contains(result.Pages, p => p.RelativePath.Contains("guide/", StringComparison.Ordinal));
            Assert.DoesNotContain(result.Pages, p => p.Url.Host != "docs.example.com");
            Assert.DoesNotContain(result.Pages, p => p.Url.AbsolutePath.StartsWith("/blog", StringComparison.Ordinal));
            Assert.DoesNotContain(http.Requested, u => u.Contains("evil.example", StringComparison.Ordinal));
        }

        [Fact]
        public static void CrawlerHonorsDepthPagesAndPatterns()
        {
            var http = SeedSite();
            var crawler = new DocsetCrawler(http, new RobotsTxtParser());
            CrawlResult depth = crawler.Crawl(Request(maxDepth: 0, maxPages: 50));
            Assert.Single(depth.Pages);

            CrawlResult pages = crawler.Crawl(Request(maxDepth: 3, maxPages: 1));
            Assert.Single(pages.Pages);

            CrawlResult include = crawler.Crawl(Request(maxDepth: 3, maxPages: 50, include: new[] { "install" }));
            Assert.Contains(include.Pages, p => p.Url.ToString().Contains("install", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(include.Pages, p => p.Url.AbsolutePath.Contains("/blog", StringComparison.OrdinalIgnoreCase));

            CrawlResult exclude = crawler.Crawl(Request(maxDepth: 3, maxPages: 50, exclude: new[] { "install" }));
            Assert.DoesNotContain(exclude.Pages, p => p.Url.ToString().Contains("install", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public static void LinkRewriterProducesRelativePaths()
        {
            var rewriter = new HtmlLinkRewriter();
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["https://docs.example.com/guide/index.html"] = "guide/index.html",
                ["https://docs.example.com/guide/install.html"] = "guide/install.html",
            };
            string html = """<a href="install.html">Install</a> <a href="/guide/">Home</a>""";
            string rewritten = rewriter.Rewrite(html, new Uri("https://docs.example.com/guide/index.html"), map);
            Assert.Contains("href=\"install.html\"", rewritten);
            Assert.Contains("href=\"index.html\"", rewritten);
        }

        [Fact]
        public static void SymbolExtractorFindsHeadingsAndDefinitions()
        {
            string html = """
                <html><head><title>API</title></head>
                <body>
                  <h1>API</h1>
                  <h2 id="mkDerivation">mkDerivation</h2>
                  <h3 id="inputs">Inputs</h3>
                  <dl><dt id="hello"><code>hello()</code></dt><dd>greet</dd></dl>
                </body></html>
                """;
            IReadOnlyList<HtmlSymbol> symbols = new HtmlSymbolExtractor().Extract(html, "api.html");
            Assert.Contains(symbols, s => s.Type == "Guide" && s.Name == "API");
            Assert.Contains(symbols, s => s.Name == "mkDerivation" && s.Path == "api.html#mkDerivation");
            Assert.Contains(symbols, s => s.Name == "Inputs" && s.Path == "api.html#inputs");
            Assert.Contains(symbols, s => s.Type == "Function" && s.Name.Contains("hello"));
        }

        [Fact]
        public static void InfoPlistWriterEmitsDashKeys()
        {
            string xml = InfoPlistWriter.Write("Example Docs", "example-docs", "example-docs", "guide/index.html");
            DocsetInfo info = InfoPlistParser.Parse(xml);
            Assert.Equal("Example Docs", info.BundleName);
            Assert.Equal("example-docs", info.BundleIdentifier);
            Assert.Equal("example-docs", info.PlatformFamily);
            Assert.Equal("guide/index.html", info.DashIndexFilePath);
            Assert.Contains("<true/>", xml);
        }

        [Fact]
        public static void ScraperBuildsSearchableDocsetOffline()
        {
            lock (EnvLock)
            {
            string root = DocsetFixture.TempDir();
            string previous = Environment.GetEnvironmentVariable(DocsetSearchPaths.DocsetPathEnvVar);
            Environment.SetEnvironmentVariable(DocsetSearchPaths.DocsetPathEnvVar, root);
            try
            {
                var http = SeedSite();
                var builder = new DocsetBuilder(
                    new DocsetCrawler(http, new RobotsTxtParser()),
                    new HtmlLinkRewriter(),
                    new HtmlSymbolExtractor(),
                    new SqliteCliDocsetIndexWriter(),
                    http);

                DocsetBuildResult result = builder.Build(new DocsetBuildRequest
                {
                    Url = new Uri("https://docs.example.com/guide/"),
                    Name = "Example",
                    OutputDirectory = root,
                    MaxDepth = 3,
                    MaxPages = 20,
                    DelayMs = 0,
                    Concurrency = 1,
                    IgnoreRobotsTxt = true,
                    Force = true,
                });

                Assert.True(result.PagesCrawled >= 2);
                Assert.True(result.EntriesIndexed >= 2);
                Assert.True(File.Exists(Path.Combine(result.OutputPath, "Contents", "Info.plist")));
                Assert.True(File.Exists(Path.Combine(result.OutputPath, "Contents", "Resources", "docSet.dsidx")));

                var search = new DocsetSearchService(new SqliteCliDocsetIndexReader(), new DocsetDiscoveryService(new SqliteCliDocsetIndexReader()));
                IReadOnlyList<DotDocEntry> hits = search.Search("Install", new[] { "Example" }, types: null, limit: 10);
                Assert.True(hits.Count > 0, "Expected scraped docset to be searchable.");
                DotDocEntry entry = hits[0];
                var opener = new DocsetOpenService(search, new TerminalDocHtmlRenderer(), new FakeBrowserLauncher());
                string text = opener.Open(entry, browser: false, raw: false, plain: true);
                Assert.Contains("INSTALL", text, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Environment.SetEnvironmentVariable(DocsetSearchPaths.DocsetPathEnvVar, previous);
                Directory.Delete(root, recursive: true);
            }
            }
        }

        [Fact]
        public static void BuilderAllowsExplicitOutputPathWhenImperativeInstallDisabled()
        {
            lock (EnvLock)
            {
            string root = DocsetFixture.TempDir();
            string previous = Environment.GetEnvironmentVariable(ImperativeInstallPolicy.EnvironmentVariable);
            Environment.SetEnvironmentVariable(ImperativeInstallPolicy.EnvironmentVariable, "0");
            try
            {
                var http = SeedSite();
                var builder = new DocsetBuilder(
                    new DocsetCrawler(http, new RobotsTxtParser()),
                    new HtmlLinkRewriter(),
                    new HtmlSymbolExtractor(),
                    new SqliteCliDocsetIndexWriter(),
                    http);
                DocsetBuildResult result = builder.Build(new DocsetBuildRequest
                {
                    Url = new Uri("https://docs.example.com/guide/"),
                    Name = "Example",
                    OutputDirectory = root,
                    DelayMs = 0,
                    Concurrency = 1,
                    IgnoreRobotsTxt = true,
                    MaxPages = 5,
                });
                Assert.True(Directory.Exists(result.OutputPath));
            }
            finally
            {
                Environment.SetEnvironmentVariable(ImperativeInstallPolicy.EnvironmentVariable, previous);
                Directory.Delete(root, recursive: true);
            }
            }
        }

        private static FakeDocsetHttpClient SeedSite()
        {
            var http = new FakeDocsetHttpClient();
            http.MapText("https://docs.example.com/robots.txt", "User-agent: *\nDisallow:\n");
            http.MapHtml("https://docs.example.com/guide/", """
                <html><head><title>Guide</title></head>
                <body>
                  <h1>Guide</h1>
                  <a href="install.html">Install</a>
                  <a href="/blog/news.html">Blog</a>
                  <a href="https://evil.example/phish">Offsite</a>
                </body></html>
                """);
            http.MapHtml("https://docs.example.com/guide/index.html", """
                <html><head><title>Guide</title></head>
                <body>
                  <h1>Guide</h1>
                  <a href="install.html">Install</a>
                </body></html>
                """);
            http.MapHtml("https://docs.example.com/guide/install.html", """
                <html><head><title>Install</title></head>
                <body>
                  <h1 id="install">Install</h1>
                  <h2 id="nixos">NixOS</h2>
                  <a href="./">Home</a>
                  <p>Install the package.</p>
                </body></html>
                """);
            http.MapHtml("https://docs.example.com/blog/news.html", "<html><body><h1>News</h1></body></html>");
            return http;
        }

        private static DocsetBuildRequest Request(int maxDepth, int maxPages, string[] include = null, string[] exclude = null)
        {
            return new DocsetBuildRequest
            {
                Url = new Uri("https://docs.example.com/guide/"),
                Name = "Example",
                OutputDirectory = Path.GetTempPath(),
                MaxDepth = maxDepth,
                MaxPages = maxPages,
                IncludePatterns = include ?? Array.Empty<string>(),
                ExcludePatterns = exclude ?? Array.Empty<string>(),
                DelayMs = 0,
                Concurrency = 1,
                IgnoreRobotsTxt = true,
            };
        }
    }
}

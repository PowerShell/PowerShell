// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DotShell.Archive.Abstractions;
using DotShell.Archive.Disc;
using DotShell.Archive.Media;
using DotShell.Archive.Models;
using DotShell.Archive.Runtime;
using DotShell.Archive.Web;
using DotShell.Archive.Web.Cdxj;
using DotShell.Archive.Web.Crawl;
using DotShell.Archive.Web.Warc;
using DotShell.Archive.Web.Wayback;
using Xunit;

namespace PSTests.Parallel
{
    public sealed class FakeArchiveHttpClient : IArchiveHttpClient
    {
        public Dictionary<string, ArchiveHttpResponse> Responses { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<Uri> Requests { get; } = new();

        public ArchiveHttpResponse Send(ArchiveHttpRequest request)
        {
            Requests.Add(request.Url);
            string key = request.Url.AbsoluteUri;
            if (Responses.TryGetValue(key, out ArchiveHttpResponse? response)
                || Responses.TryGetValue(request.Url.GetLeftPart(UriPartial.Path), out response))
            {
                return response;
            }

            if (request.Url.AbsolutePath.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase))
            {
                return Html(request.Url, 404, "missing", "text/plain");
            }

            throw new InvalidOperationException("No fake response for " + key);
        }

        public static ArchiveHttpResponse Html(Uri url, int status, string body, string contentType = "text/html; charset=utf-8")
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Content-Type"] = contentType,
            };
            var request = new ArchiveHttpRequest { Url = url };
            return new ArchiveHttpResponse
            {
                Url = url,
                StatusCode = status,
                ReasonPhrase = status == 200 ? "OK" : "Error",
                Headers = headers,
                Body = bytes,
                RawRequest = HttpArchiveClient.BuildRawRequest(request, url),
                RawResponse = HttpArchiveClient.BuildRawResponse(status, status == 200 ? "OK" : "Error", headers, bytes),
            };
        }
    }

    public sealed class FakeArchiveToolRunner : IArchiveToolRunner
    {
        public List<ArchiveToolRequest> Requests { get; } = new();

        public HashSet<string> Available { get; } = new(StringComparer.OrdinalIgnoreCase)
        {
            "yt-dlp", "ffmpeg", "gallery-dl", "streamlink", "cdparanoia", "flac", "lsdvd", "dvdbackup",
        };

        public Func<ArchiveToolRequest, ArchiveToolResult> Handler { get; set; } = request =>
        {
            if (!string.IsNullOrEmpty(request.WorkingDirectory))
            {
                Directory.CreateDirectory(request.WorkingDirectory);
                File.WriteAllText(Path.Combine(request.WorkingDirectory, request.FileName + ".out"), request.FileName);
            }

            return new ArchiveToolResult { ExitCode = 0, StandardOutput = string.Empty, StandardError = string.Empty };
        };

        public ArchiveToolResult Run(ArchiveToolRequest request)
        {
            Requests.Add(request);
            return Handler(request);
        }

        public bool ExistsOnPath(string fileName) => Available.Contains(fileName);
    }

    public sealed class FakeWaybackClient : IWaybackClient
    {
        public WaybackSnapshot Availability { get; set; } = new()
        {
            Url = "https://example.com/",
            Available = true,
            SnapshotUrl = "https://web.archive.org/web/20200101000000/https://example.com/",
            Timestamp = "20200101000000",
            Status = 200,
        };

        public List<WaybackCdxEntry> Cdx { get; } = new()
        {
            new WaybackCdxEntry { Url = "https://example.com/", Timestamp = "20200101000000", MimeType = "text/html", StatusCode = "200", Digest = "ABC" },
        };

        public List<Uri> Saved { get; } = new();

        public WaybackSnapshot GetAvailability(Uri url) => Availability;

        public IReadOnlyList<WaybackCdxEntry> SearchCdx(Uri url, DateTimeOffset? since, DateTimeOffset? until) => Cdx;

        public WaybackSubmitResult SavePageNow(Uri url)
        {
            Saved.Add(url);
            return new WaybackSubmitResult
            {
                Url = url.AbsoluteUri,
                SaveUrl = "https://web.archive.org/save/" + url.AbsoluteUri,
                StatusCode = 200,
                Submitted = true,
            };
        }
    }

    public static class DotShellArchiveTests
    {
        [Fact]
        public static void WarcAndGzipRoundTripThenVerify()
        {
            using TempDir temp = new();
            FakeArchiveHttpClient http = SiteClient();
            var service = CreateWebService(http);

            WebArchiveResult warc = service.Save(Options(temp.Path, WebArchiveFormat.Warc, delayMs: 0));
            Assert.True(File.Exists(warc.WarcPath));
            Assert.True(File.Exists(warc.CdxPath));
            WebArchiveVerifyResult warcVerify = service.Verify(warc.WarcPath!);
            Assert.True(warcVerify.Passed, string.Join("; ", warcVerify.Errors));

            string gzipDir = Path.Combine(temp.Path, "gz");
            WebArchiveResult gzip = service.Save(Options(gzipDir, WebArchiveFormat.WarcGz, delayMs: 0));
            Assert.EndsWith(".warc.gz", gzip.WarcPath);
            WebArchiveVerifyResult gzipVerify = service.Verify(gzip.WarcPath!);
            Assert.True(gzipVerify.Passed, string.Join("; ", gzipVerify.Errors));
            Assert.True(gzipVerify.RecordsChecked > 0);
        }

        [Fact]
        public static void CorruptDigestIsDetected()
        {
            using TempDir temp = new();
            var service = CreateWebService(SiteClient());
            WebArchiveResult saved = service.Save(Options(temp.Path, WebArchiveFormat.Warc, delayMs: 0));
            string text = File.ReadAllText(saved.WarcPath!);
            string corrupted = text.Replace("WARC-Block-Digest: sha256:", "WARC-Block-Digest: sha256:deadbeef", StringComparison.Ordinal);
            File.WriteAllText(saved.WarcPath!, corrupted);
            WebArchiveVerifyResult verify = service.Verify(saved.WarcPath!);
            Assert.False(verify.Passed);
            Assert.Contains(verify.Errors, e => e.Contains("Digest", StringComparison.OrdinalIgnoreCase) || e.Contains("digest", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public static void CdxjSupportsRandomAccessExport()
        {
            using TempDir temp = new();
            var service = CreateWebService(SiteClient());
            WebArchiveResult saved = service.Save(Options(temp.Path, WebArchiveFormat.WarcGz, delayMs: 0));
            IReadOnlyList<CdxjEntry> index = CdxjIndex.Read(saved.CdxPath!);
            Assert.NotEmpty(index);
            Assert.Contains(index, e => e.Url.Contains("example.com", StringComparison.OrdinalIgnoreCase));
            CdxjEntry page = index.First(e => e.Url == "https://example.com/");
            IReadOnlyList<WebArchiveExportItem> exported = service.Export(saved.WarcPath!, page.Url, destination: null, htmlAndMediaOnly: false);
            Assert.Single(exported);
            Assert.Contains("Hello archive", Encoding.UTF8.GetString(exported[0].Payload));
        }

        [Fact]
        public static void DeduplicateWritesRevisitRecords()
        {
            using TempDir temp = new();
            var http = new FakeArchiveHttpClient();
            var page = new Uri("https://example.com/");
            var other = new Uri("https://example.com/copy");
            http.Responses[page.AbsoluteUri] = FakeArchiveHttpClient.Html(page, 200, "<html>same</html>");
            http.Responses[other.AbsoluteUri] = FakeArchiveHttpClient.Html(other, 200, "<html>same</html>");
            var service = CreateWebService(http);
            WebArchiveResult saved = service.Save(new WebArchiveOptions
            {
                Urls = new[] { page, other },
                OutputPath = temp.Path,
                Format = WebArchiveFormat.Warc,
                Deduplicate = true,
                MaxDepth = 0,
                IncludeAssets = false,
                DelayMs = 0,
                IgnoreRobotsTxt = true,
            });
            Assert.True(saved.RevisitCount >= 1);
            WebArchiveInfo info = service.Inspect(saved.WarcPath!);
            Assert.True(info.RecordCountsByType.ContainsKey("revisit"));
        }

        [Fact]
        public static void RobotsTxtParserHonorsDisallowAndAllow()
        {
            var parser = new RobotsTxtParser();
            RobotsTxtRules rules = parser.Parse("User-agent: *\nDisallow: /private\nAllow: /private/public\n", "DotShell.Archive");
            Assert.False(parser.IsAllowed(rules, new Uri("https://example.com/private/secret")));
            Assert.True(parser.IsAllowed(rules, new Uri("https://example.com/private/public/page")));
            Assert.True(parser.IsAllowed(rules, new Uri("https://example.com/index.html")));
        }

        [Fact]
        public static void CrawlerHonorsDepthPagesHostsAndPatterns()
        {
            var http = new FakeArchiveHttpClient();
            var home = new Uri("https://example.com/");
            var about = new Uri("https://example.com/about");
            var deep = new Uri("https://example.com/about/team");
            var other = new Uri("https://other.test/");
            http.Responses[home.AbsoluteUri] = FakeArchiveHttpClient.Html(home, 200, "<a href='/about'>about</a> <a href='https://other.test/'>x</a> <link href='/style.css'>");
            http.Responses[about.AbsoluteUri] = FakeArchiveHttpClient.Html(about, 200, "<a href='/about/team'>team</a>");
            http.Responses[deep.AbsoluteUri] = FakeArchiveHttpClient.Html(deep, 200, "<p>team</p>");
            http.Responses[other.AbsoluteUri] = FakeArchiveHttpClient.Html(other, 200, "<p>other</p>");
            http.Responses["https://example.com/style.css"] = FakeArchiveHttpClient.Html(new Uri("https://example.com/style.css"), 200, "body{}", "text/css");

            var crawler = new WebCrawler(http, new RobotsTxtParser(), new HtmlAssetExtractor());
            var errors = new List<string>();
            IReadOnlyList<CrawledResource> depth0 = crawler.Crawl(new WebArchiveOptions
            {
                Urls = new[] { home },
                OutputPath = ".",
                MaxDepth = 0,
                IncludeAssets = true,
                DelayMs = 0,
                IgnoreRobotsTxt = true,
            }, errors);
            Assert.Contains(depth0, r => r.Url.AbsoluteUri == home.AbsoluteUri);
            Assert.DoesNotContain(depth0, r => r.Url.AbsoluteUri == about.AbsoluteUri);
            Assert.Contains(depth0, r => r.IsAsset);

            IReadOnlyList<CrawledResource> limited = crawler.Crawl(new WebArchiveOptions
            {
                Urls = new[] { home },
                OutputPath = ".",
                MaxDepth = 2,
                MaxPages = 1,
                IncludeAssets = false,
                DelayMs = 0,
                IgnoreRobotsTxt = true,
            }, errors);
            Assert.Equal(1, limited.Count(r => !r.IsAsset));

            IReadOnlyList<CrawledResource> spanned = crawler.Crawl(new WebArchiveOptions
            {
                Urls = new[] { home },
                OutputPath = ".",
                MaxDepth = 1,
                SpanHosts = true,
                AllowedDomains = new[] { "example.com", "other.test" },
                IncludeAssets = false,
                DelayMs = 0,
                IgnoreRobotsTxt = true,
            }, errors);
            Assert.Contains(spanned, r => r.Url.Host == "other.test");
            Assert.Contains(spanned, r => r.Url.AbsoluteUri == about.AbsoluteUri);

            IReadOnlyList<CrawledResource> restricted = crawler.Crawl(new WebArchiveOptions
            {
                Urls = new[] { home },
                OutputPath = ".",
                MaxDepth = 1,
                AllowedDomains = new[] { "example.com" },
                IncludeAssets = false,
                DelayMs = 0,
                IgnoreRobotsTxt = true,
            }, errors);
            Assert.DoesNotContain(restricted, r => r.Url.Host == "other.test");
        }

        [Fact]
        public static void HtmlAssetExtractorAndLinkRewriterWork()
        {
            var extractor = new HtmlAssetExtractor();
            var page = new Uri("https://example.com/docs/index.html");
            string html = "<link href='style.css'><img src='logo.png'><a href='next.html'>n</a>";
            IReadOnlyList<Uri> assets = extractor.ExtractAssets(page, html);
            Assert.Contains(assets, u => u.AbsoluteUri.EndsWith("/docs/style.css", StringComparison.Ordinal));
            Assert.Contains(assets, u => u.AbsoluteUri.EndsWith("/docs/logo.png", StringComparison.Ordinal));
            IReadOnlyList<Uri> links = extractor.ExtractLinks(page, html);
            Assert.Contains(links, u => u.AbsoluteUri.EndsWith("/docs/next.html", StringComparison.Ordinal));

            var rewriter = new HtmlLinkRewriter();
            string rewritten = rewriter.Rewrite(page, html, new Dictionary<string, string>
            {
                ["https://example.com/docs/style.css"] = "style.css",
                ["https://example.com/docs/logo.png"] = "logo.png",
                ["https://example.com/docs/next.html"] = "next.html",
            });
            Assert.Contains("href='style.css'", rewritten);
            Assert.Contains("src='logo.png'", rewritten);
        }

        [Fact]
        public static void WaybackClientParsesAvailabilityCdxAndSave()
        {
            var http = new FakeArchiveHttpClient();
            var url = new Uri("https://example.com/");
            http.Responses["https://archive.org/wayback/available?url=" + Uri.EscapeDataString(url.AbsoluteUri)] =
                FakeArchiveHttpClient.Html(
                    new Uri("https://archive.org/wayback/available?url=" + Uri.EscapeDataString(url.AbsoluteUri)),
                    200,
                    """{"archived_snapshots":{"closest":{"available":true,"url":"https://web.archive.org/web/20200101/https://example.com/","timestamp":"20200101000000","status":"200"}}}""",
                    "application/json");
            http.Responses["https://web.archive.org/cdx/search/cdx?output=json&fl=original,timestamp,mime,statuscode,digest&url=" + Uri.EscapeDataString(url.AbsoluteUri)] =
                FakeArchiveHttpClient.Html(
                    new Uri("https://web.archive.org/cdx/search/cdx?output=json&fl=original,timestamp,mime,statuscode,digest&url=" + Uri.EscapeDataString(url.AbsoluteUri)),
                    200,
                    """[["original","timestamp","mime","statuscode","digest"],["https://example.com/","20200101000000","text/html","200","DIGEST"]]""",
                    "application/json");
            http.Responses["https://web.archive.org/save/" + url.AbsoluteUri] =
                FakeArchiveHttpClient.Html(new Uri("https://web.archive.org/save/" + url.AbsoluteUri), 200, "saved", "text/plain");

            var client = new WaybackClient(http);
            WaybackSnapshot snapshot = client.GetAvailability(url);
            Assert.True(snapshot.Available);
            Assert.Equal("20200101000000", snapshot.Timestamp);
            Assert.Single(client.SearchCdx(url, null, null));
            Assert.True(client.SavePageNow(url).Submitted);

            var fake = new FakeWaybackClient();
            Assert.True(fake.GetAvailability(url).Available);
            Assert.True(fake.SavePageNow(url).Submitted);
        }

        [Fact]
        public static void MediaRouterSelectsStrategiesAndWritesManifest()
        {
            using TempDir temp = new();
            var runner = new FakeArchiveToolRunner();
            runner.Handler = request =>
            {
                Directory.CreateDirectory(temp.Path);
                File.WriteAllText(Path.Combine(temp.Path, "clip.mp4"), "video-bytes");
                return new ArchiveToolResult { ExitCode = 0, StandardOutput = "ok", StandardError = string.Empty };
            };

            var service = new MediaArchiveService(runner);
            MediaArchiveResult video = service.Archive(MediaRequest(temp.Path, "https://example.com/watch?v=1"));
            Assert.Equal("Video", video.Kind);
            Assert.Contains(runner.Requests, r => r.FileName == "yt-dlp" && r.Arguments.Contains("best"));
            Assert.True(File.Exists(video.ManifestPath));
            Assert.True(service.Verify(temp.Path).Passed);

            runner.Requests.Clear();
            service.Archive(MediaRequest(temp.Path, "https://example.com/watch?v=1", audioOnly: true));
            Assert.Contains(runner.Requests, r => r.Arguments.Contains("-x"));

            runner.Requests.Clear();
            service.Archive(MediaRequest(temp.Path, "https://imgur.com/a/abc", gallery: true));
            Assert.Contains(runner.Requests, r => r.FileName == "gallery-dl");

            runner.Requests.Clear();
            service.Archive(MediaRequest(temp.Path, "https://example.com/live", waitForLive: true));
            Assert.Contains(runner.Requests, r => r.FileName is "ffmpeg" or "yt-dlp");

            runner.Requests.Clear();
            service.Archive(MediaRequest(temp.Path, "https://example.com/live", liveFromStart: true, downloadArchive: Path.Combine(temp.Path, "seen.txt"), subtitles: true, quality: "720p"));
            ArchiveToolRequest live = Assert.Single(runner.Requests, r => r.FileName == "yt-dlp");
            Assert.Contains("--live-from-start", live.Arguments);
            Assert.Contains("--download-archive", live.Arguments);
            Assert.Contains("--embed-subs", live.Arguments);
            Assert.Contains("--embed-metadata", live.Arguments);
            Assert.Contains("bestvideo[height<=720]+bestaudio/best[height<=720]", live.Arguments);

            File.WriteAllText(Path.Combine(temp.Path, "clip.mp4"), "tampered");
            Assert.False(service.Verify(temp.Path).Passed);
        }

        [Fact]
        public static void DiscParsersAndRipPlansCoverMakeMkvOpenSourceAndAudioCd()
        {
            const string makemkv = """
                DRV:0,2,999,1,"BD-RE Drive","LIB_TITLE","/dev/sr0"
                TINFO:0,2,0,"Main Feature"
                TINFO:0,9,0,"1:23:45"
                TINFO:0,8,0,"12"
                TINFO:0,10,0,"4.2 GB"
                SINFO:0,0,1,0,"Video"
                SINFO:0,1,1,0,"Audio PCM"
                SINFO:0,2,1,0,"Subtitle English"
                TINFO:1,2,0,"Trailer"
                TINFO:1,9,0,"0:00:30"
                """;
            DiscDriveInfo drive = Assert.Single(MakeMkvOutputParser.ParseDrives(makemkv));
            Assert.Equal("/dev/sr0", drive.DevicePath);
            Assert.Equal("LIB_TITLE", drive.DiscTitle);
            IReadOnlyList<DiscTitleInfo> titles = MakeMkvOutputParser.ParseTitles(makemkv, 120);
            Assert.Single(titles);
            Assert.Equal("Main Feature", titles[0].Name);
            Assert.Equal(12, titles[0].Chapters);

            const string lsdvd = """
                Disc Title: DVD_TITLE
                Title: 01, Length: 01:40:00.000 Chapters: 10, Cells: 10, Audio streams: 02, Subpictures: 01
                Title: 02, Length: 00:00:20.000 Chapters: 01, Cells: 01, Audio streams: 01, Subpictures: 00
                """;
            Assert.Equal("DVD_TITLE", LsdvdParser.ParseDiscTitle(lsdvd));
            Assert.Single(LsdvdParser.ParseTitles(lsdvd, 120));

            const string toc = """
                  1.    15000 [03:20.00]
                  2.    18000 [04:00.00]
                """;
            Assert.Equal(2, CdparanoiaParser.ParseTracks(toc).Count);

            using TempDir temp = new();
            var runner = new FakeArchiveToolRunner();
            runner.Available.Add("makemkvcon");
            runner.Handler = request =>
            {
                Directory.CreateDirectory(request.WorkingDirectory ?? temp.Path);
                string dir = request.WorkingDirectory ?? temp.Path;
                File.WriteAllText(Path.Combine(dir, "title.mkv"), "mkv");
                return new ArchiveToolResult { ExitCode = 0, StandardOutput = makemkv, StandardError = string.Empty };
            };

            var ripper = new DiscRipper(runner, new DiscInspector(runner));
            IReadOnlyList<ArchiveToolRequest> mkvPlan = ripper.BuildPlan(new DiscArchiveRequest
            {
                Kind = DiscKind.Bluray,
                Backend = DiscBackend.MakeMkv,
                DiscIndex = 0,
                Titles = "all",
            }, DiscKind.Bluray, temp.Path);
            Assert.Contains(mkvPlan, r => r.FileName == "makemkvcon" && r.Arguments.Contains("mkv"));

            IReadOnlyList<ArchiveToolRequest> backupPlan = ripper.BuildPlan(new DiscArchiveRequest
            {
                Kind = DiscKind.Bluray,
                Backend = DiscBackend.MakeMkv,
                Backup = true,
            }, DiscKind.Bluray, temp.Path);
            Assert.Contains(backupPlan, r => r.Arguments.Contains("backup") && r.Arguments.Contains("--decrypt"));

            runner.Available.Remove("makemkvcon");
            IReadOnlyList<ArchiveToolRequest> dvdPlan = ripper.BuildPlan(new DiscArchiveRequest
            {
                Kind = DiscKind.Dvd,
                Backend = DiscBackend.OpenSource,
                Drive = "/dev/sr0",
            }, DiscKind.Dvd, temp.Path);
            Assert.Contains(dvdPlan, r => r.FileName == "dvdbackup");

            IReadOnlyList<ArchiveToolRequest> cdPlan = ripper.BuildPlan(new DiscArchiveRequest
            {
                Kind = DiscKind.AudioCd,
                AudioFormat = DiscAudioFormat.Flac,
            }, DiscKind.AudioCd, temp.Path);
            Assert.Contains(cdPlan, r => r.FileName == "cdparanoia");
            Assert.Contains(cdPlan, r => r.FileName == "flac");

            var missing = new DiscRipper(runner, new DiscInspector(runner));
            InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => missing.Rip(new DiscArchiveRequest
            {
                Kind = DiscKind.Bluray,
                Backend = DiscBackend.Auto,
                OutputPath = temp.Path,
            }));
            Assert.Contains("enableMakeMkv", ex.Message);

            runner.Available.Add("makemkvcon");
            DiscArchiveResult ripped = missing.Rip(new DiscArchiveRequest
            {
                Kind = DiscKind.AudioCd,
                OutputPath = temp.Path,
                AudioFormat = DiscAudioFormat.Flac,
            });
            Assert.True(File.Exists(ripped.ManifestPath));
            Assert.True(ArchiveManifestStore.Verify(temp.Path).Passed);
        }

        private static WebArchiveService CreateWebService(IArchiveHttpClient http) =>
            new(http, new RobotsTxtParser(), new HtmlAssetExtractor(), new HtmlLinkRewriter());

        private static FakeArchiveHttpClient SiteClient()
        {
            var http = new FakeArchiveHttpClient();
            var page = new Uri("https://example.com/");
            http.Responses[page.AbsoluteUri] = FakeArchiveHttpClient.Html(page, 200, "<html><head><link href='/style.css'></head><body>Hello archive</body></html>");
            var css = new Uri("https://example.com/style.css");
            http.Responses[css.AbsoluteUri] = FakeArchiveHttpClient.Html(css, 200, "body{color:black}", "text/css");
            return http;
        }

        private static WebArchiveOptions Options(string path, WebArchiveFormat format, int delayMs) => new()
        {
            Urls = new[] { new Uri("https://example.com/") },
            OutputPath = path,
            Format = format,
            Deduplicate = true,
            MaxDepth = 0,
            IncludeAssets = true,
            DelayMs = delayMs,
            IgnoreRobotsTxt = true,
        };

        private static MediaArchiveRequest MediaRequest(
            string path,
            string url,
            bool audioOnly = false,
            bool gallery = false,
            bool waitForLive = false,
            bool liveFromStart = false,
            string? downloadArchive = null,
            bool subtitles = false,
            string quality = "best") => new()
        {
            Urls = new[] { new Uri(url) },
            OutputPath = path,
            AudioOnly = audioOnly,
            Gallery = gallery,
            WaitForLive = waitForLive,
            LiveFromStart = liveFromStart,
            DownloadArchiveFile = downloadArchive,
            Subtitles = subtitles,
            Quality = quality,
            EmbedMetadata = true,
        };

        private sealed class TempDir : IDisposable
        {
            public TempDir()
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dotshell-archive-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path);
            }

            public string Path { get; }

            public void Dispose()
            {
                try
                {
                    Directory.Delete(Path, recursive: true);
                }
                catch (IOException)
                {
                }
            }
        }
    }
}

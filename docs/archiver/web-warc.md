# Web archiving and WARC

`Save-DotWebArchive` crawls one or more seed URLs and writes ISO 28500 WARC 1.1 records. The default format is per-record gzip (`.warc.gz`), so each record is an independent gzip member and CDXJ byte offsets support random access.

```powershell
Save-DotWebArchive -Url https://example.com/ -OutputPath ./site -Format WarcGz
Get-DotWebArchive ./site
Search-DotWebArchive ./site -MimeType text/html
Export-DotWebArchive ./site -Url https://example.com/ -Destination ./extracted
Test-DotWebArchive ./site
```

## Crawl controls

| Parameter | Default | Meaning |
| --- | --- | --- |
| `-MaxDepth` | `2` | Link depth. `0` archives the seed page and its assets |
| `-MaxPages` | `500` | Maximum HTML pages |
| `-MaxBytes` | unset | Stop after this many payload bytes |
| `-IncludePattern` / `-ExcludePattern` | unset | Regular expressions matched against absolute URLs |
| `-SpanHosts` | off | Follow off-site links |
| `-AllowedDomains` | empty | Restrict crawling to these hosts |
| `-IncludeAssets` | `$true` | Fetch CSS, JavaScript, and images referenced by HTML |
| `-Concurrency` | `4` | Reserved worker count for future parallel fetches |
| `-DelayMs` | `100` | Polite delay between requests |
| `-IgnoreRobotsTxt` | off | Skip `robots.txt` checks |
| `-Deduplicate` | `$true` | Emit `revisit` records for repeated payload digests |
| `-Format` | `WarcGz` | `WarcGz`, `Warc`, `Mirror`, or `Both` |

`-WhatIf` shows the crawl target and writes nothing.

## WARC records

The writer emits `warcinfo`, `request`, `response`, `metadata`, `resource`, and `revisit` records. Standard headers include `WARC-Type`, `WARC-Target-URI`, `WARC-Date`, `WARC-Record-ID`, `WARC-Payload-Digest`, `WARC-Block-Digest`, `Content-Type`, and `Content-Length`. Digests use `sha256:` plus a lowercase hex SHA-256.

Each archive also gets a SURT-sorted `.cdxj` sidecar compatible with Internet Archive, `pywb`, and ReplayWeb.page:

```text
com,example)/ 20260101120000 {"url":"https://example.com/","mime":"text/html","status":"200","digest":"sha256:...","length":"...","offset":"...","filename":"archive.warc.gz"}
```

## Wayback Machine

```powershell
Get-DotWaybackSnapshot -Url https://example.com/
Get-DotWaybackSnapshot -Url https://example.com/ -Cdx
Submit-DotWaybackUrl -Url https://example.com/ -WhatIf
```

Availability uses `https://archive.org/wayback/available`. CDX search uses `https://web.archive.org/cdx/search/cdx`. Save Page Now posts to `https://web.archive.org/save/<url>`.

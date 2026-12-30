# Built-in archiver

`DotShell.Archive` is the built-in web, media, livestream, and optical-disc archiver for Dot Shell. It ships with `dotsh` and needs no extra module install.

The suite is aimed at personal preservation and digital-archive workflows:

- Websites become ISO 28500 WARC 1.1 files, CDXJ indexes, and optional offline HTML mirrors
- Video, audio, galleries, and livestreams are saved through bundled `yt-dlp`, `ffmpeg`, `gallery-dl`, and `streamlink`
- Personal Blu-ray, DVD, and audio CD libraries can be ripped with open-source tools, plus opt-in MakeMKV

Archives default to `$DOTSHELL_ARCHIVE_DIR` or `$XDG_DATA_HOME/dotshell/archives`.

## Cmdlets

| Cmdlet | Aliases | Purpose |
| --- | --- | --- |
| `Save-DotWebArchive` | `warc`, `archive-site` | Crawl and write WARC / mirror output |
| `Get-DotWebArchive` | `ls-warc` | Summarize a WARC file or archive directory |
| `Search-DotWebArchive` | | Query CDXJ or WARC records |
| `Export-DotWebArchive` | | Extract payloads by URL or content type |
| `Test-DotWebArchive` | | Verify gzip members, headers, and SHA-256 digests |
| `Get-DotWaybackSnapshot` | | Query Wayback availability or CDX |
| `Submit-DotWaybackUrl` | | Submit a URL to Save Page Now |
| `Save-DotMediaArchive` | `archive-media`, `archive-video`, `archive-audio`, `archive-gallery`, `archive-stream` | Archive media and livestreams |
| `Get-DotMediaArchive` | | List `archive-manifest.json` files |
| `Test-DotMediaArchive` | | Verify manifest SHA-256 hashes |
| `Get-DotDiscDrive` | `ls-disc` | List optical drives |
| `Get-DotDiscTitle` | | Inspect titles or CD tracks |
| `Save-DotDiscArchive` | `rip-disc`, `rip-dvd`, `rip-bluray`, `rip-cd` | Rip a personal disc library |

## Next steps

- [Web archiving and WARC](web-warc.md)
- [Media and livestreams](media-and-livestreams.md)
- [Optical disc ripping](disc-ripping.md)
- [NixOS archive jobs](nixos-jobs.md)

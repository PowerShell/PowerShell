# Media and livestreams

`Save-DotMediaArchive` archives video, audio, image galleries, and livestreams through the Nix-bundled tools on `dotsh`'s `PATH`.

```powershell
Save-DotMediaArchive -Url https://example.com/watch?v=demo -OutputPath ./media
Save-DotMediaArchive -Url https://example.com/watch?v=demo -AudioOnly -Quality audio-flac
Save-DotMediaArchive -Url https://imgur.com/a/example -Gallery
Save-DotMediaArchive -Url https://example.com/live -WaitForLive -Container mkv
Get-DotMediaArchive ./media
Test-DotMediaArchive ./media
```

## Kind selection

`-Kind Auto` chooses:

1. `Gallery` when `-Gallery` is set or the URL matches a known gallery host or path
2. `Livestream` when `-WaitForLive` or `-LiveFromStart` is set
3. `Audio` when `-AudioOnly` is set or `-Quality` starts with `audio-`
4. `Video` otherwise, using `yt-dlp`

## Preservation defaults

- `-EmbedMetadata` defaults to `$true` and writes metadata, chapters, thumbnails, and `.info.json` sidecars
- `-Subtitles` downloads and embeds subtitles
- `-DownloadArchiveFile` is a deduplication ledger so repeated runs skip items already archived
- Livestreams can start with `yt-dlp --live-from-start` or `streamlink` remuxed through `ffmpeg` into `.mkv` or `.ts` so an interrupted recording stays playable
- Every run writes `archive-manifest.json` with the source URL, timestamp, tool name, and SHA-256 of each file

`Test-DotMediaArchive` re-reads that manifest and checks that every listed file still exists and matches its hash. Disc rips write the same manifest format, so the same test cmdlet verifies them.

`-WhatIf` reports the URLs and does not invoke download tools.

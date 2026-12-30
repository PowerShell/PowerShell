# NixOS archive jobs

`programs.dotshell.archive` controls the built-in suite on NixOS and Home Manager.

| Option | Default | Meaning |
| --- | --- | --- |
| `enable` | `true` when Dot Shell is enabled | Keep `DotShell.Archive` available |
| `enableMediaTools` | `true` | Bundle `yt-dlp`, `ffmpeg`, `gallery-dl`, and `streamlink` |
| `enableDiscTools` | `true` | Bundle `cdparanoia`, `flac`, `lsdvd`, and `dvdbackup` |
| `enableMakeMkv` | `false` | Opt-in unfree MakeMKV and, on NixOS, load `sg` |
| `storagePath` | empty | Sets `DOTSHELL_ARCHIVE_DIR`; empty uses `$XDG_DATA_HOME/dotshell/archives` |
| `jobs.<name>` | `{ }` | Recurring web or media jobs (NixOS module) |

## Example

```nix
programs.dotshell = {
  enable = true;
  archive = {
    enable = true;
    enableMakeMkv = false;
    jobs.homepage = {
      type = "web";
      url = "https://example.com/";
      schedule = "daily";
      extraArgs = [ "-MaxDepth 1" "-IgnoreRobotsTxt" ];
    };
    jobs.lecture = {
      type = "media";
      url = "https://example.com/watch?v=demo";
      kind = "Video";
      schedule = "weekly";
    };
  };
};
```

Each job becomes `systemd.services.dotshell-archive-<name>` plus a matching timer. The service runs `dotsh -NoProfile -Command` with `Save-DotWebArchive` or `Save-DotMediaArchive`.

The flake package wraps `dotsh` so the open-source archive tools are on its `PATH` even outside a NixOS session.

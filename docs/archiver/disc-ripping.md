# Optical disc ripping

`Save-DotDiscArchive` rips a personal Blu-ray, DVD, or audio CD library. Open-source tools ship by default. MakeMKV is opt-in because `pkgs.makemkv` is unfree.

```powershell
Get-DotDiscDrive
Get-DotDiscTitle -Drive /dev/sr0 -MinLengthSeconds 120
Save-DotDiscArchive -Drive /dev/sr0 -Kind Dvd -OutputPath ./discs/family-dvd
Save-DotDiscArchive -Kind AudioCd -AudioFormat flac
Test-DotMediaArchive ./discs/family-dvd
```

## Backends

| Backend | When it is used | Tools |
| --- | --- | --- |
| `MakeMkv` | `makemkvcon` is on `PATH`, or `-Backend MakeMkv` | `makemkvcon -r` for inspect, MKV remux, and `backup --decrypt` |
| `OpenSource` | DVD without MakeMKV, or `-Backend OpenSource` | `lsdvd`, `dvdbackup`, `ffmpeg` |
| Audio CD | `-Kind AudioCd` | `cdparanoia` plus `flac` or `ffmpeg` |

If Blu-ray ripping is requested and `makemkvcon` is missing, the cmdlet fails with:

```text
Blu-ray ripping requires makemkvcon. Enable it with programs.dotshell.archive.enableMakeMkv = true;
```

## NixOS MakeMKV

```nix
programs.dotshell.archive.enableMakeMkv = true;
nixpkgs.config.allowUnfree = true;
```

When `enableMakeMkv` is true, the NixOS module adds `pkgs.makemkv` to the Dot Shell tool path and sets `boot.kernelModules = [ "sg" ];` so optical drives are available.

`-Backup` writes a full disc backup. `-Titles all` remuxes every title that meets `-MinLengthSeconds` (default `120`, which skips short menus and trailers). Ripped `.mkv`, `.flac`, and backup files are hashed into `archive-manifest.json`.

`-WhatIf` names the drive and does not start a rip.

{ lib
, yt-dlp
, ffmpeg-headless
, gallery-dl
, streamlink
, cdparanoia
, flac
, lsdvd
, dvdbackup
}:

let
  mediaTools = [
    yt-dlp
    ffmpeg-headless
    gallery-dl
    streamlink
  ];

  discTools = [
    cdparanoia
    flac
    lsdvd
    dvdbackup
    ffmpeg-headless
  ];
in
{
  inherit mediaTools discTools;

  mkArchiveTools =
    { enableMediaTools ? true
    , enableDiscTools ? true
    , extraTools ? [ ]
    }:
    lib.unique (
      lib.optionals enableMediaTools mediaTools
      ++ lib.optionals enableDiscTools discTools
      ++ extraTools
    );
}

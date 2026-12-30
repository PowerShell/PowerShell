{ lib }:

pkgs:

{
  mkDotDocset =
    { name
    , src ? null
    , url ? null
    , hash ? null
    , sha256 ? null
    , version ? "1.0.0"
    , meta ? { }
    }:
    let
      fetched =
        if url != null then
          pkgs.fetchurl {
            inherit url;
            hash = if hash != null then hash else sha256;
          }
        else
          src;
    in
    pkgs.stdenvNoCC.mkDerivation {
      pname = "dotshell-docset-${lib.strings.sanitizeDerivationName name}";
      inherit version;
      src = fetched;
      nativeBuildInputs = [ pkgs.unzip pkgs.gzip pkgs.gnutar ];
      dontBuild = true;
      unpackPhase = ''
        runHook preUnpack
        srcPath="$src"
        if [ -d "$srcPath" ]; then
          mkdir -p source
          cp -R "$srcPath"/. source/
        else
          mkdir -p source
          case "$srcPath" in
            *.zip) unzip -q "$srcPath" -d source ;;
            *.tgz|*.tar.gz) tar -xzf "$srcPath" -C source ;;
            *)
              mkdir -p "source/${name}.docset"
              cp -R "$srcPath" "source/${name}.docset/" || cp "$srcPath" source/
              ;;
          esac
        fi
        runHook postUnpack
      '';
      installPhase = ''
        runHook preInstall
        dest="$out/share/dotshell/docsets"
        mkdir -p "$dest"
        bundle="$(find source -type d -name '*.docset' | head -n1)"
        if [ -z "$bundle" ] && [ -f source/Contents/Info.plist ]; then
          bundle="source"
        fi
        if [ -z "$bundle" ]; then
          echo "mkDotDocset: no .docset bundle found in ${name}" >&2
          exit 1
        fi
        cp -R "$bundle" "$dest/${name}.docset"
        runHook postInstall
      '';
      meta = {
        description = "Dash/Zeal docset ${name} for Dot Shell";
        platforms = lib.platforms.linux;
      } // meta;
    };
}

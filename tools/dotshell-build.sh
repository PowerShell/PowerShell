#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1
configuration=${DOTSHELL_CONFIGURATION:-Debug}
output=${DOTSHELL_BUILD_OUTPUT:-"$PWD/src/powershell-unix/bin/dotshell-publish"}
case "$(uname -m)" in
  x86_64) rid=linux-x64 ;;
  aarch64) rid=linux-arm64 ;;
  *) echo "Unsupported architecture" >&2; exit 1 ;;
esac
dotnet restore src/powershell-unix/powershell-unix.csproj --runtime "$rid" -p:SelfContained=false -p:ReleaseTag=7.7.1
dotnet restore src/ResGen/ResGen.csproj
dotnet restore src/TypeCatalogGen/TypeCatalogGen.csproj
dotnet restore src/Modules/PSGalleryModules.csproj
bash tools/dotshell-prepare.sh
dotnet publish src/powershell-unix/powershell-unix.csproj -c "$configuration" -r "$rid" \
  --no-restore -p:SelfContained=false -p:ReleaseTag=7.7.1 -p:ErrorOnDuplicatePublishOutputFiles=false -o "$output"
cache=${NUGET_PACKAGES:-"$HOME/.nuget/packages"}
for spec in 'PSReadLine:psreadline/2.4.5' 'Microsoft.PowerShell.Archive:microsoft.powershell.archive/1.2.7' 'Microsoft.PowerShell.ThreadJob:microsoft.powershell.threadjob/2.2.0'; do
  module=${spec%%:*}
  source=${spec#*:}
  mkdir -p "$output/Modules/$module"
  cp -R "$cache/$source/." "$output/Modules/$module/"
done
if [[ -n ${DOTSHELL_NATIVE_LIBRARY:-} ]]; then
  cp --remove-destination "$DOTSHELL_NATIVE_LIBRARY" "$output/libpsl-native.so"
fi
if [[ -n ${DOTSHELL_DYNAMIC_LINKER:-} ]]; then
  patchelf --set-interpreter "$DOTSHELL_DYNAMIC_LINKER" "$output/dotsh"
fi
echo "Built $output/dotsh"

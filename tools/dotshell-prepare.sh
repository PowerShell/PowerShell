#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
sdk_dir=$(dotnet --list-sdks | tail -n 1 | sed -n 's/.*\[\(.*\)\].*/\1/p')
dotnet_dir=$(dirname "$sdk_dir")
ref_dir=$(find "$dotnet_dir/packs/Microsoft.NETCore.App.Ref" -mindepth 1 -maxdepth 1 -type d | sort -V | tail -n 1)/ref/net11.0
test -d "$ref_dir"
mkdir -p src/TypeCatalogGen/obj/dotshell src/System.Management.Automation/obj/DotShell
printf '%s;' "$ref_dir"/*.dll > src/TypeCatalogGen/obj/dotshell/refs.txt
(cd src/ResGen && dotnet run --configuration Release --no-restore --no-launch-profile > /dev/null)
dotnet run --project src/TypeCatalogGen/TypeCatalogGen.csproj --configuration Release --no-restore --no-launch-profile -- \
  "$PWD/src/System.Management.Automation/obj/DotShell/CorePsTypeCatalog.cs" \
  "$PWD/src/TypeCatalogGen/obj/dotshell/refs.txt"

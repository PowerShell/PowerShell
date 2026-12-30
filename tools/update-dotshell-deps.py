#!/usr/bin/env python3
"""Generate Nix hashes from a NuGet cache restored from the PowerShell feed."""
import base64
import hashlib
import json
import sys
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

base = "https://pkgs.dev.azure.com/powershell/2972bb5c-f20c-4a60-8bd9-00ffe9987edc/_packaging/e59e749b-417c-4664-9322-c190bb60de7f/nuget/v3/flat2"
deps = []
for package in sorted(Path(sys.argv[1]).glob("*/*/*.nupkg")):
    with zipfile.ZipFile(package) as archive:
        root = ET.fromstring(archive.read(next(n for n in archive.namelist() if n.endswith(".nuspec"))))
    ns = {"n": root.tag.split("}")[0][1:]} if "}" in root.tag else {}
    meta = root.find("n:metadata", ns) if ns else root.find("metadata")
    prefix = "n:" if ns else ""
    name = meta.find(prefix + "id", ns).text
    version = meta.find(prefix + "version", ns).text
    digest = base64.b64encode(hashlib.sha256(package.read_bytes()).digest()).decode()
    deps.append({"pname": name, "version": version, "hash": "sha256-" + digest,
                 "url": f"{base}/{name.lower()}/{version.lower()}/{name.lower()}.{version.lower()}.nupkg"})
Path(sys.argv[2]).write_text(json.dumps(deps, indent=2) + "\n")

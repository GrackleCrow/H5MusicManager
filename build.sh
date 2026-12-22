#!/usr/bin/env bash
# Builds Heat5MusicManager.exe (.NET Framework 4.x Windows Forms: runs on Windows as it is, on Linux with Mono) into this folder
set -euo pipefail
HERE="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
OUT="${1:-$HERE}"
mkdir -p "$OUT"
# Compile against the .NET Framework 4.5 reference assemblies, not Mono's own mscorlib: Mono's has newer APIs
# (e.g. string.TrimStart() with no arguments) that .NET Framework on Windows lacks -> "Method not found" at run time.
API=/usr/lib/mono/4.5-api
[ -f "$API/mscorlib.dll" ] || { echo "missing $API (Mono's reference assemblies)"; exit 1; }
csc -noconfig -nostdlib -nologo -optimize -target:winexe -platform:anycpu -out:"$OUT/Heat5MusicManager.exe" \
  -r:"$API/mscorlib.dll" -r:"$API/System.dll" -r:"$API/System.Core.dll" -r:"$API/System.Drawing.dll" \
  -r:"$API/System.Windows.Forms.dll" -r:"$API/System.Web.Extensions.dll" "$HERE/MusicManager.cs"
echo "built $OUT/Heat5MusicManager.exe"

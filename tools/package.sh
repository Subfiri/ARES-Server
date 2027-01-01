#!/usr/bin/env bash
# Builds the ARES-Server release package for one runtime into <output dir>:
#   linux-x64: ARES-Server-<version>-linux-x64.tar.gz
#   win-x64:   ARES-Server-<version>-win-x64.zip
# It holds ARES-Host with the content files, ARES-Raid and ARES-GameDataExtract, each with its own .NET, and nothing of an
# operator's: unpacked over an older version, it leaves their settings and data alone.
# Releases build linux-x64 on Linux and win-x64 on Windows, in Git Bash; the script needs bash, GNU coreutils, find, git
# and tar, and the zip itself comes from the release tool.
# Usage: tools/package.sh <version> <runtime> <output dir>
set -euo pipefail

if [[ $# -ne 3 ]]; then
    echo "usage: $0 <version> <runtime> <output dir>" >&2
    exit 2
fi

version=$1
rid=$2
out=$(realpath -m "$3")
root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
name=ARES-Server
stage=$out/stage/$rid
app=$stage/$name

if [[ $rid != linux-x64 && $rid != win-x64 ]]; then
    echo "unsupported runtime: $rid" >&2
    exit 2
fi

rm -rf "$stage"
mkdir -p "$app"
# dotnet takes the SDK of the global.json in or above the current folder, not of the project's.
cd "$root"

# Not as single files: Host compiles plugins against the DLLs of Host and Raid (docs/plugins.md).
for project in Host/src/Ares.Host Raid/src/Ares.Raid GameDataExtract/src/Ares.GameDataExtract; do
    dotnet publish "$root/$project" -c Release -r "$rid" --self-contained \
        -p:PublishDocumentationFile=false -p:PublishReferencesDocumentationFiles=false \
        -p:IsTransformWebConfigDisabled=true \
        -p:AresVersion="$version" -o "$app/ARES-${project##*/Ares.}"
done

page=https://github.com/NobodyByName/ARES-Server/blob/$(git -C "$root" rev-parse HEAD)
cat > "$app/README.txt" <<EOF
ARES-Server $version

How to set it up, step by step:  $page/README.md#run-a-server
How to update:                   $page/README.md#update

ARES-GameDataExtract  reads the game data from your game
ARES-Host             the server, which starts ARES-Raid by itself; its settings are ares-host.conf, a copy of
                      ares-host.conf.dist that you make
ARES-Raid             runs the raids

Yours, and not touched by an update, all in ARES-Host: ares-host.conf, operator-token, gamedata, my-changes, plugins
and your logs.

ARES is free software under GPL-3.0-or-later (LICENSE in each folder). Its source is at the address above.
What it contains of others is listed in THIRD-PARTY-NOTICES.txt and dotnet-licenses in each folder. On Windows,
coreclr.dll and Microsoft.DiaSymReader.Native.amd64.dll are under the .NET Library License:
https://dotnet.microsoft.com/dotnet_library_license.htm
EOF

# Same timestamps, permissions and file order on every build of a commit, so the archives are reproducible.
stamp=${SOURCE_DATE_EPOCH:-$(git -C "$root" log -1 --format=%ct)}
find "$app" -exec touch -h -d "@$stamp" {} +

if [[ $rid == win-* ]]; then
    dotnet build "$root/tools/Ares.Server.Release" -c Release -o "$out/release-tool" -v q -nologo
    dotnet "$out/release-tool/Ares.Server.Release.dll" zip "$stage" "$name" "$out/$name-$version-$rid.zip" "$stamp"
else
    tar --sort=name --mtime="@$stamp" --owner=0 --group=0 --numeric-owner --mode=u=rwX,go=rX -C "$stage" -cf - "$name" \
        | gzip -n -9 > "$out/$name-$version-$rid.tar.gz"
fi

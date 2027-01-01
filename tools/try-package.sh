#!/usr/bin/env bash
# Unpacks a package of this commit made by tools/package.sh into an empty folder and checks what can be checked without a
# database and game data: the programs run without an installed .NET and know their version and commit, Host says what to do
# when it has no settings yet, and the package holds the content files but nothing an operator has of their own.
# Starts no server. Linux packages need Linux, Windows packages Git Bash on Windows.
# Usage: tools/try-package.sh <archive> <version>
set -euo pipefail

if [[ $# -ne 2 ]]; then
    echo "usage: $0 <archive> <version>" >&2
    exit 2
fi

archive=$(realpath "$1")
version=$2
root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"

fail() {
    echo "$*" >&2
    exit 1
}

# Windows programs need SYSTEMROOT; nothing else of this shell gets through, such as the place of an installed .NET.
run() {
    env -i ${SYSTEMROOT:+SYSTEMROOT="$SYSTEMROOT"} "$@"
}

case $archive in
    *.zip) unzip -q "$archive" ;;
    *) tar -xzf "$archive" ;;
esac
[[ $(ls) == ARES-Server ]] || fail "the package must hold the folder ARES-Server only"

commit=$(git -C "$root" log -1 --abbrev=9 --format='%h of %cs')
for program in ARES-Host ARES-Raid ARES-GameDataExtract; do
    path=ARES-Server/$program/$program
    [[ $archive != *.zip ]] || path+=.exe
    shown=$(run "$path" --version)
    echo "$shown"
    [[ $shown == "$program $version (commit $commit, "* ]] || fail "$program should be $version of commit $commit"
    run "$path" --help > help.txt || fail "$program --help fails"
    grep -q "$program" help.txt || fail "$program --help does not show its usage"
    for file in LICENSE THIRD-PARTY-NOTICES.txt dotnet-licenses/Microsoft.NETCore.App; do
        [[ -e ARES-Server/$program/$file ]] || fail "$program has no $file"
    done
done

host=ARES-Server/ARES-Host/ARES-Host
[[ $archive != *.zip ]] || host+=.exe
code=0
run "$host" > host.txt 2>&1 || code=$?
[[ $code -eq 2 ]] && grep -q "Copy .*ares-host.conf.dist" host.txt || fail "without settings, Host must say how to make them (exit code $code)"

diff -r "$root/content" ARES-Server/ARES-Host/content || fail "the content files differ from this commit's"
own=$(find ARES-Server \( -name ares-host.conf -o -name '*.run' -o -name operator-token -o -name identity-key -o -name 'archive-keys*' \
    -o -name my-changes -o -name plugins -o -name gamedata -o -name '*.log' \) -print)
[[ -z $own ]] || fail "the package would overwrite what belongs to the operator: $own"
echo "$(basename "$archive"): OK"

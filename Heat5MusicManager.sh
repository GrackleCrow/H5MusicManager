#!/usr/bin/env bash
# Heat 5 Music Manager on Linux / Steam Deck: needs Mono (Arch: pacman -S mono, Debian/Ubuntu: apt install mono-complete,
# Fedora: dnf install mono-complete).
here="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
command -v mono >/dev/null || { echo "Mono is not installed - see README.md"; exit 1; }
exec mono "$here/Heat5MusicManager.exe" "$@"

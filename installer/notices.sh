#!/bin/bash
# Writes the licences of the works inside the macOS app. Argument: the runtime, such as osx-arm64.
cd "$(dirname "$0")/.."
packages=${NUGET_PACKAGES:-$HOME/.nuget/packages}
part() { printf '\n----------------------------------------\n%s\n\n' "$1"; cat "$2"; }
for file in licenses/{Avalonia,MicroCom,Tmds.DBus,Selawik}.txt; do part "$(basename "$file" .txt)" "$file"; done
for pack in "microsoft.netcore.app.runtime.$1" skiasharp harfbuzzsharp skiasharp.nativeassets.macos harfbuzzsharp.nativeassets.macos; do
    folder=$(ls -td "$packages/$pack"/*/ | head -1)
    found=
    for file in "$folder"*; do
        case $(basename "$file" | tr a-z A-Z) in LICENSE*|THIRD-PARTY-NOTICES*) part "$pack, $(basename "$file")" "$file"; found=1;; esac
    done
    [ "$found" ] || { echo "No licence found for $pack" >&2; exit 1; }
done

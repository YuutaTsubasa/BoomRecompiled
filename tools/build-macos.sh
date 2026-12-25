#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ $(uname -s) != Darwin || $(uname -m) != arm64 ]]; then
    echo "Use an Apple Silicon Mac with an arm64 shell." >&2
    exit 1
fi
case ${1:-test} in
    test|present|install) ;;
    *) echo "Usage: $0 [test|present|install]" >&2; exit 2 ;;
esac

prefix=/opt/homebrew
out=__work__/macos
mkdir -p "$out"
flags=(-std=c11 -O2 -Wall -Wextra -Werror -I"$prefix/include" -L"$prefix/lib"
       -lMoltenVK -lglslang -lSPIRV -lglslang-default-resource-limits)
ctr=libboom_vulkan.dylib
gx2=libboom_gx2.dylib
clang -dynamiclib src/Boom.Vulkan/runtime.c "${flags[@]}" -o "$out/$ctr"
clang -dynamiclib -DGX2 src/Boom.Vulkan/runtime.c "${flags[@]}" -o "$out/$gx2"

case ${1:-test} in
    test)
        for backend in ctr gx2; do
            clang "tests/vulkan/$backend-smoke.c" "${flags[@]}" -o "$out/$backend-smoke"
            "$out/$backend-smoke"
        done
        ;;
    present)
        for backend in Ctr Wiiu; do
            bin="$out/$backend"
            dotnet build tests/vulkan/Presentation.csproj -c Release -m:1 -p:Backend="$backend" -o "$bin"
            cp "$out/$ctr" "$out/$gx2" "$bin/"
            "$bin/Presentation"
        done
        ;;
    install)
        installed=0
        for game in rol sc fi; do
            bin="__work__/$game/gen/bin/Release/net11.0"
            case $game in
                rol) app=RiseOfLyric; module=$gx2 ;;
                sc) app=ShatteredCrystal; module=$ctr ;;
                fi) app=FireAndIce; module=$ctr ;;
            esac
            [[ -x "$bin/$app" ]] || continue
            cp "$out/$module" "$bin/"
            echo "Installed $module for $app"
            installed=1
        done
        if [[ $installed == 0 ]]; then
            echo "Build a game locally first with scripts/build-game.ps1." >&2
            exit 1
        fi
        ;;
esac

#!/usr/bin/env bash
set -euo pipefail
export PATH="/usr/bin:$PATH"
cd "$(dirname "$0")/../.."
cache="$(cd ../.. && pwd)/__work__/bink"
source_dir="$cache/mobipeg"
platform=$(uname -s)
if [[ "$platform" == Linux ]]; then
    case "$(gcc -dumpmachine)" in
        x86_64-linux-gnu) rid=linux-x64 ;;
        aarch64-linux-gnu) rid=linux-arm64 ;;
        *) echo "Expected a native glibc x64 or arm64 compiler." >&2; exit 1 ;;
    esac
    revision=9be301440827cbb297bc99a5cebdfa1011df648a
    if [[ ! -d "$source_dir" ]]; then
        git init -q "$source_dir"
        git -C "$source_dir" remote add origin https://github.com/quatric/mobipeg.git
    fi
    if ! git -C "$source_dir" rev-parse --verify HEAD >/dev/null 2>&1; then
        git -C "$source_dir" fetch --depth 1 origin "$revision"
        git -C "$source_dir" checkout --quiet --detach "$revision"
    fi
    if [[ "$(git -C "$source_dir" rev-parse HEAD)" != "$revision" ]]; then
        echo "Expected mobipeg revision $revision at $source_dir" >&2; exit 1
    fi
    build_dir="$cache/mobipeg-build-$rid"
    release_dir="$cache/tools/$rid"
    helper=boom-bink-video
    temporary=boom-bink-video.tmp
    compiler_flags=()
    libraries=(-pthread -latomic -lm)
elif [[ "$platform" == MSYS* || "$platform" == MINGW* ]]; then
    export MSYSTEM=MINGW64
    export PATH="$cache/makestage/usr/bin:/mingw64/bin:/usr/bin:$PATH"
    build_dir="$cache/mobipeg-build"
    release_dir="$cache/tools/release"
    helper=boom-bink-video.exe
    temporary=boom-bink-video.tmp.exe
    compiler_flags=(-municode -static)
    libraries=(-lole32 -luser32 -lbcrypt -latomic -lm)
else
    echo "This helper builds on native Linux or MSYS2 MinGW64." >&2; exit 1
fi
entry="$PWD/tools/bink-video/main.c"
recipe="$PWD/tools/bink-video/build.sh"
mkdir -p "$build_dir" "$release_dir"
cd "$build_dir"
if [[ ! -f config.h || "$source_dir/configure" -nt config.h || "$recipe" -nt config.h ]]; then
    "$source_dir/configure" --enable-gpl --enable-version3 --disable-autodetect \
        --disable-programs --disable-doc --disable-debug --disable-network --disable-x86asm \
        --disable-avdevice --disable-avfilter --disable-swscale --disable-swresample \
        --disable-everything --enable-decoder=bink2 --enable-demuxer=bink --enable-protocol=file \
        --enable-static --disable-shared
fi
make -j2 libavformat/libavformat.a libavcodec/libavcodec.a libavutil/libavutil.a
gcc -O2 -std=c17 -Wall -Wextra -Werror "${compiler_flags[@]}" -I. -I"$source_dir" "$entry" \
    libavformat/libavformat.a libavcodec/libavcodec.a libavutil/libavutil.a \
    "${libraries[@]}" -o "$release_dir/$temporary"
mv "$release_dir/$temporary" "$release_dir/$helper"

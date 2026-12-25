#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
sdk=${1:-}
minimum=${IPHONEOS_DEPLOYMENT_TARGET:-16.0}
target=arm64-apple-ios$minimum
case "$sdk" in
    iphoneos) slice=ios-arm64; platform=iPhoneOS ;;
    iphonesimulator) slice=ios-arm64_x86_64-simulator; platform=iPhoneSimulator; target+=-simulator ;;
    *) echo "Usage: $0 iphoneos|iphonesimulator" >&2; exit 2 ;;
esac
SDKROOT=$(xcrun --sdk "$sdk" --show-sdk-path)
export SDKROOT
out="$PWD/__work__/ios/$sdk"
deps="$PWD/__work__/ios/deps"
objects="$out/glslang-16.1.0-$minimum"
mkdir -p "$objects" "$deps"

fetch() {
    local archive="$deps/$1"
    if [[ ! -f "$archive" ]]; then
        curl -fL --retry 3 -o "$archive.part" "$2"
        mv "$archive.part" "$archive"
    fi
    echo "$3  $archive" | shasum -a 256 -c -
}

# The iOS-only archive omits simulator slices.
fetch MoltenVK-all-1.4.2.tar https://github.com/KhronosGroup/MoltenVK/releases/download/v1.4.2/MoltenVK-all.tar \
    562a15a29bc358446a56a4091c5f7e08f604184187c1d34f712148b61ef17276
mvk=MoltenVK/MoltenVK
lib="$mvk/dynamic/MoltenVK.xcframework/$slice/MoltenVK.framework"
tar -xf "$deps/MoltenVK-all-1.4.2.tar" -C "$deps" "$mvk/include" "$lib"
ditto "$deps/$lib" "$out/MoltenVK.framework"

fetch glslang-16.1.0.tar.gz https://codeload.github.com/KhronosGroup/glslang/tar.gz/refs/tags/16.1.0 \
    32c605822ed63a0cdc2d24f318c3d912fa14e58573aff1d8eac0cf69f1a6b6d2
tar -xzf "$deps/glslang-16.1.0.tar.gz" -C "$deps"
glslang="$deps/glslang-16.1.0"
(
    cd "$glslang"
    sed 's/@major@/16/g;s/@minor@/1/g;s/@patch@/0/g;s/@flavor@//g' build_info.h.tmpl > glslang/build_info.h
    # Only the GLSL front end, SPIR-V generator and C API are needed.
    export objects target
    printf '%s\0' glslang/{CInterface,GenericCodeGen,MachineIndependent,MachineIndependent/preprocessor,OSDependent/Unix,ResourceLimits}/*.cpp \
        SPIRV/*.cpp SPIRV/CInterface/*.cpp | xargs -0 -n 1 -P 4 bash -ec '
        obj="$objects/${1##*/}.o"
        if [[ ! -f "$obj" ]]; then
            clang++ -target "$target" -isysroot "$SDKROOT" -std=c++17 -O2 -DNDEBUG \
                -DENABLE_OPT=0 -DENABLE_SPIRV -I. -c "$1" -o "$obj"
        fi
    ' compile
)

# Restrict exports to the runtime ABI. The two backends share one MoltenVK framework.
echo '_boom*' > "$out/exports.txt"
framework() {
    local name=$1 dir="$out/$1.framework"
    shift
    mkdir -p "$dir"
    clang -target "$target" -isysroot "$SDKROOT" -std=c11 -O2 -Wall -Wextra -Werror \
        -DBOOM_IOS -DVK_USE_PLATFORM_METAL_EXT -I"$deps/$mvk/include" -I"$glslang" \
        "$@" -c src/Boom.Vulkan/runtime.c -o "$out/$name.o"
    clang++ -target "$target" -isysroot "$SDKROOT" -dynamiclib \
        -install_name "@rpath/$name.framework/$name" -exported_symbols_list "$out/exports.txt" \
        "$out/$name.o" "$objects"/*.o -F"$out" -framework MoltenVK \
        -framework Metal -framework Foundation -framework QuartzCore -framework UIKit \
        -framework CoreGraphics -framework IOSurface -o "$dir/$name"
    cat > "$dir/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0">
<dict>
    <key>CFBundleExecutable</key><string>$name</string>
    <key>CFBundleIdentifier</key><string>org.boomrecompiled.native.$name</string>
    <key>CFBundleName</key><string>$name</string>
    <key>CFBundlePackageType</key><string>FMWK</string>
    <key>CFBundleShortVersionString</key><string>1.0</string>
    <key>CFBundleVersion</key><string>1</string>
    <key>CFBundleSupportedPlatforms</key><array><string>$platform</string></array>
    <key>MinimumOSVersion</key><string>$minimum</string>
</dict>
</plist>
EOF
}
framework BoomCtr
framework BoomGx2 -DGX2

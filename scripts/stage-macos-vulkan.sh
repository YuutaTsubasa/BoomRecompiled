#!/bin/bash
# Run in a fresh directory created by stage-macos-vulkan.ps1 on the build Mac.
set -euo pipefail
[[ $(uname -s) == Darwin && $(uname -m) == arm64 ]]
[[ -z ${CI:-}${GITHUB_ACTIONS:-}${TF_BUILD:-}${JENKINS_URL:-} ]]
export PATH=/usr/bin:/bin:/usr/sbin:/sbin
export MACOSX_DEPLOYMENT_TARGET=12.0
mkdir Vulkan objects
out="$PWD/Vulkan"
mvk=/opt/homebrew/opt/molten-vk
vk=/opt/homebrew/opt/vulkan-headers
[[ $(cd "$vk" && pwd -P) == */vulkan-headers/1.4.363.0 ]]
archive=glslang-16.1.0.tar.gz
curl -fLsS --retry 3 -o "$archive" https://codeload.github.com/KhronosGroup/glslang/tar.gz/refs/tags/16.1.0
shasum -a 256 -c - <<EOF
32c605822ed63a0cdc2d24f318c3d912fa14e58573aff1d8eac0cf69f1a6b6d2  $archive
e21bceade8d0638bb2bc041f3166fbd54da19fa0958d8bbaff584afd7958d542  $mvk/lib/libMoltenVK.dylib
cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30  $mvk/LICENSE
95ad366d23fadf701d355bc45fb8b82ae2d700239471d35d41286ac3b08ff903  $vk/LICENSE.md
EOF
tar -xzf "$archive"
glslang="$PWD/glslang-16.1.0"
(
    echo 'MoltenVK 1.4.2 (modified install name and ad hoc signature)'
    cat "$mvk/LICENSE"
    echo 'Vulkan-Headers 1.4.363.0'
    cat "$vk/LICENSE.md"
    echo 'glslang 16.1.0'
    cat "$glslang/LICENSE.txt"
    sed -n '1,/\*\//p' "$glslang/glslang/MachineIndependent/gl_types.h"
) > "$out/NOTICES.txt"

cp "$mvk/lib/libMoltenVK.dylib" "$out/"
chmod u+w "$out/libMoltenVK.dylib"
install_name_tool -id @loader_path/libMoltenVK.dylib "$out/libMoltenVK.dylib"

# Build the same subset as iOS. The Homebrew glslang bottle targets a newer macOS.
(
    cd "$glslang"
    sed 's/@major@/16/g;s/@minor@/1/g;s/@patch@/0/g;s/@flavor@//g' build_info.h.tmpl > glslang/build_info.h
    printf '%s\0' glslang/{CInterface,GenericCodeGen,MachineIndependent,MachineIndependent/preprocessor,OSDependent/Unix,ResourceLimits}/*.cpp \
        SPIRV/*.cpp SPIRV/CInterface/*.cpp | xargs -0 -n 1 -P 4 bash -ec '
        clang++ -std=c++17 -O2 -DNDEBUG -DENABLE_OPT=0 -DENABLE_SPIRV -I. \
            -c "$1" -o "../objects/${1//\//_}.o"
    ' compile
)
echo '_glslang_*' > api.txt
clang++ -dynamiclib -install_name @loader_path/libglslang.dylib \
    -exported_symbols_list api.txt objects/*.o -o "$out/libglslang.dylib"

renderer() {
    local module=$1
    shift
    clang -std=c11 -O2 -Wall -Wextra -Werror -I"$vk/include" -I"$glslang" \
        -dynamiclib -install_name "@loader_path/$module" -o "$out/$module" \
        "$@" runtime.c -L"$out" -lMoltenVK -lglslang
}
renderer libboom_vulkan.dylib
renderer libboom_gx2.dylib -DGX2

for file in "$out"/*.dylib; do
    [[ $(lipo -archs "$file") == arm64 ]]
    codesign --force --sign - "$file"
    codesign --verify --strict "$file"
    otool -L "$file" | tail -n +2 | while read -r path rest; do
        case "$path" in
            /usr/lib/*|/System/Library/*) ;;
            @loader_path/*.dylib) [[ -f "$out/${path#@loader_path/}" ]] ;;
            *) echo "External dependency $path" >&2; exit 1 ;;
        esac
    done
done

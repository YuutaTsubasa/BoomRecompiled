#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
device=${1:?Pass a simulator device type and runtime identifier}
runtime=${2:?Pass the installed iOS runtime identifier}
shift 2
out="$PWD/__work__/ios/smoke"
for backend in Ctr Wiiu; do
    dotnet build tests/vulkan/Presentation.csproj -c Release -p:Backend="$backend" -o "$out/$backend"
done
digest() { shasum -a 256 "$out/$1/Presentation.dll" | cut -d' ' -f1; }
if [[ ${1:-} == --preview ]]; then
    shift
    bundle=org.boomrecompiled.preview
    python3 - "$out/BoomTrust.plist" "$(digest Ctr)" "$(digest Wiiu)" <<'PY'
import plistlib, sys
with open(sys.argv[1], "wb") as output:
    plistlib.dump({"sc": sys.argv[2].upper(), "rol": sys.argv[3].upper()}, output)
PY
    bash tools/build-ios.sh preview-simulator -p:BoomIosSmoke=true "$@"
else
    bundle=org.boomrecompiled.dev
    bash tools/build-ios.sh simulator -p:BoomIosSmoke=true \
        -p:TrustSC="$(digest Ctr)" -p:TrustROL="$(digest Wiiu)" "$@"
fi
app=platforms/ios/bin/Release/net11.0-ios/iossimulator-arm64/BoomRecompiled.app
if [[ "$bundle" == org.boomrecompiled.preview ]]; then
    cmp src/Boom.Launcher/Fonts/UiFont.png "$app/Fonts/UiFont.png"
    cmp "$out/BoomTrust.plist" "$app/BoomTrust.plist"
fi
id=$(xcrun simctl create 'Boom smoke' "$device" "$runtime")
cleanup() {
    xcrun simctl terminate "$id" "$bundle" 2>/dev/null || true
    xcrun simctl shutdown "$id" 2>/dev/null || true
    xcrun simctl delete "$id"
}
trap cleanup EXIT
xcrun simctl bootstatus "$id" -b
xcrun simctl install "$id" "$app"
data=$(xcrun simctl get_app_container "$id" "$bundle" data)
mkdir -p "$data/Documents/Boom"
run() {
    local log="$out/$1.log"
    cp "$out/$1/Presentation.dll" "$data/Documents/Boom/$2.dll"
    SIMCTL_CHILD_SDL_AUDIODRIVER=dummy SIMCTL_CHILD_BOOM_IOS_PROBE="$2" \
        xcrun simctl launch --console-pty "$id" "$bundle" > "$log" 2>&1 &
    local pid=$!
    for ((attempt=0; attempt<60; attempt++)); do
        if grep -q "PASS $2 returned to picker" "$log"; then break; fi
        if ! kill -0 "$pid" 2>/dev/null || grep -Eq "Unhandled exception|System[.]InvalidOperationException" "$log"; then break; fi
        sleep 1
    done
    sleep 2
    tail -25 "$log"
    grep -q "PASS $2 returned to picker" "$log"
    xcrun simctl io "$id" screenshot "$out/$1.png"
    xcrun simctl terminate "$id" "$bundle"
    wait "$pid" || true
}
run Ctr ShatteredCrystal
run Wiiu RiseOfLyric

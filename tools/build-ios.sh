#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
case "${1:-simulator}" in
    simulator) sdk=iphonesimulator; rid=iossimulator-arm64 ;;
    device) sdk=iphoneos; rid=ios-arm64 ;;
    *) echo "Usage: $0 [simulator|device] [dotnet build options]" >&2; exit 2 ;;
esac
if [[ $# -gt 0 ]]; then shift; fi
if [[ -n "${CI:-}${GITHUB_ACTIONS:-}${TF_BUILD:-}${JENKINS_URL:-}" ]]; then
    echo "Developer builds are local only." >&2
    exit 1
fi

# Only accept SHA-256 text. Never include any files from the import directory.
fingerprint() {
    local file="__work__/ios-trust/$1.sha256" hash
    if [[ ! -f "$file" ]]; then return; fi
    hash=$(cat "$file")
    if [[ ! "$hash" =~ ^[a-fA-F0-9]{64}$ ]]; then
        echo "Invalid fingerprint: $file" >&2
        exit 1
    fi
    printf '%s' "$hash"
}
sc=$(fingerprint sc)
fi_hash=$(fingerprint fi)
rol=$(fingerprint rol)
bash tools/build-ios-vulkan.sh "$sdk"
dotnet build platforms/ios/Boom.iOS.csproj -c Release -r "$rid" \
    -p:TrustSC="$sc" -p:TrustFI="$fi_hash" -p:TrustROL="$rol" "$@"

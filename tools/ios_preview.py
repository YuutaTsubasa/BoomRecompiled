"""Bind an unsigned preview to the player's own locally prepared game assemblies."""
import argparse
import hashlib
import os
from pathlib import Path
import plistlib
import re
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PREFIX = "Payload/BoomRecompiled.app/"
TRUST = PREFIX + "BoomTrust.plist"
GAMES = {"sc": "ShatteredCrystal", "fi": "FireAndIce", "rol": "RiseOfLyric"}
NAME = "BoomRecompiled-0.1.10-ios-arm64.ipa"


def local_only():
    if any(os.getenv(k) for k in ("CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL")):
        raise ValueError("Mobile preparation is local only.")


def digest(stream):
    return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def fingerprints(work, games):
    if not games or len(set(games)) != len(games):
        raise ValueError("Specify each prepared game once.")
    result = {}
    for game in games:
        if game not in GAMES:
            raise ValueError("Unknown game")
        pin = work / "ios-trust" / (game + ".sha256")
        dll = (work / "ios-import/Boom" / game / "gen/bin/Release/net11.0" /
               (GAMES[game] + ".dll"))
        expected = pin.read_text(encoding="ascii").strip()
        if not re.fullmatch("[0-9A-F]{64}", expected):
            raise ValueError(f"Invalid local fingerprint for {game}")
        with dll.open("rb") as stream:
            if digest(stream) != expected:
                raise ValueError(f"Local assembly changed for {game}. Prepare it again.")
        result[game] = expected
    return result


def personalize(ipa, expected, work, games, output):
    local_only()
    pins = fingerprints(work, games)
    with ipa.open("rb") as stream:
        if digest(stream) != expected.upper():
            raise ValueError("Wrong IPA checksum. Use the original unsigned download.")
        stream.seek(0)
        with zipfile.ZipFile(stream) as source:
            names = source.namelist()
            if (len(names) != len(set(names)) or any(
                    not name.startswith(PREFIX) or "\\" in name or ".." in name.split("/")
                    or "_CodeSignature" in name or name.endswith(".mobileprovision")
                    or name.casefold() == TRUST.casefold() for name in names)):
                raise ValueError("Expected an unmodified, unsigned preview")
            info = plistlib.loads(source.read(PREFIX + "Info.plist"))
            if (info["CFBundleIdentifier"] != "org.boomrecompiled.preview" or
                    info["CFBundleShortVersionString"] != "0.1.10" or
                    info["CFBundleSupportedPlatforms"] != ["iPhoneOS"]):
                raise ValueError("Wrong app, version or platform")
            with zipfile.ZipFile(output, "x") as target:
                for entry in source.infolist():
                    target.writestr(entry, source.read(entry))
                pin_file = zipfile.ZipInfo(TRUST)
                pin_file.create_system = 3
                pin_file.external_attr = 0o100644 << 16
                target.writestr(pin_file, plistlib.dumps(pins, fmt=plistlib.FMT_XML))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--games", nargs="+", required=True, choices=GAMES)
    parser.add_argument("--sha256", help="Official IPA SHA-256 if using a source checkout")
    parser.add_argument("--output", type=Path,
                        default=ROOT / "__work__/Boom-personal-unsigned.ipa")
    args = parser.parse_args()
    expected = args.sha256
    if not expected:
        checks = (ROOT / "SHA256SUMS.txt").read_text(encoding="ascii").splitlines()
        expected, = [line.split()[0] for line in checks if line.endswith("  " + NAME)]
    personalize(args.ipa, expected, ROOT / "__work__", args.games, args.output)
    print(f"Sign locally before installation: {args.output}")
    print("Keep the personalized IPA and all import folders private.")


if __name__ == "__main__":
    main()

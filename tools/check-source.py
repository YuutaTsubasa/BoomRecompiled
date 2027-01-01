"""Review the Git index or a commit, never the ignored working directories."""
import argparse
import json
import re
import subprocess
import sys
from pathlib import Path, PurePosixPath

ROOT = Path(__file__).resolve().parents[1]
FONT = "src/Boom.Launcher/Fonts/"
# These are the reviewed Rubik atlas and its metrics. Review replacements by hand.
FONT_BLOBS = {
    FONT + "UiFont.png": "a57d9a28fc17a3509f95cfb8d519c0c6ea87b096",
    FONT + "UiFont.json": "b5cead8c6d7fd5c66204b243f22a3f966d277e33",
}
TEXT = {".cs", ".csproj", ".targets", ".props", ".slnx", ".md", ".ps1", ".py", ".sh", ".c", ".h"}
# Original launcher artwork and individually reviewed captures without game data.
LAUNCHER_IMAGES = {
    "src/Boom.Launcher/Boom.ico": "059232a2f52c47562aa572f95afe084d4dd8d052",
    "docs/images/prepare.png": "1d408b3d82a2977e41dff0c73f8c5d66e352b3e5",
    "docs/images/fullscreen.png": "4faf9b26c764b7c903f07ec5721f80a13438d757",
    "docs/images/remap.png": "a854849283739d457be331f27c475c4e81f93b9c",
    "docs/images/playstation.png": "ef516093af053d733b6f95540d5709c4f147c7e9",
    "docs/images/xbox.png": "2e33d34eac13dcca2ed97bbfcc9ea316216aed23",
    "docs/images/windows.png": "387e10efdb7f605179c0e1816a4691e58a53a501",
    "docs/images/opengl.png": "09738745d476d5afb0f4f938ffccbe83044525dd",
    "docs/images/widescreen.png": "985b248f8108d402a6842e122e34dbccf2ee9eee",
    "docs/images/interpolation.png": "0bf2d619c253223da919102c01be23b81c5ae19c",
    "docs/images/gamepad.png": "e46e8d7691e04c75ff67b5e30f47b901bfea0736",
    "docs/images/notice.png": "bab3c307669c39fb035028b23a57efddcfca963e",
}
LAYOUT = "src/Boom.Titles/Display/LyricTitleLayout.json"
SPECIAL = {
    ".gitignore", ".gitattributes", ".editorconfig", "LICENSE", "COPYING",
    "tools/remote-play.html",
    ".github/workflows/checks.yml", FONT + "OFL.txt", "config/games.json",
    "tests/metal/Readback.swift", "src/Boom.Android/AndroidManifest.xml", "src/Boom.Android/BoomActivity.java",
    "tests/android/ImportTests.java", "src/Boom.Android/ImportProvider.java", "src/Boom.Android/ImportFiles.java",
    "src/Boom.Android/ImportPicker.java",
    "platforms/ios/Info.plist", LAYOUT,
}
FORBIDDEN = {
    "private", "__rom__", "__roms__", "roms", "__work__", "game", "generated",
    "extracted", "romfs", "exefs", "save", "bin", "obj", "out", "ready", "gen", "sonic_crytek",
    "boom.generated.csproj", "table.cs", "seeds.txt", "missing.txt", "mods", "mod.json",
}
BAD_SUFFIX = re.compile(
    r"\.(?:3ds|3dz|cci|cia|cxi|cfa|ncch|ncsd|rom|iso|wux|wud|wua|wup|tik|tmd|rpx|rpl|"
    r"ipa|app|xcarchive|framework|xcframework|mobileprovision|p12|pfx|sha256|"
    r"apk|aab|apks|idsig|dex|aar|jar|keystore|jks|so|"
    r"bin|keys?|disckey|sav|romfs|exefs|exe|dll|zip|7z|rar|bk2|bmp|wav|wiiu\.stream)(?:\.|$)", re.I
)
# Signatures are matched at the start of a line so emitter templates remain valid.
BAD_CONTENT = re.compile(
    r"(?im)^(?://\s*generated(?: from game code|\.\s*Do not commit)|"
    r"namespace\s+Boom\.Generated\b|version https://git-lfs\.github\.com/spec/|"
    r"-----BEGIN [A-Z ]*PRIVATE KEY-----)|"
    r"[\x00-\x08\x0b\x0c\x0e-\x1f]|[A-Za-z]:[\\/]Users[\\/]|"
    r"\b(?:github_pat_|gh[pousr]_)[A-Za-z0-9_]{20,}|"
    r"(?<![a-z0-9])(?:[a-f0-9]{32}|[a-f0-9]{48})(?![a-z0-9])|"
    r"[A-Za-z0-9+/]{120,}|(?:\\x[0-9a-f]{2}){16,}"
)
LIMIT = 512 * 1024


def check_unplayable_discs(discs):
    expected = {"EU": "WUP-P-BSSP", "JP": "WUP-P-BSSJ"}
    if not isinstance(discs, list):
        raise ValueError("expected verification-only WUX profiles")
    for disc in discs:
        if not isinstance(disc, dict) or set(disc) != {"region", "productCode", "imageSize", "imageSha256"}:
            raise ValueError("unexpected WUX metadata fields")
        region = disc["region"]
        if not isinstance(region, str) or region not in expected or disc["productCode"] != expected.pop(region):
            raise ValueError("unexpected WUX region")
        if type(disc["imageSize"]) is not int or not 0 < disc["imageSize"] < 2**36:
            raise ValueError("invalid WUX size")
        if not isinstance(disc["imageSha256"], str) or not re.fullmatch("[a-f0-9]{64}", disc["imageSha256"]):
            raise ValueError("invalid WUX fingerprint")
    if expected:
        raise ValueError("missing WUX region")


def check_profiles(source):
    profiles = json.loads(source)
    shared = {"region", "assembly", "imageSize", "imageSha256", "executableSha256"}
    cards = {"sc-us": 1, "sc-eu": 2, "fi-us": 1, "fi-eu": 2}
    if not isinstance(profiles, dict) or set(profiles) != {"sc", "fi", "rol", *cards}:
        raise ValueError("unexpected game profile")
    for game, profile in profiles.items():
        extra = {"productCode", "v16ExecutableSha256"} if game == "rol" else {"programId", "entryPoints", "headerSha256", "applicationSha256"}
        if game in cards:
            extra.add("buildVersion")
            if not isinstance(profile, dict) or type(profile.get("buildVersion")) is not int or profile["buildVersion"] != cards[game]:
                raise ValueError("invalid build version")
        if game == "rol":
            extra.add("verifyOnly")
        if not isinstance(profile, dict) or set(profile) != shared | extra:
            raise ValueError("unexpected metadata fields")
        region = "EU" if game.endswith("-eu") else "US"
        if profile["region"] != region or type(profile["imageSize"]) is not int or not 0 < profile["imageSize"] < 2**36:
            raise ValueError("invalid image metadata")
        if profile["assembly"] not in ("ShatteredCrystal", "FireAndIce", "RiseOfLyric"):
            raise ValueError("unexpected output name")
        for key in profile:
            if key.endswith("Sha256") and not re.fullmatch("[a-f0-9]{64}", str(profile[key])):
                raise ValueError("invalid fingerprint")
        if game == "rol":
            check_unplayable_discs(profile["verifyOnly"])
            if profile["productCode"] != "WUP-P-BSSE":
                raise ValueError("unexpected disc identifier")
            continue
        if not re.fullmatch("[a-fA-F0-9]{16}", str(profile["programId"])):
            raise ValueError("invalid 3DS identifier")
        entries = profile["entryPoints"]
        if not isinstance(entries, list) or not entries or not all(
            isinstance(x, str) and re.fullmatch("[a-fA-F0-9]{8}", x) and int(x, 16) % 4 != 2
            for x in entries
        ) or len(set(entries)) != len(entries):
            raise ValueError("expected unique, aligned ARM or Thumb entry addresses")


def git(*args):
    return subprocess.check_output(["git", "--no-replace-objects", *args], cwd=ROOT)


def check_path(path, mode):
    parts = PurePosixPath(path).parts
    if mode not in {"100644", "100755"}:
        raise ValueError("links, submodules and unresolved entries are not allowed")
    if not parts or any(part.lower() in FORBIDDEN for part in parts):
        raise ValueError("local or generated path")
    if any(BAD_SUFFIX.search(part) for part in parts) or re.fullmatch(r"Functions_\d+\.cs", parts[-1], re.I):
        raise ValueError("game, key, generated or binary filename")
    if path not in SPECIAL and path not in FONT_BLOBS and path not in LAUNCHER_IMAGES and PurePosixPath(path).suffix not in TEXT:
        raise ValueError("unreviewed file type")


def check_blob(path, oid, data):
    if path in LAUNCHER_IMAGES:
        if oid != LAUNCHER_IMAGES[path]:
            raise ValueError("review the launcher image and update its pinned blob ID")
        return
    if path in FONT_BLOBS:
        if oid != FONT_BLOBS[path]:
            raise ValueError("review the font asset and update its pinned blob ID")
        return
    if path == LAYOUT and oid != "441bea2ce5b69bf488e365f2fce6f6434051b837":
        raise ValueError("review the title layout and update its pinned blob ID")
    source = data.decode("utf-8-sig")
    if BAD_CONTENT.search(source):
        raise ValueError("unexpected binary, generated code, local path or possible secret")
    if path == "config/games.json":
        check_profiles(source)


def entries(ref):
    if ref:
        tree = git("rev-parse", "--verify", "--end-of-options", ref + "^{tree}").decode().strip()
        listing = git("ls-tree", "-rz", tree)
    else:
        listing = git("ls-files", "-s", "-z")
    for raw in listing.split(b"\0"):
        if not raw:
            continue
        fields, name = raw.decode().split("\t", 1)
        mode, second, third = fields.split()
        if not ref and third != "0":
            raise ValueError("unresolved Git index")
        yield name, mode, third if ref else second


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ref", help="Git revision to inspect (defaults to the staged index)")
    args = parser.parse_args()
    failed = False
    count = 0
    with subprocess.Popen(["git", "--no-replace-objects", "cat-file", "--batch"],
                          cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE) as git_reader:
        try:
            for path, mode, oid in entries(args.ref):
                count += 1
                try:
                    check_path(path, mode)
                    git_reader.stdin.write((oid + "\n").encode())
                    git_reader.stdin.flush()
                    header = git_reader.stdout.readline().split()
                    if len(header) != 3 or header[1] != b"blob" or int(header[2]) > LIMIT:
                        sys.exit(f"Blocked missing or oversized blob at {path!r}")
                    data = git_reader.stdout.read(int(header[2]))
                    if len(data) != int(header[2]) or git_reader.stdout.read(1) != b"\n":
                        sys.exit("Incomplete Git object stream")
                    check_blob(path, oid, data)
                except ValueError as error:
                    print(f"Blocked {path!r} ({error})", file=sys.stderr)
                    failed = True
        finally:
            git_reader.stdin.close()
            if failed or sys.exc_info()[0]:
                git_reader.kill()
    if failed or git_reader.returncode or count == 0:
        sys.exit(1)
    print(f"Checked {count} tracked files. Review the diff before pushing.")


if __name__ == "__main__":
    main()

"""Stage a framework-dependent desktop picker. Verify ZIPs without extracting them."""
import argparse
import hashlib
import json
import os
import re
import stat
import zipfile
from pathlib import Path

TARGETS = {
    "win-x64": ("BoomRecompiled.exe", "SDL3.dll"),
    "linux-x64": ("BoomRecompiled", "libSDL3.so"),
    "osx-arm64": ("BoomRecompiled", "libSDL3.dylib"),
}
MANAGED = (
    "BoomRecompiled.dll", "BoomRecompiled.deps.json", "BoomRecompiled.runtimeconfig.json",
    "Boom.Formats.dll", "Boom.Titles.dll", "Boom.Wiiu.Runtime.dll", "SDL3-CS.dll",
)
FONTS = ("Fonts/OFL.txt", "Fonts/UiFont.png", "Fonts/UiFont.json")
NOTICES = ("LICENSE", "LEGAL.md", "THIRD_PARTY.md", "README.md", "README.zh-TW.md")
MAX_FILE = 32 * 1024 * 1024


def require(ok, message):
    if not ok:
        raise ValueError(message)


def inventory(rid):
    host, sdl = TARGETS[rid]
    return {name: stat.S_IFREG | (0o755 if name == host else 0o644)
            for name in (host, sdl, *MANAGED, *FONTS, *NOTICES)}


def native_matches(rid, data):
    if rid == "win-x64":
        offset = int.from_bytes(data[60:64], "little")
        return data.startswith(b"MZ") and data[offset:offset+6] == b"PE\0\0\x64\x86"
    if rid == "linux-x64":
        return data.startswith(b"\x7fELF\x02\x01") and data[18:20] == b"\x3e\0"
    return data.startswith(b"\xcf\xfa\xed\xfe\x0c\0\0\x01")


def inspect_file(rid, name, data):
    if name in TARGETS[rid]:
        require(native_matches(rid, data), f"Wrong native architecture for {name}")
    if name == "BoomRecompiled.deps.json":
        target = json.loads(data)["runtimeTarget"]["name"]
        require(target.endswith("/" + rid), f"Wrong dependency target: {target}")
    return {"bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}


def checksum(path):
    with path.open("rb") as stream:
        return f"{hashlib.file_digest(stream, 'sha256').hexdigest()}  {path.name}\n"


def verify(path):
    manifest = json.loads(path.with_suffix(".manifest.json").read_text(encoding="utf-8"))
    rid = manifest["runtime"]
    require(rid in TARGETS and path.name == f"BoomRecompiled-{rid}.zip", "Unexpected ZIP name")
    require(re.fullmatch("[0-9a-f]{40}", manifest["revision"]), "Invalid source revision")
    require(path.with_suffix(".zip.sha256").read_text(encoding="ascii") == checksum(path), "ZIP checksum mismatch")
    modes = inventory(rid)
    require(manifest["files"].keys() == modes.keys(), "Unexpected manifest files")
    with zipfile.ZipFile(path) as archive:
        require(sorted(archive.namelist()) == sorted(modes), "Missing, extra or duplicate ZIP files")
        require(not archive.comment, "Unexpected ZIP comment")
        for item in archive.infolist():
            name = item.filename
            require(item.orig_filename == name and not item.extra and not item.comment, "Unexpected ZIP metadata")
            require(item.create_system == 3 and item.external_attr == modes[name] << 16, f"Wrong mode: {name}")
            require(0 < item.file_size <= MAX_FILE, f"Invalid size: {name}")
            record = inspect_file(rid, name, archive.read(item))
            require(record == manifest["files"][name], f"Content mismatch: {name}")
    print(f"Verified {len(modes)} files at {manifest['revision']}: {checksum(path).strip()}")


def stage(work, rid, revision, compress):
    if (os.name != "nt" or os.getenv("COMPUTERNAME", "").upper() != "TAILSMACHINE" or
            any(os.getenv(key) for key in ("CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL"))):
        raise ValueError("Local maintainer desktop only")
    require(re.fullmatch("[0-9a-f]{40}", revision), "Invalid source revision")
    out = work / rid
    source = work / "source"
    require(source == Path(__file__).resolve().parents[1], "Use scripts/package-launcher.ps1 from a checked revision")
    publish = out / "publish"
    modes = inventory(rid)
    staged = out / "launcher"
    staged.mkdir()
    files = {}
    for name in modes:
        path = (source if name in NOTICES else publish) / name
        require(path.resolve() == path.absolute() and path.is_file(), f"Missing or linked file: {name}")
        require(0 < path.stat().st_size <= MAX_FILE, f"Invalid size: {name}")
        data = path.read_bytes()
        if name in FONTS:
            require(data == (source / "src/Boom.Launcher" / name).read_bytes(), f"Changed font: {name}")
        files[name] = inspect_file(rid, name, data)
        dest = staged / name
        dest.parent.mkdir(exist_ok=True)
        dest.write_bytes(data)

    path = out / f"BoomRecompiled-{rid}.zip"
    manifest = {"runtime": rid, "revision": revision, "files": files}
    path.with_suffix(".manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"Local launcher staging directory {staged}")
    if not compress:
        return
    with zipfile.ZipFile(path, "x") as archive:
        for name, mode in modes.items():
            entry = zipfile.ZipInfo(name)
            entry.create_system = 3
            entry.external_attr = mode << 16
            archive.writestr(entry, (staged / name).read_bytes(), zipfile.ZIP_DEFLATED)
    path.with_suffix(".zip.sha256").write_text(checksum(path), encoding="ascii", newline="\n")
    verify(path)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    commands.add_parser("verify").add_argument("zip", type=Path)
    for action in ("stage", "package"):
        command = commands.add_parser(action)
        command.add_argument("work", type=Path)
        command.add_argument("runtime", choices=TARGETS)
        command.add_argument("revision")
    args = parser.parse_args()
    if args.action == "verify":
        verify(args.zip)
    else:
        stage(args.work.resolve(), args.runtime, args.revision, args.action == "package")


if __name__ == "__main__":
    main()

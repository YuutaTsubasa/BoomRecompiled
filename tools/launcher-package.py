"""Stage a desktop picker. Verify ZIPs without extracting them."""
import argparse
import hashlib
import io
import json
import os
import re
import stat
import struct
import subprocess
import sys
import tarfile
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
LICENSES = ("LICENSE", "LEGAL.md", "THIRD_PARTY.md")
NOTICES = (*LICENSES, "README.md", "README.zh-TW.md")
WINDOWS_VULKAN = ("Vulkan/boom_gx2.dll", "Vulkan/boom_vulkan.dll", "Vulkan/shaderc_shared.dll")
DOTNET_NOTICES = ("notices/dotnet/LICENSE.TXT", "notices/dotnet/THIRD-PARTY-NOTICES.TXT")
WINDOWS_BUNDLE = {*MANAGED, "SDL3.dll", "Boom.Compiler.dll", "Boom.Cli.dll", "Boom.Ppc.dll",
                  "Boom.Arm.dll", "Boom.Ctr.Runtime.dll", "Microsoft.CodeAnalysis.dll",
                  "Microsoft.CodeAnalysis.CSharp.dll"}
# .NET apphost marker. The eight preceding bytes point at the single-file manifest.
BUNDLE_MARKER = bytes.fromhex("8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae")
BUILD_PROJECTS = ("Boom.Arm", "Boom.Ppc", "Boom.Cli", "Boom.Formats", "Boom.Ctr.Runtime", "Boom.Wiiu.Runtime")
BUILD_KIT = "scripts/build.zip"
MAX_FILE = 32 * 1024 * 1024


def require(ok, message):
    if not ok:
        raise ValueError(message)


def inventory(rid, preview=False):
    host, sdl = TARGETS[rid]
    if preview and rid == "win-x64":
        files = (*WINDOWS_VULKAN, "Vulkan/NOTICES.txt", *DOTNET_NOTICES)
    else:
        files = (sdl, *MANAGED) if preview else (sdl, *MANAGED, *NOTICES)
    return {name: stat.S_IFREG | (0o755 if name == host else 0o644)
            for name in (host, *FONTS, *files)}


def size_limit(name, preview):
    return 192 * 1024 * 1024 if preview and name == "BoomRecompiled.exe" else MAX_FILE


def native_matches(rid, data):
    if rid == "win-x64":
        offset = int.from_bytes(data[60:64], "little")
        return data.startswith(b"MZ") and data[offset:offset+6] == b"PE\0\0\x64\x86"
    if rid == "linux-x64":
        return data.startswith(b"\x7fELF\x02\x01") and data[18:20] == b"\x3e\0"
    return data.startswith(b"\xcf\xfa\xed\xfe\x0c\0\0\x01")


def inspect_bundle(data):
    """Check the .NET 11 Windows bundle without running it or extracting its contents."""
    marker = data.find(BUNDLE_MARKER)
    require(marker >= 8, "Missing .NET single-file marker")
    header = int.from_bytes(data[marker-8:marker], "little")
    require(marker < header <= len(data) - 13, "Invalid bundle header")
    major, minor, count, id_length = struct.unpack_from("<IIiB", data, header)
    require((major, minor) == (6, 0) and 0 < count <= 512 and id_length < 128, "Unsupported .NET bundle")
    # The v6 header ends with two offset/size pairs and a flags field.
    cursor = header + 13 + id_length + 40
    entries = {}
    kinds = {"SDL3.dll": 2, "BoomRecompiled.deps.json": 3, "BoomRecompiled.runtimeconfig.json": 4}
    for _ in range(count):
        require(cursor + 26 <= len(data), "Truncated bundle manifest")
        offset, size, compressed, kind, length = struct.unpack_from("<QQQBB", data, cursor)
        cursor += 26
        # All expected paths fit a one-byte .NET length prefix and are uncompressed.
        require(0 < length < 128 and cursor + length <= len(data), "Invalid bundle filename")
        name = data[cursor:cursor+length].decode("ascii")
        cursor += length
        require(name not in entries and kind == kinds.get(name, 1) and not compressed and 0 < size <= MAX_FILE
                and marker < offset <= header - size, f"Invalid bundle entry: {name}")
        entries[name] = memoryview(data)[offset:offset+size]
    require(cursor == len(data) and WINDOWS_BUNDLE <= entries.keys(), "Incomplete or invalid Windows bundle")
    require(native_matches("win-x64", entries["SDL3.dll"].tobytes()), "Wrong native architecture for SDL3.dll")
    deps = json.loads(entries["BoomRecompiled.deps.json"].tobytes())
    target = deps["runtimeTarget"]["name"]
    require(target.endswith("/win-x64"), "Wrong bundled dependency target")
    libraries = deps["targets"][target]
    packs = [lib["runtime"] for key, lib in libraries.items()
             if key.startswith("runtimepack.Microsoft.NETCore.App.Runtime.win-x64/11.")]
    require(len(packs) == 1 and "System.Private.CoreLib.dll" in packs[0], "Missing .NET 11 runtime")
    runtime = set(packs[0])
    require(all(re.fullmatch(r"(?:(?:Microsoft|System)(?:\.[\w.]+)?|WindowsBase|mscorlib|netstandard)\.dll", name)
                for name in runtime), "Unexpected .NET runtime file")
    resources = {file for key, lib in libraries.items()
                 if key.startswith(("Microsoft.CodeAnalysis/", "Microsoft.CodeAnalysis.CSharp/"))
                 for file in lib.get("resources", {})}
    require(all(re.fullmatch(r"[a-z]{2}(?:-[A-Za-z]+)?/Microsoft\.CodeAnalysis(?:\.CSharp)?\.resources\.dll", name)
                for name in resources), "Unexpected Roslyn resource")
    require(entries.keys() == WINDOWS_BUNDLE | runtime | resources, "Unexpected or missing bundle files")


def inspect_file(rid, name, data, preview=False):
    if name in TARGETS[rid] or name in WINDOWS_VULKAN:
        require(native_matches(rid, data), f"Wrong native architecture for {name}")
    if preview and name == "BoomRecompiled.exe":
        inspect_bundle(data)
    if name == "BoomRecompiled.deps.json":
        target = json.loads(data)["runtimeTarget"]["name"]
        require(target.endswith("/" + rid), f"Wrong dependency target: {target}")
    return {"bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}


def checksum(path):
    with path.open("rb") as stream:
        return f"{hashlib.file_digest(stream, 'sha256').hexdigest()}  {path.name}\n"


def package_name(rid, version):
    if version is None:
        return f"BoomRecompiled-{rid}.zip"
    require(re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version), "Invalid preview version")
    return f"BoomRecompiled-{version}-{rid}.zip"


def build_kit(tree):
    """The local CLI and emitted projects reference just these six projects."""
    names = {"Directory.Build.props", "config/games.json"}
    for project in BUILD_PROJECTS:
        names.add(f"src/{project}/{project}.csproj")
    require(names <= tree.keys(), "Missing game build input")
    for name in tree:
        if name.startswith("src/") and name.endswith(".cs"):
            if name.count("/") == 1 or name.split("/")[1] in BUILD_PROJECTS:
                names.add(name)
    # Only the outer ZIP needs compression. Fixed metadata and stored bytes
    # allow the verifier to reproduce every byte independently of zlib.
    result = io.BytesIO()
    with zipfile.ZipFile(result, "w") as archive:
        for name in sorted(names):
            item = zipfile.ZipInfo(name)
            item.create_system = 3
            item.external_attr = (stat.S_IFREG | 0o644) << 16
            archive.writestr(item, tree[name])
    return result.getvalue()


def preview_sources(revision, rid, modes):
    # Work in the maintainer checkout, never in an extracted package or a player's install.
    subprocess.run([sys.executable, "tools/check-source.py", "--ref", revision], check=True)
    raw = subprocess.check_output(["git", "--no-replace-objects", "-c", "core.autocrlf=false",
                                   "archive", "--format=tar", revision])
    tree = {}
    seen = {name.casefold() for name in modes} | {"start-here.txt", BUILD_KIT}
    with tarfile.open(fileobj=io.BytesIO(raw), mode="r:") as archive:
        for member in archive:
            if member.isdir() or member.name.startswith(".github/"):
                continue
            name = member.name
            require(member.isfile() and 0 < member.size <= MAX_FILE, f"Invalid source: {name}")
            require(not set(name.split("/")) & {"", ".", ".."} and not re.search(r"[:\\]", name),
                    f"Invalid source path: {name}")
            require(name.casefold() not in seen, f"Source collision: {name}")
            seen.add(name.casefold())
            tree[name] = archive.extractfile(member).read()

    # Ship only player-facing files. Do not carry the rest of the checkout
    # (mobile platforms, tests, packaging tools or duplicate launcher sources).
    sources = {"notices/" + name: tree[name] for name in LICENSES}
    sources["START-HERE.txt"] = tree["docs/start-here.md"]
    if rid != "win-x64":
        sources["scripts/build-game.ps1"] = tree["scripts/build-game.ps1"]
        sources[BUILD_KIT] = build_kit(tree)
    if rid == "osx-arm64":
        sources["tools/build-macos.sh"] = tree["tools/build-macos.sh"]
        sources["src/Boom.Vulkan/runtime.c"] = tree["src/Boom.Vulkan/runtime.c"]
        sources.update((name, data) for name, data in tree.items()
                       if name.startswith("src/Boom.Vulkan/") and name.endswith(".h"))
    for name in sources:
        modes[name] = stat.S_IFREG | (0o755 if name.endswith(".sh") else 0o644)
    for name in FONTS:
        sources[name] = tree["src/Boom.Launcher/" + name]
    return sources


def verify(path):
    manifest = json.loads(path.with_suffix(".manifest.json").read_text(encoding="utf-8"))
    rid = manifest["runtime"]
    require(rid in TARGETS and path.name == package_name(rid, manifest.get("version")), "Unexpected ZIP name")
    require(re.fullmatch("[0-9a-f]{40}", manifest["revision"]), "Invalid source revision")
    require(path.with_suffix(".zip.sha256").read_text(encoding="ascii") == checksum(path), "ZIP checksum mismatch")
    preview = "version" in manifest
    modes = inventory(rid, preview)
    sources = preview_sources(manifest["revision"], rid, modes) if preview else {}
    require(manifest["files"].keys() == modes.keys(), "Unexpected manifest files")
    with zipfile.ZipFile(path) as archive:
        require(sorted(archive.namelist()) == sorted(modes), "Missing, extra or duplicate ZIP files")
        require(not archive.comment, "Unexpected ZIP comment")
        for item in archive.infolist():
            name = item.filename
            require(item.orig_filename == name and not item.extra and not item.comment, "Unexpected ZIP metadata")
            require(item.create_system == 3 and item.external_attr == modes[name] << 16, f"Wrong mode: {name}")
            require(0 < item.file_size <= size_limit(name, preview), f"Invalid size: {name}")
            data = archive.read(item)
            if name in sources:
                require(data == sources[name], f"Source differs from revision: {name}")
            record = inspect_file(rid, name, data, preview)
            require(record == manifest["files"][name], f"Content mismatch: {name}")
    print(f"Verified {len(modes)} files at {manifest['revision']}: {checksum(path).strip()}")


def stage(work, rid, revision, compress, version=None):
    if (os.name != "nt" or os.getenv("COMPUTERNAME", "").upper() != "TAILSMACHINE" or
            any(os.getenv(key) for key in ("CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL"))):
        raise ValueError("Local maintainer desktop only")
    require(re.fullmatch("[0-9a-f]{40}", revision), "Invalid source revision")
    out = work / rid
    source = work / "source"
    require(source == Path(__file__).resolve().parents[1], "Use scripts/package-launcher.ps1 from a checked revision")
    publish = out / "publish"
    modes = inventory(rid, version is not None)
    path = out / package_name(rid, version)
    sources = preview_sources(revision, rid, modes) if version else {}
    staged = out / "launcher"
    staged.mkdir()
    files = {}
    for name in modes:
        if name in sources and name not in FONTS:
            data = sources[name]
        else:
            item = (source if name in NOTICES else publish) / name
            require(item.resolve() == item.absolute() and item.is_file(), f"Missing or linked file: {name}")
            require(0 < item.stat().st_size <= size_limit(name, version is not None), f"Invalid size: {name}")
            data = item.read_bytes()
            if name in FONTS:
                require(data == (source / "src/Boom.Launcher" / name).read_bytes(), f"Changed font: {name}")
        files[name] = inspect_file(rid, name, data, version is not None)
        dest = staged / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        dest.write_bytes(data)

    manifest = {"runtime": rid, "revision": revision, "files": files}
    if version:
        manifest["version"] = version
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
        command.add_argument("--preview-version")
    args = parser.parse_args()
    if args.action == "verify":
        verify(args.zip)
    else:
        stage(args.work.resolve(), args.runtime, args.revision, args.action == "package", args.preview_version)


if __name__ == "__main__":
    main()

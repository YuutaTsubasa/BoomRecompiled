"""Stage the mobile build tools from a reviewed Git tree and link them to the verified downloads."""
import argparse
import io
import os
from pathlib import Path
import subprocess
import sys
import tarfile
import zipfile

from ios_preview import NAME, ROOT, digest, local_only

APK = "BoomRecompiled-0.1.10-android-arm64.apk"
TOOLS = "BoomRecompiled-0.1.10-mobile-tools.zip"


def git(*args):
    return subprocess.check_output(["git", "--no-replace-objects", *args], cwd=ROOT)


def write_bundle(stage):
    local_only()
    if os.name != "nt" or os.getenv("COMPUTERNAME", "").upper() != "TAILSMACHINE":
        raise ValueError("Package on the maintainer desktop only.")
    if git("status", "--porcelain"):
        raise ValueError("Commit source changes first")
    revision = git("rev-parse", "HEAD").decode().strip()
    subprocess.run([sys.executable, "tools/check-source.py", "--ref", revision], cwd=ROOT, check=True)
    checks = []
    for name in (APK, APK + ".idsig", NAME):
        with (stage / name).open("rb") as stream:
            checks.append(f"{digest(stream).lower()}  {name}\n")

    data = git("-c", "core.autocrlf=false", "archive", "--format=tar", revision)
    inputs = {}
    executable = set()
    with tarfile.open(fileobj=io.BytesIO(data), mode="r:") as source:
        for entry in source:
            if entry.isdir() or entry.name.startswith(".github/"):
                continue
            if not entry.isfile() or entry.name in inputs:
                raise ValueError(entry.name)
            if entry.mode & 0o111:
                executable.add(entry.name)
            inputs[entry.name] = source.extractfile(entry).read()
    inputs["START-HERE.txt"] = inputs["docs/mobile-preview.md"]
    inputs["SOURCE-REVISION.txt"] = (revision + "\n").encode("ascii")
    inputs["SHA256SUMS.txt"] = "".join(checks).encode("ascii")

    path = stage / TOOLS
    with zipfile.ZipFile(path, "x") as bundle:
        for name, content in inputs.items():
            entry = zipfile.ZipInfo(name)
            entry.create_system = 3
            entry.external_attr = (0o100755 if name in executable else 0o100644) << 16
            bundle.writestr(entry, content, zipfile.ZIP_DEFLATED)
    with zipfile.ZipFile(path) as bundle:
        if sorted(bundle.namelist()) != sorted(inputs):
            raise ValueError("Unexpected mobile tools inventory")
        for name, content in inputs.items():
            if bundle.read(name) != content:
                raise ValueError(name)
    with path.open("rb") as stream:
        print(revision, len(inputs), digest(stream), path.name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path, help="Directory containing the verified APK, idsig and unsigned IPA")
    write_bundle(parser.parse_args().stage.resolve())

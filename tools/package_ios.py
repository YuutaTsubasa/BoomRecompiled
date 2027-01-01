"""Build the unsigned device IPA from the reviewed iOS preview output on the release PC."""
import argparse
import os
from pathlib import Path
import plistlib
import re
import subprocess
import sys
import zipfile

from ios_preview import NAME, PREFIX, ROOT, digest, local_only

FRAMEWORKS = (
    "BoomCtr", "BoomGx2", "BoomRecompiled.r2r", "MoltenVK", "SDL3", "libcoreclr",
    "libSystem.Globalization.Native", "libSystem.IO.Compression.Native",
    "libSystem.Native", "libSystem.Net.Security.Native", "libSystem.Security.Cryptography.Native.Apple",
)
ASSEMBLIES = """
Boom.Arm Boom.Cli Boom.Compiler Boom.Ppc Microsoft.CodeAnalysis Microsoft.CodeAnalysis.CSharp
System.Diagnostics.Tracing System.Linq.Expressions System.Reflection.Primitives System.Runtime.Loader
System.Runtime.Numerics System.Runtime.Serialization.Primitives System.Xml.XPath.XDocument
System.Formats.Asn1 System.Net.HttpListener System.Net.WebHeaderCollection System.Net.WebSockets
System.Security.Claims System.Security.Principal.Windows
Boom.Ctr.Runtime Boom.Formats Boom.Titles Boom.Wiiu.Runtime BoomRecompiled Microsoft.iOS Microsoft.Win32.Primitives SDL3-CS
ZstdSharp System.Runtime.Intrinsics System.Text.Encoding.CodePages System.Text.Encoding.Extensions
System.Collections.Concurrent System.Collections.Immutable System.Collections.NonGeneric
System.Collections.Specialized System.Collections System.ComponentModel.Primitives
System.ComponentModel.TypeConverter System.ComponentModel System.Console
System.Diagnostics.DiagnosticSource System.Diagnostics.Process System.Diagnostics.StackTrace
System.Drawing.Primitives System.Drawing System.IO.Compression System.IO.Compression.ZipFile System.IO.MemoryMappedFiles
System.IO.Pipelines System.IO.Pipes System.Linq.AsyncEnumerable System.Linq System.Memory
System.Net.Http System.Net.NameResolution System.Net.Primitives System.Net.Requests
System.Net.Security System.Net.Sockets System.Numerics.Vectors
System.ObjectModel System.Private.CoreLib System.Private.Uri System.Private.Xml.Linq
System.Private.Xml System.Reflection.Metadata System.Runtime.InteropServices System.Runtime
System.Security.Cryptography System.Text.Encodings.Web System.Text.Json System.Text.RegularExpressions
System.Threading.Thread System.Threading System.Threading.Tasks.Parallel System.Threading.Channels System.Xml.Linq System.Xml.ReaderWriter System.Xml.XDocument System
""".split()
FONTS = {"Fonts/OFL.txt", "Fonts/UiFont.json", "Fonts/UiFont.png"}
NOTICES = ("dotnet.txt", "dotnet-third-party.txt", "dotnet-ios.txt", "MoltenVK.txt", "glslang.txt")
EXECUTABLES = {"BoomRecompiled"} | {f"Frameworks/{name}.framework/{name}" for name in FRAMEWORKS}
INVENTORY = (EXECUTABLES | FONTS | {"Info.plist", "PkgInfo"} |
             {f"Frameworks/{name}.framework/Info.plist" for name in FRAMEWORKS} |
             {f"{name}.dll" for name in ASSEMBLIES})


def check_size(name, size):
    ready_to_run = "Frameworks/BoomRecompiled.r2r.framework/BoomRecompiled.r2r"
    limit_mib = 84 if name == ready_to_run else 64
    if not 0 < size <= limit_mib * 1024 * 1024:
        raise ValueError(f"Unexpected size for {name}")


def check_file(name, data):
    check_size(name, len(data))
    if re.search(rb"/Users/(?!runner/)|[A-Za-z]:\\Users\\|BEGIN [A-Z ]*PRIVATE KEY", data):
        raise ValueError(f"Local metadata in {name}")
    if name in EXECUTABLES and not data.startswith(b"\xcf\xfa\xed\xfe\x0c\0\0\x01"):
        raise ValueError(f"Expected arm64 Mach-O in {name}")
    if name.endswith(".dll") and not data.startswith(b"MZ"):
        raise ValueError(f"Invalid assembly header in {name}")
    if name in FONTS and data != subprocess.check_output(
            ["git", "--no-replace-objects", "show", "HEAD:src/Boom.Launcher/" + name], cwd=ROOT):
        raise ValueError(f"Unreviewed font: {name}")
    if not name.endswith("Info.plist"):
        return
    info = plistlib.loads(data)
    binary = Path(name).parent.stem if "/" in name else "BoomRecompiled"
    if info["CFBundleSupportedPlatforms"] != ["iPhoneOS"] or info["CFBundleExecutable"] != binary:
        raise ValueError(f"Incorrect device target or executable in {name}")
    if name == "Info.plist" and (
            info["CFBundleIdentifier"] != "org.boomrecompiled.preview" or
            info["CFBundleShortVersionString"] != "0.1.13" or str(info["CFBundleVersion"]) != "113" or
            not info["UIFileSharingEnabled"] or not info["LSSupportsOpeningDocumentsInPlace"]):
        raise ValueError("Expected the 0.1.13 device preview with Files support")


def collect(stage):
    app = stage / "BoomRecompiled.app"
    if app.resolve() != app.absolute():
        raise ValueError("Linked app directory")
    names = set()
    for path in app.rglob("*"):
        if path.resolve() != path.absolute():
            raise ValueError(f"Linked path {path}")
        if not path.is_dir():
            names.add(path.relative_to(app).as_posix())
    if names != INVENTORY:
        raise ValueError(f"Unexpected iOS file set: {sorted(names ^ INVENTORY)}")
    files = {name: (app / name).read_bytes() for name in sorted(names)}
    for name in NOTICES:
        path = stage / "notices" / name
        if path.resolve() != path.absolute():
            raise ValueError(f"Linked notice: {name}")
        files["Notices/" + name] = path.read_text(encoding="utf-8").encode()
    for name in ("THIRD_PARTY.md", "LICENSE", "LEGAL.md"):
        files["Notices/" + name] = (ROOT / name).read_bytes()
    for name, data in files.items():
        check_file(name, data)
    return files


def package(stage):
    local_only()
    if os.name != "nt" or os.environ.get("COMPUTERNAME", "").upper() != "TAILSMACHINE":
        raise ValueError("Use the maintainer desktop for packaging.")
    subprocess.run(["git", "diff", "--exit-code", "HEAD", "--"], cwd=ROOT, check=True)
    subprocess.run([sys.executable, "tools/check-source.py", "--ref", "HEAD"], cwd=ROOT, check=True)
    files = collect(stage)
    output = stage / NAME
    with zipfile.ZipFile(output, "x") as archive:
        for name, data in files.items():
            entry = zipfile.ZipInfo(PREFIX + name)
            entry.create_system = 3
            entry.external_attr = (0o100755 if name in EXECUTABLES else 0o100644) << 16
            archive.writestr(entry, data, zipfile.ZIP_DEFLATED)
    with zipfile.ZipFile(output) as archive:
        if sorted(archive.namelist()) != sorted(PREFIX + name for name in files):
            raise ValueError("IPA inventory changed")
        for name, data in files.items():
            if archive.read(PREFIX + name) != data:
                raise ValueError(f"Changed payload: {name}")
    with output.open("rb") as stream:
        print(len(files), "files", digest(stream), output.name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    package(parser.parse_args().stage.resolve())

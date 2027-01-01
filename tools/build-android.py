"""Build a local arm64 developer APK or the maintainer preview."""
import argparse
import hashlib
import os
from pathlib import Path
import subprocess
import tempfile
import urllib.request
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "__work__/android"
SRC = ROOT / "src/Boom.Android"
SDK = Path(os.environ["ANDROID_HOME"])
NDK = Path(os.environ.get("ANDROID_NDK_HOME", SDK / "ndk/29.0.13599879"))
TOOLS = SDK / "build-tools/36.0.0"
PLATFORM = SDK / "platforms/android-35/android.jar"
JAVA = Path(os.environ["JAVA_HOME"]) / "bin"
NUGET = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget/packages"))
SDL = NUGET / "ppy.sdl3-cs/2026.1002.1"
RUNTIME = "microsoft.netcore.app.runtime.android-arm64"
VERSION = "11.0.0"
SHA256 = "9fc85212e1f348bb73dd05986be09436dcf8e610db37648e25cc6e96aae69683"
LIB = "lib/arm64-v8a/"
PREVIEW_PACKAGE = "org.boomrecompiled.preview"
PREVIEW_CERT = "02790b1f055d0b555dee1308801d57aae88a52cace911b107fb86103b236d449"
PREVIEW_APK = "BoomRecompiled-0.1.13-android-arm64.apk"
JAVA_PACKAGE = "org.boomrecompiled.dev"
PREPARATION = ("Boom.Cli.dll", "Boom.Compiler.dll", "Boom.Arm.dll", "Boom.Ppc.dll",
               "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll")


def run(*args):
    subprocess.run(args, cwd=ROOT, check=True)


def runtime_pack():
    path = OUT / "runtime.zip"
    if not path.exists():
        url = f"https://api.nuget.org/v3-flatcontainer/{RUNTIME}/{VERSION}/{RUNTIME}.{VERSION}.nupkg"
        with urllib.request.urlopen(url, timeout=120) as response:
            data = response.read()
        if hashlib.sha256(data).hexdigest() != SHA256:
            raise ValueError("Unexpected .NET runtime package")
        path.write_bytes(data)
    if hashlib.sha256(path.read_bytes()).hexdigest() != SHA256:
        raise ValueError(f"Unexpected runtime package at {path}")
    return zipfile.ZipFile(path)


def manifest(preview):
    original = SRC / "AndroidManifest.xml"
    if not preview:
        return original
    tree = ET.parse(original)
    android = "http://schemas.android.com/apk/res/android"
    ET.register_namespace("android", android)
    prefix = "{" + android + "}"
    root = tree.getroot()
    root.set("package", PREVIEW_PACKAGE)
    root.set(prefix + "versionCode", "113")
    root.set(prefix + "versionName", "0.1.13")
    app = root.find("application")
    app.set(prefix + "label", "Boom Recompiled")
    app.set(prefix + "debuggable", "false")
    for activity in app.findall("activity"):
        activity.set(prefix + "name", JAVA_PACKAGE + activity.get(prefix + "name"))
    ET.SubElement(app, "provider", {
        prefix + "name": JAVA_PACKAGE + ".ImportProvider",
        prefix + "authorities": PREVIEW_PACKAGE + ".import",
        prefix + "exported": "true",
        prefix + "permission": "android.permission.DUMP",
        prefix + "process": ":import",
    })
    path = OUT / "AndroidManifest.xml"
    tree.write(path, encoding="utf-8", xml_declaration=True)
    return path


def build_java(pack, preview):
    crypto = OUT / "crypto.jar"
    crypto.write_bytes(pack.read("runtimes/android-arm64/native/libSystem.Security.Cryptography.Native.Android.jar"))
    with zipfile.ZipFile(SDL / "lib/net8.0-android34.0/SDL3-CS.aar") as aar:
        jar, = [p for p in aar.namelist() if p.endswith(".jar")]
        sdl = OUT / "sdl.jar"
        sdl.write_bytes(aar.read(jar))
    with tempfile.TemporaryDirectory(dir=OUT, prefix="classes-") as directory:
        compile_java(preview, sdl, crypto, Path(directory))


def compile_java(preview, sdl, crypto, classes):
    names = ["BoomActivity", "ImportFiles", "ImportPicker"]
    if preview:
        names.append("ImportProvider")
    run(JAVA / "javac.exe", "--release", "11", "-cp", os.pathsep.join(map(str, (PLATFORM, sdl))),
        "-d", classes, *(SRC / f"{name}.java" for name in names))
    files = sorted(classes.rglob("*.class"))
    run(JAVA / "java.exe", "-XX:ActiveProcessorCount=4", "-cp", TOOLS / "lib/d8.jar",
        "com.android.tools.r8.D8", "--lib", PLATFORM, "--min-api", "33", "--output", OUT, sdl, crypto, *files)


def build_host(pack):
    core = OUT / "libcoreclr.so"
    core.write_bytes(pack.read("runtimes/android-arm64/native/libcoreclr.so"))
    sdl = SDL / "runtimes/android-arm64/native/libSDL3.so"
    clang = NDK / "toolchains/llvm/prebuilt/windows-x86_64/bin/clang.exe"
    run(clang, "--target=aarch64-linux-android33", "-std=c11", "-D_GNU_SOURCE", "-Wall", "-Wextra",
        "-Werror", "-O2", "-shared", "-s", "-fPIC", "-Wl,-z,max-page-size=16384", "-Wl,--no-undefined",
        SRC / "host.c", "-llog", sdl, core, "-o", OUT / "libmain.so")


def add_notices(apk):
    for name in ("LICENSE", "LEGAL.md", "THIRD_PARTY.md"):
        apk.write(ROOT / name, "assets/notices/" + name)
    for name in ("NOTICE", "NOTICE.toolchain"):
        apk.write(NDK / name, "assets/notices/ndk/" + name)

    # NDK 29 ships these third-party notices in source headers.
    shader = NDK / "sources/third_party/shaderc"
    headers = set()
    for path in shader.rglob("*"):
        if path.suffix not in (".cpp", ".h", ".hpp", ".cc", ".c") or not path.is_file():
            continue
        lines = []
        for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
            if not line.startswith("//"):
                break
            lines.append(line[2:].rstrip())
        header = "\n".join(lines).strip()
        if "copyright" in header.lower():
            headers.add(header)
    if not headers:
        raise ValueError("Missing Shaderc notices")
    apk.writestr("assets/notices/ndk/Shaderc.txt", "\n\n".join(sorted(headers)) + "\n")


def check_preview(pack, path):
    metadata = subprocess.check_output([TOOLS / "aapt2.exe", "dump", "badging", path], text=True)
    required = (f"package: name='{PREVIEW_PACKAGE}' versionCode='113' versionName='0.1.13'",
                "application: label='Boom Recompiled'", "native-code: 'arm64-v8a'",
                "minSdkVersion:'33'", "targetSdkVersion:'35'")
    permissions = [line.strip() for line in metadata.splitlines() if "uses-permission" in line]
    if (not all(line in metadata for line in required)
            or "application-debuggable" in metadata
            or permissions != ["uses-permission: name='android.permission.INTERNET'"]):
        raise ValueError("Unexpected preview manifest")
    names = {"AndroidManifest.xml", "classes.dex", "resources.arsc",
             "META-INF/ANDROIDD.SF", "META-INF/ANDROIDD.RSA", "META-INF/MANIFEST.MF"}
    names.update("assets/notices/" + name for name in (
        "LICENSE", "LEGAL.md", "THIRD_PARTY.md", "ndk/NOTICE", "ndk/NOTICE.toolchain",
        "ndk/Shaderc.txt", "dotnet/LICENSE.TXT", "dotnet/THIRD-PARTY-NOTICES.TXT"))
    names.update("assets/managed/" + name for name in (
        *PREPARATION,
        "BoomRecompiled.dll", "Boom.Formats.dll", "Boom.Titles.dll", "Boom.Wiiu.Runtime.dll",
        "Boom.Ctr.Runtime.dll", "SDL3-CS.dll", "ZstdSharp.dll", "Fonts/OFL.txt", "Fonts/UiFont.json", "Fonts/UiFont.png"))
    names.update(LIB + name for name in (
        "libmain.so", "libSDL3.so", "libboom_vulkan.so", "libboom_gx2.so"))
    runtime = {}
    for name in pack.namelist():
        if name.startswith("runtimes/android-arm64/lib/net11.0/") and name.endswith(".dll"):
            runtime["assets/managed/" + Path(name).name] = name
        if name.startswith("runtimes/android-arm64/native/") and name.endswith(".so"):
            if not Path(name).name.startswith("libmscord"):
                runtime[LIB + Path(name).name] = name
    with zipfile.ZipFile(path) as apk:
        if sorted(apk.namelist()) != sorted(names | runtime.keys()):
            raise ValueError("Unexpected, missing or duplicate APK files")
        home = str(Path.home()).lower()
        private = [s.encode(codec) for s in (home, home.replace("\\", "/"))
                   for codec in ("utf-8", "utf-16-le")]
        for name in apk.namelist():
            data = apk.read(name)
            if name in runtime:
                if pack.read(runtime[name]) != data:
                    raise ValueError("Modified runtime entry")
            else:
                lower = data.lower()
                if any(pattern in lower for pattern in private):
                    raise ValueError(f"Private build path in {name}")
        print(f"Checked {len(apk.namelist())} preview entries")


def assemble(pack, preview):
    apk_path = OUT / (PREVIEW_APK if preview else "Boom-dev.apk")
    unsigned = OUT / "unsigned.apk"
    run(TOOLS / "aapt2.exe", "link", "-I", PLATFORM, "--manifest", manifest(preview), "-o", unsigned)
    launcher = ROOT / "src/Boom.Launcher/bin/Release/net11.0"
    ctr = ROOT / "src/Boom.Ctr.Runtime/bin/Release/net11.0"
    with zipfile.ZipFile(unsigned, "a", compression=zipfile.ZIP_DEFLATED, compresslevel=2) as apk:
        apk.write(OUT / "classes.dex", "classes.dex")
        if preview:
            add_notices(apk)
        for notice in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"):
            apk.writestr("assets/notices/dotnet/" + notice, pack.read(notice))
        for entry in pack.namelist():
            if entry.startswith("runtimes/android-arm64/lib/net11.0/") and entry.endswith(".dll"):
                apk.writestr("assets/managed/" + Path(entry).name, pack.read(entry))
            if entry.startswith("runtimes/android-arm64/native/") and entry.endswith(".so"):
                if not Path(entry).name.startswith("libmscord"):
                    apk.writestr(LIB + Path(entry).name, pack.read(entry))
        for name in (*PREPARATION, "BoomRecompiled.dll", "Boom.Formats.dll", "Boom.Titles.dll", "Boom.Wiiu.Runtime.dll",
                     "SDL3-CS.dll", "ZstdSharp.dll", "Fonts/OFL.txt", "Fonts/UiFont.json", "Fonts/UiFont.png"):
            apk.write(launcher / name, "assets/managed/" + name)
        apk.write(ctr / "Boom.Ctr.Runtime.dll", "assets/managed/Boom.Ctr.Runtime.dll")
        apk.write(SDL / "runtimes/android-arm64/native/libSDL3.so", LIB + "libSDL3.so")
        apk.write(OUT / "libmain.so", LIB + "libmain.so")
        for name in ("libboom_vulkan.so", "libboom_gx2.so"):
            apk.write(OUT / name, LIB + name)
    aligned = OUT / "aligned.apk"
    run(TOOLS / "zipalign.exe", "-f", "-P", "16", "4", unsigned, aligned)
    signer = (JAVA / "java.exe", "-jar", TOOLS / "lib/apksigner.jar")
    run(*signer, "sign", "--ks", Path.home() / ".android/debug.keystore", "--ks-key-alias", "androiddebugkey",
        "--ks-pass", "pass:android", "--key-pass", "pass:android", "--v4-signing-enabled", "true", "--out", apk_path, aligned)
    result = subprocess.check_output([*signer, "verify", "-v", "--print-certs", "--v4-signature-file",
                                      str(apk_path) + ".idsig", apk_path], text=True)
    if preview and ("certificate SHA-256 digest: " + PREVIEW_CERT not in result or
                    "Verified using v4 scheme (APK Signature Scheme v4): true" not in result):
        raise ValueError("Unexpected preview signer or missing v4 signature")
    if preview:
        check_preview(pack, apk_path)
    print(result)
    print(apk_path)


if __name__ == "__main__":
    if any(os.environ.get(key) for key in ("CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL")):
        raise SystemExit("This is a local development build only.")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--preview", action="store_true", help="Build the non-debuggable desktop-maintainer APK")
    preview = parser.parse_args().preview
    if preview:
        if os.name != "nt" or os.getenv("COMPUTERNAME", "").upper() != "TAILSMACHINE":
            raise SystemExit("Preview packaging is restricted to the maintainer desktop.")
        OUT = ROOT / "__work__/android-preview"
    OUT.mkdir(parents=True, exist_ok=True)
    # A previous developer build may still contain absolute PDB paths in referenced assemblies.
    flags = ["--no-incremental", "-p:DebugType=None", "-p:DebugSymbols=false"] if preview else []
    run("dotnet", "build", "BoomRecompiled.slnx", "-c", "Release", "-m:1", "-v:q", "-p:BoomLinuxRoslyn=true", *flags)
    run("pwsh", "-NoProfile", "-File", ROOT / "tools/build-android-vulkan.ps1", "-OutputDirectory", OUT)
    with runtime_pack() as pack:
        build_java(pack, preview)
        build_host(pack)
        assemble(pack, preview)

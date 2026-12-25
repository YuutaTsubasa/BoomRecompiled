"""Build the local arm64 developer APK from a fixed list of shared files."""
import hashlib
import os
from pathlib import Path
import subprocess
import urllib.request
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
APK = OUT / "Boom-dev.apk"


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


def build_java(pack):
    crypto = OUT / "crypto.jar"
    crypto.write_bytes(pack.read("runtimes/android-arm64/native/libSystem.Security.Cryptography.Native.Android.jar"))
    with zipfile.ZipFile(SDL / "lib/net8.0-android34.0/SDL3-CS.aar") as aar:
        jar, = [p for p in aar.namelist() if p.endswith(".jar")]
        sdl = OUT / "sdl.jar"
        sdl.write_bytes(aar.read(jar))
    classes = OUT / "classes"
    classes.mkdir(exist_ok=True)
    run(JAVA / "javac.exe", "--release", "11", "-cp", os.pathsep.join(map(str, (PLATFORM, sdl))),
        "-d", classes, SRC / "BoomActivity.java")
    files = [classes / f"org/boomrecompiled/dev/BoomActivity{suffix}.class" for suffix in ("", "$Game")]
    run(JAVA / "java.exe", "-XX:ActiveProcessorCount=4", "-cp", TOOLS / "lib/d8.jar",
        "com.android.tools.r8.D8", "--lib", PLATFORM, "--min-api", "33", "--output", OUT, sdl, crypto, *files)


def build_host(pack):
    core = OUT / "libcoreclr.so"
    core.write_bytes(pack.read("runtimes/android-arm64/native/libcoreclr.so"))
    sdl = SDL / "runtimes/android-arm64/native/libSDL3.so"
    clang = NDK / "toolchains/llvm/prebuilt/windows-x86_64/bin/clang.exe"
    run(clang, "--target=aarch64-linux-android33", "-std=c11", "-D_GNU_SOURCE", "-Wall", "-Wextra",
        "-Werror", "-O2", "-shared", "-fPIC", "-Wl,-z,max-page-size=16384", "-Wl,--no-undefined",
        SRC / "host.c", "-llog", sdl, core, "-o", OUT / "libmain.so")


def assemble(pack):
    unsigned = OUT / "unsigned.apk"
    run(TOOLS / "aapt2.exe", "link", "-I", PLATFORM, "--manifest", SRC / "AndroidManifest.xml", "-o", unsigned)
    launcher = ROOT / "src/Boom.Launcher/bin/Release/net11.0"
    ctr = ROOT / "src/Boom.Ctr.Runtime/bin/Release/net11.0"
    with zipfile.ZipFile(unsigned, "a", compression=zipfile.ZIP_DEFLATED, compresslevel=2) as apk:
        apk.write(OUT / "classes.dex", "classes.dex")
        for notice in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"):
            apk.writestr("assets/notices/dotnet/" + notice, pack.read(notice))
        for entry in pack.namelist():
            if entry.startswith("runtimes/android-arm64/lib/net11.0/") and entry.endswith(".dll"):
                apk.writestr("assets/managed/" + Path(entry).name, pack.read(entry))
            if entry.startswith("runtimes/android-arm64/native/") and entry.endswith(".so"):
                if not Path(entry).name.startswith("libmscord"):
                    apk.writestr(LIB + Path(entry).name, pack.read(entry))
        for name in ("BoomRecompiled.dll", "Boom.Formats.dll", "Boom.Titles.dll", "Boom.Wiiu.Runtime.dll",
                     "SDL3-CS.dll", "Fonts/OFL.txt", "Fonts/UiFont.json", "Fonts/UiFont.png"):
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
        "--ks-pass", "pass:android", "--key-pass", "pass:android", "--out", APK, aligned)
    run(*signer, "verify", APK)
    print(APK)


if __name__ == "__main__":
    if any(os.environ.get(key) for key in ("CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL")):
        raise SystemExit("This is a local development build only.")
    OUT.mkdir(parents=True, exist_ok=True)
    run("dotnet", "build", "BoomRecompiled.slnx", "-c", "Release", "-m:1", "-v:q")
    run("pwsh", "-NoProfile", "-File", ROOT / "tools/build-android-vulkan.ps1", "-OutputDirectory", OUT)
    with runtime_pack() as pack:
        build_java(pack)
        build_host(pack)
        assemble(pack)

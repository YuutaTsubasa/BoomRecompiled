"""Exercise the ZIP verifier using artificial headers and text only."""
import hashlib
import io
import json
import os
import re
import runpy
import shutil
import stat
import struct
import subprocess
import tarfile
import tempfile
import unittest
import warnings
import zipfile
from pathlib import Path
from unittest.mock import patch

tool = runpy.run_path(str(Path(__file__).resolve().parents[1] / "tools/launcher-package.py"))
verify = tool["verify"]
HEADERS = {
    "win-x64": b"MZ".ljust(60, b"\0") + b"\x40\0\0\0PE\0\0\x64\x86",
    "linux-x64": b"\x7fELF\x02\x01".ljust(18, b"\0") + b"\x3e\0",
    "osx-arm64": b"\xcf\xfa\xed\xfe\x0c\0\0\x01",
}


class PackageChecks(unittest.TestCase):
    def test_macos_stage_includes_local_vulkan_headers(self):
        root = Path(__file__).resolve().parents[1]
        script = (root / "scripts/stage-macos-vulkan.ps1").read_text(encoding="utf-8")
        staged = set(re.findall(r"'([\w.]+\.[ch])'", script))
        self.assertIn("runtime.c", staged)
        for name in staged:
            source = (root / "src/Boom.Vulkan" / name).read_text(encoding="utf-8")
            includes = set(re.findall(r'^\s*#\s*include\s*"([^"]+)"', source, re.MULTILINE))
            self.assertFalse(includes - staged, f"{name} needs {includes - staged}")

    def fixture(self, rid="linux-x64", *, extra=None, missing=None, mode=None, wrong=None, corrupt=None):
        root = tempfile.TemporaryDirectory()
        self.addCleanup(root.cleanup)
        path = Path(root.name, f"BoomRecompiled-{rid}.zip")
        files = {}
        host, sdl = tool["TARGETS"][rid]
        names = list(tool["inventory"](rid))
        if extra:
            names.append(extra)
        if missing:
            names.remove(missing)
        with zipfile.ZipFile(path, "w") as archive:
            for name in names:
                data = b"dummy"
                if name in (host, sdl):
                    data = HEADERS[wrong or rid]
                if name.endswith(".deps.json"):
                    data = json.dumps({"runtimeTarget": {"name": "test/" + rid}}).encode()
                files[name] = {"bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}
                entry = zipfile.ZipInfo(name)
                entry.create_system = 3
                entry.external_attr = (stat.S_IFREG | (0o755 if name == host else 0o644)) << 16
                if name == host and mode:
                    entry.external_attr = mode << 16
                archive.writestr(entry, b"other" if name == corrupt else data)
        path.with_suffix(".manifest.json").write_text(json.dumps({
            "runtime": rid, "revision": "a"*40, "files": files,
        }), encoding="utf-8")
        path.with_suffix(".zip.sha256").write_text(tool["checksum"](path), encoding="ascii")
        return path

    def test_ci_refused(self):
        with patch.dict(os.environ, CI="1"), self.assertRaisesRegex(ValueError, "maintainer desktop"):
            tool["stage"](Path("."), "win-x64", "a"*40, False)

    def test_three_desktops(self):
        for rid in HEADERS:
            with self.subTest(rid=rid):
                self.assertEqual(len(tool["inventory"](rid)), 19)
                self.assertIn("ZstdSharp.dll", tool["inventory"](rid))
                self.assertIn("SharpCompress.dll", tool["inventory"](rid))
                verify(self.fixture(rid))

    def test_extra_and_missing(self):
        for name in ("image.cci", "disc.key", "gen/Game.dll", "../escape", "ignored.txt", "license"):
            with self.subTest(name=name), self.assertRaises(ValueError):
                verify(self.fixture(extra=name))
        with self.assertRaises(ValueError):
            verify(self.fixture(missing="Fonts/OFL.txt"))

    def test_duplicate(self):
        with warnings.catch_warnings(), self.assertRaisesRegex(ValueError, "duplicate"):
            warnings.simplefilter("ignore", UserWarning)
            verify(self.fixture(extra="LICENSE"))

    def test_non_executable_or_linked(self):
        for mode in (stat.S_IFREG | 0o644, stat.S_IFLNK | 0o755):
            with self.subTest(mode=mode), self.assertRaisesRegex(ValueError, "mode"):
                verify(self.fixture(mode=mode))

    def test_mismatched_architecture(self):
        with self.assertRaisesRegex(ValueError, "architecture"):
            verify(self.fixture(wrong="osx-arm64"))

    def test_changed_entry(self):
        with self.assertRaisesRegex(ValueError, "Content mismatch"):
            verify(self.fixture(corrupt="BoomRecompiled.dll"))

    def test_bad_zip_checksum(self):
        path = self.fixture()
        with path.open("ab") as stream:
            stream.write(b"changed")
        with self.assertRaisesRegex(ValueError, "checksum"):
            verify(path)

    def test_version(self):
        name = tool["package_name"]
        self.assertEqual(name("win-x64", "0.1.1"), "BoomRecompiled-0.1.1-win-x64.zip")
        for value in ("../test", "v1.0", "0.1", "0.1.1/other", "1.0.0\\extra", ""):
            with self.subTest(version=value), self.assertRaises(ValueError):
                name("linux-x64", value)

    def sources(self, *extra, rid="osx-arm64"):
        raw = io.BytesIO()
        names = [*tool["NOTICES"], *("src/Boom.Launcher/" + f for f in tool["FONTS"]),
                 ".github/workflows/checks.yml", "docs/start-here.md", "tools/build-macos.sh",
                 "precompile.ps1", "scripts/build-game.ps1", "Directory.Build.props", "config/games.json",
                 "src/Boom.Vulkan/runtime.c", "src/Boom.Vulkan/mac_shader.h",
                 *(f"src/{p}/{p}.csproj" for p in ("Boom.Ppc", "Boom.Cli")), *extra]
        with tarfile.open(fileobj=raw, mode="w") as archive:
            for name in names:
                data = name.encode()
                item = tarfile.TarInfo(name)
                item.mode = 0o755 if name.endswith(".sh") else 0o644
                item.size = len(data)
                archive.addfile(item, io.BytesIO(data))
        modes = tool["inventory"](rid, True)
        with patch("subprocess.run") as guard, patch("subprocess.check_output", return_value=raw.getvalue()):
            sources = tool["preview_sources"]("a"*40, rid, modes)
            guard.assert_called_once()
            self.assertTrue(guard.call_args.kwargs["check"])
        return modes, sources

    def test_preview_contents(self):
        modes, sources = self.sources()
        self.assertNotIn(".github/workflows/checks.yml", modes)
        self.assertNotIn("tools/build-macos.sh", modes)
        self.assertEqual(sources["START-HERE.txt"], b"docs/start-here.md")
        self.assertEqual(sources["Fonts/UiFont.png"], b"src/Boom.Launcher/Fonts/UiFont.png")
        self.assertNotIn("scripts/build-game.ps1", modes)
        for name in tool["LICENSES"]:
            self.assertEqual(sources["notices/" + name], name.encode())

    def test_platform_specific_files(self):
        for rid in HEADERS:
            modes, _ = self.sources(rid=rid)
            self.assertNotIn("precompile.ps1", modes)
            self.assertTrue(set(tool["DOTNET_NOTICES"]) <= modes.keys())
            self.assertEqual("Vulkan/NOTICES.txt" in modes, rid != "linux-x64")
            for target, group in (("win-x64", "WINDOWS_VULKAN"), ("osx-arm64", "MAC_VULKAN")):
                for name in tool[group]:
                    self.assertEqual(name in modes, rid == target, name)
            self.assertTrue(modes.keys().isdisjoint(("scripts/build.zip", "scripts/build-game.ps1",
                                                      "tools/build-macos.sh", "src/Boom.Vulkan/runtime.c")))
        with self.assertRaisesRegex(ValueError, "architecture"):
            tool["inspect_file"]("win-x64", "Vulkan/boom_gx2.dll", HEADERS["linux-x64"])

    def test_exclude_build_inputs(self):
        inputs = ("tools/prepare-ios-game.ps1", "src/Boom.Cli/Program.cs", "src/Boom.Wiiu.Runtime/Gpu/Gl.cs")
        for rid in HEADERS:
            modes, _ = self.sources(*inputs, rid=rid)
            self.assertTrue(modes.keys().isdisjoint((*inputs, "config/games.json", "README.md")))

    def test_portable_inventory(self):
        modes, _ = self.sources(rid="win-x64")
        self.assertEqual(set(modes), {
            "BoomRecompiled.exe", "START-HERE.txt", *tool["FONTS"], *tool["WINDOWS_VULKAN"],
            "Vulkan/NOTICES.txt", *tool["DOTNET_NOTICES"], *("notices/" + f for f in tool["LICENSES"]),
        })
        limit = tool["size_limit"]
        self.assertGreater(limit("BoomRecompiled.exe", True), 128 * 1024 * 1024)
        self.assertEqual(limit("BoomRecompiled.exe", False), tool["MAX_FILE"])
        self.assertEqual(limit("Vulkan/shaderc_shared.dll", True), tool["MAX_FILE"])

    def bundle(self, *, missing=None, extra=None, sdl=None, rid="win-x64"):
        target = "test/" + rid
        library = tool["TARGETS"][rid][1]
        satellite = "zh-Hant/Microsoft.CodeAnalysis.resources.dll"
        deps = {"runtimeTarget": {"name": target}, "targets": {target: {
            f"runtimepack.Microsoft.NETCore.App.Runtime.{rid}/11.0.0": {"runtime": {"System.Private.CoreLib.dll": {}}},
            "Microsoft.CodeAnalysis/5.0": {"resources": {satellite: {}}},
        }}}
        files = {name: (1, b"dummy") for name in tool["BUNDLE"] | {library, satellite, "System.Private.CoreLib.dll"}}
        files[library] = (2, HEADERS[sdl or rid])
        files["BoomRecompiled.deps.json"] = (3, json.dumps(deps).encode())
        files["BoomRecompiled.runtimeconfig.json"] = (4, b"{}")
        if missing:
            del files[missing]
        if extra:
            files[extra] = (1, b"extra")
        prefix = HEADERS[rid]
        if rid == "osx-arm64":
            prefix = prefix.ljust(16, b"\0") + struct.pack("<II", 1, 16) + bytes(8) + struct.pack("<II", 29, 16) + bytes(8)
        data = bytearray(prefix + bytes(8) + tool["BUNDLE_MARKER"])
        header = bytearray(struct.pack("<IIiB", 6, 0, len(files), 0) + bytes(40))
        for name, (kind, content) in files.items():
            header.extend(struct.pack("<QQQBB", len(data), len(content), 0, kind, len(name)) + name.encode())
            data.extend(content)
        struct.pack_into("<Q", data, len(prefix), len(data))
        data.extend(header)
        if rid == "osx-arm64":
            data.extend(bytes(-len(data) % 16))
            struct.pack_into("<II", data, 40, len(data), 12)
            data.extend(struct.pack(">III", 0xFADE0CC0, 12, 0))
        return bytes(data)

    def test_portable_bundle(self):
        inspect = tool["inspect_file"]
        host = ("win-x64", "BoomRecompiled.exe")
        data = self.bundle()
        inspect(*host, data, preview=True)
        for bad in (HEADERS["win-x64"], data[:-1], data + b"extra", self.bundle(sdl="linux-x64")):
            with self.assertRaises(ValueError):
                inspect(*host, bad, preview=True)
        for name in ("SDL3.dll", "ZstdSharp.dll", "SharpCompress.dll", "Boom.Compiler.dll", "Microsoft.CodeAnalysis.CSharp.dll",
                     "Boom.Ctr.Runtime.dll", "System.Private.CoreLib.dll"):
            with self.subTest(missing=name), self.assertRaises(ValueError):
                inspect(*host, self.bundle(missing=name), preview=True)
        for name in ("image.cci", "disc.key", "Game.dll", "gen/Game.dll", "../other"):
            with self.subTest(extra=name), self.assertRaises(ValueError):
                inspect(*host, self.bundle(extra=name), preview=True)

    def test_unix_bundles(self):
        inspect = tool["inspect_file"]
        for rid in ("linux-x64", "osx-arm64"):
            data = self.bundle(rid=rid)
            inspect(rid, "BoomRecompiled", data, preview=True)
            for bad in (data[:-1], data + b"x", self.bundle(rid=rid, sdl="win-x64"),
                        self.bundle(rid=rid, extra="image.cci"), self.bundle(rid=rid, missing="Boom.Compiler.dll")):
                with self.subTest(rid=rid), self.assertRaises(ValueError):
                    inspect(rid, "BoomRecompiled", bad, preview=True)

    @unittest.skipUnless(shutil.which("pwsh"), "requires PowerShell 7")
    @unittest.skipIf(any(os.getenv(k) for k in ("CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL")),
                     "the game preparation script is local only")
    def test_verification_only_disc(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            script = root / "scripts/build-game.ps1"
            script.parent.mkdir()
            shutil.copyfile(Path(__file__).resolve().parents[1] / "scripts" / script.name, script)
            image = root / "image.wux"
            data = b"test image"
            image.write_bytes(data)
            metadata = {"region": "EU", "productCode": "WUP-P-BSSP", "imageSize": len(data),
                        "imageSha256": hashlib.sha256(data).hexdigest()}
            (root / "config").mkdir()
            (root / "config/games.json").write_text(json.dumps(
                {"rol": {"assembly": "Test", "imageSize": len(data) + 1, "verifyOnly": [metadata]}}))
            command = ["pwsh", "-NoProfile", "-NonInteractive", "-File", str(script),
                       "-Game", "rol", "-Image", str(image)]
            result = subprocess.run([*command, "-VerifyOnly"], capture_output=True, check=True)
            self.assertIn(b"WUP-P-BSSP", result.stdout)
            result = subprocess.run(command, capture_output=True)
            self.assertNotEqual(0, result.returncode)
            self.assertIn(b"Playback is unavailable", result.stderr)
            image.write_bytes(data[::-1])
            result = subprocess.run([*command, "-VerifyOnly"], capture_output=True)
            self.assertNotEqual(0, result.returncode)
            self.assertIn(b"SHA-256 mismatch", result.stderr)
            self.assertFalse((root / "__work__").exists())

    @unittest.skipUnless(shutil.which("pwsh"), "requires PowerShell 7")
    @unittest.skipIf(any(os.getenv(k) for k in ("CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL")),
                     "the game preparation script is local only")
    def test_local_kit_extraction(self):
        # Exercise the extraction helper with plain text, without calling a compiler.
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp, "desktop preview")
            scripts = root / "scripts"
            scripts.mkdir(parents=True)
            script = scripts / "build-game.ps1"
            shutil.copyfile(Path(__file__).resolve().parents[1] / "scripts" / script.name, script)
            image = Path(tmp, "test.txt")
            data = b"synthetic input"
            image.write_bytes(data)
            profile = {"region": "US", "assembly": "Test", "imageSize": len(data),
                       "imageSha256": hashlib.sha256(data).hexdigest()}
            with zipfile.ZipFile(scripts / "build.zip", "w") as kit:
                kit.writestr("config/games.json", json.dumps({"sc": profile}))
                kit.writestr("src/Boom.Cli/Boom.Cli.csproj", "test")
            command = """
                $ErrorActionPreference = 'Stop'
                . './desktop preview/scripts/build-game.ps1' -Game sc -Image ./test.txt -VerifyOnly
                if (Test-Path './desktop preview/__work__') { throw 'Verification wrote files' }
                $first = Get-BuildSource
                if (!(Test-Path -LiteralPath "$first/src/Boom.Cli/Boom.Cli.csproj")) { throw 'Missing CLI' }
                if ((Get-BuildSource) -ne $first) { throw 'Cache not reused' }
            """
            subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", command], cwd=tmp, check=True)
            self.assertEqual(len(list((root / "__work__/build").iterdir())), 1)

    def test_preview_path_collision(self):
        for path in ("../outside", "BoomRecompiled", "BoomRecompiled.DLL", "start-here.txt", "a:b"):
            with self.subTest(path=path), self.assertRaises(ValueError):
                self.sources(path)

    def test_guard_stops_export(self):
        with patch("subprocess.run", side_effect=RuntimeError), patch("subprocess.check_output") as archive:
            with self.assertRaises(RuntimeError):
                tool["preview_sources"]("a"*40, "linux-x64", {})
            archive.assert_not_called()

    def test_incorrect_filename(self):
        path = self.fixture()
        renamed = path.with_name("renamed.zip")
        for ext in (".zip", ".manifest.json", ".zip.sha256"):
            path.with_suffix(ext).rename(renamed.with_suffix(ext))
        with self.assertRaisesRegex(ValueError, "name"):
            verify(renamed)


if __name__ == "__main__":
    unittest.main()

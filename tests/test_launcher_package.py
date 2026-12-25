"""Exercise the ZIP verifier using artificial headers and text only."""
import hashlib
import io
import json
import os
import runpy
import stat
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
                self.assertEqual(len(tool["inventory"](rid)), 17)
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

    def sources(self, *extra):
        raw = io.BytesIO()
        names = [*tool["NOTICES"], *("src/Boom.Launcher/" + f for f in tool["FONTS"]),
                 ".github/workflows/checks.yml", "docs/start-here.md", "tools/build-macos.sh", *extra]
        with tarfile.open(fileobj=raw, mode="w") as archive:
            for name in names:
                data = name.encode()
                item = tarfile.TarInfo(name)
                item.mode = 0o755 if name.endswith(".sh") else 0o644
                item.size = len(data)
                archive.addfile(item, io.BytesIO(data))
        modes = tool["inventory"]("osx-arm64")
        with patch("subprocess.run") as guard, patch("subprocess.check_output", return_value=raw.getvalue()):
            sources = tool["preview_sources"]("a"*40, modes)
            guard.assert_called_once()
            self.assertTrue(guard.call_args.kwargs["check"])
        return modes, sources

    def test_preview_contents(self):
        modes, sources = self.sources()
        self.assertNotIn(".github/workflows/checks.yml", modes)
        self.assertEqual(modes["tools/build-macos.sh"], stat.S_IFREG | 0o755)
        self.assertEqual(sources["START-HERE.txt"], sources["docs/start-here.md"])
        self.assertEqual(sources["Fonts/UiFont.png"], sources["src/Boom.Launcher/Fonts/UiFont.png"])

    def test_preview_path_collision(self):
        for path in ("../outside", "BoomRecompiled", "BoomRecompiled.DLL", "start-here.txt", "a:b"):
            with self.subTest(path=path), self.assertRaises(ValueError):
                self.sources(path)

    def test_guard_stops_export(self):
        with patch("subprocess.run", side_effect=RuntimeError), patch("subprocess.check_output") as archive:
            with self.assertRaises(RuntimeError):
                tool["preview_sources"]("a"*40, {})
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

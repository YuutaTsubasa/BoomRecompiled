"""Synthetic boundary tests. No disk images or extracted data required."""
import json
import runpy
import unittest
from pathlib import Path

guard = runpy.run_path(str(Path(__file__).resolve().parents[1] / "tools/check-source.py"))


class SourceGuard(unittest.TestCase):
    def test_launcher_images(self):
        for path, oid in guard["LAUNCHER_IMAGES"].items():
            guard["check_path"](path, "100644")
            guard["check_blob"](path, oid, b"")
            with self.assertRaisesRegex(ValueError, "launcher image"):
                guard["check_blob"](path, "changed", b"")
        for path in ("docs/images/other.png", "docs/images/gameplay.png", "docs/notice.png", "src/other.ico"):
            with self.assertRaises(ValueError):
                guard["check_path"](path, "100644")

    def test_local_mod_files(self):
        for path in ("Mods/Example/readme.md", "backup/mods/sample.cs", "first_load.wiiu.stream.md"):
            with self.subTest(path=path), self.assertRaises(ValueError):
                guard["check_path"](path, "100644")

    def test_ios_sources(self):
        prefix = "platforms/ios/"
        guard["check_path"](prefix + "Info.plist", "100644")
        for path in ("Other.plist", "profile.mobileprovision.md", "sign.p12.cs", "debug.ipa.h",
                     "key.pfx.cs", "Boom.app/Info.cs", "A.framework/a.h", "import.sha256.md"):
            with self.subTest(path=path), self.assertRaises(ValueError):
                guard["check_path"](prefix + path, "100644")

    def test_android_sources(self):
        prefix = "src/Boom.Android/"
        for path in ("BoomActivity.java", "ImportPicker.java", "AndroidManifest.xml"):
            guard["check_path"](prefix + path, "100644")
        for path in ("Other.java", "Other.xml", "debug.keystore.md", "signing.jks.cs", "app.apk.cs",
                     "payload.dex.md", "game.aab.md", "lib.so.h", "bundle.aar.md"):
            with self.subTest(path=path), self.assertRaises(ValueError):
                guard["check_path"](prefix + path, "100644")

    def test_title_layout(self):
        path = guard["LAYOUT"]
        guard["check_path"](path, "100644")
        with self.assertRaisesRegex(ValueError, "title layout"):
            guard["check_blob"](path, "", b"[]")

    def test_gpu_probes(self):
        path = "tests/metal/Readback.swift"
        guard["check_path"](path, "100644")
        with self.assertRaises(ValueError):
            guard["check_blob"](path, "", b"\x00\xff")
        for item in ("other.swift", "test.vert", "test.frag", "test.metal", "test.spv", "test.air", "test.metallib"):
            with self.subTest(item=item), self.assertRaises(ValueError):
                guard["check_path"]("tests/metal/" + item, "100644")

    def test_denied_paths(self):
        for path in ("private/demo.cs", "__work__/sc/gen/Program.cs", "src/Functions_004.cs",
                     "file.3DS.md", "save/slot.cs", "backup.disckey.cs", "key.bin",
                     "game.wux", "game.wua", "demo.rpx", "output.zip", "movie.bk2", "test.json"):
            with self.subTest(path=path), self.assertRaises(ValueError):
                guard["check_path"](path, "100644")
        for mode in ("120000", "160000"):
            with self.assertRaises(ValueError):
                guard["check_path"]("link.cs", mode)

    def test_disguised_files(self):
        for data in (b"X\0Y", b"\xff", b"// Generated from game code. Do not commit.",
                     b"namespace Boom.Generated;", b"1" * 32, b"A" * 200):
            with self.subTest(length=len(data)), self.assertRaises(ValueError):
                guard["check_blob"]("src/Test.cs", "", data)
        with self.assertRaises(ValueError):
            guard["check_blob"](guard["FONT"] + "UiFont.png", "changed", b"PNG")

    def test_source(self):
        guard["check_path"]("src/Example.cs", "100644")
        guard["check_blob"]("src/Example.cs", "", b"namespace Boom.Launcher;\n")

    def test_verification_only_discs(self):
        path = "config/games.json"
        profiles = json.loads((guard["ROOT"] / path).read_bytes())
        discs = profiles["rol"]["verifyOnly"]
        for update in ({"key": "example"}, {"imageSize": 0}, {"imageSha256": "invalid"},
                       {"region": "JP"}, {"productCode": "WUP-P-BSSE"}):
            with self.subTest(update=update), self.assertRaises(ValueError):
                guard["check_unplayable_discs"]([dict(discs[0], **update), discs[1]])

    def test_profiles_only_allow_metadata(self):
        path = "config/games.json"
        data = (guard["ROOT"] / path).read_bytes()
        guard["check_blob"](path, "", data)
        for field, value in (("region", "US"), ("key", "example"), ("buildVersion", True), ("buildVersion", 1)):
            obj = json.loads(data)
            obj["fi-eu"][field] = value
            with self.assertRaises(ValueError):
                guard["check_profiles"](json.dumps(obj))
        for field, value in (("entryPoints", ["00000002"]), ("key", "example"), ("entryPoints", ["payload"])):
            obj = json.loads(data)
            obj["sc"][field] = value
            with self.subTest(field=field), self.assertRaises(ValueError):
                guard["check_blob"](path, "", json.dumps(obj).encode())


if __name__ == "__main__":
    unittest.main()

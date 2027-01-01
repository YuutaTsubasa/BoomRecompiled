"""Offline tests using artificial assembly bytes and a tiny mock device archive."""
import hashlib
import os
from pathlib import Path
import plistlib
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import ios_preview as ios
import package_ios as pkg


class IosPreview(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.base = Path(temporary.name)
        self.ipa = self.base / "original.ipa"
        self.personal = self.base / "personal.ipa"
        self.info = dict(CFBundleIdentifier="org.boomrecompiled.preview",
                         CFBundleSupportedPlatforms=["iPhoneOS"], CFBundleExecutable="BoomRecompiled",
                         CFBundleShortVersionString="0.1.13", CFBundleVersion="113",
                         UIFileSharingEnabled=True, LSSupportsOpeningDocumentsInPlace=True)
        with zipfile.ZipFile(self.ipa, "x") as archive:
            archive.writestr(ios.PREFIX + "Info.plist", plistlib.dumps(self.info))
            executable = zipfile.ZipInfo(ios.PREFIX + "BoomRecompiled")
            executable.create_system = 3
            executable.external_attr = 0o100755 << 16
            archive.writestr(executable, b"test executable")
        (self.base / "ios-trust").mkdir()
        self.pins = {}
        for game, name in ios.GAMES.items():
            assembly = self.base / f"ios-import/Boom/{game}/gen/bin/Release/net11.0/{name}.dll"
            assembly.parent.mkdir(parents=True)
            data = ("local-only-" + game).encode()
            assembly.write_bytes(data)
            self.pins[game] = hashlib.sha256(data).hexdigest().upper()
            (self.base / f"ios-trust/{game}.sha256").write_text(self.pins[game], encoding="ascii")

    def personalize(self, games, checksum=None):
        expected = checksum or hashlib.sha256(self.ipa.read_bytes()).hexdigest()
        ios.personalize(self.ipa, expected, self.base, games, self.personal)

    def test_only_chosen_pins_added(self):
        before = self.ipa.read_bytes()
        self.personalize(["fi", "rol"])
        self.assertEqual(before, self.ipa.read_bytes())
        with zipfile.ZipFile(self.ipa) as src, zipfile.ZipFile(self.personal) as dst:
            self.assertEqual(src.namelist() + [ios.TRUST], dst.namelist())
            for name in src.namelist():
                self.assertEqual(src.read(name), dst.read(name))
                self.assertEqual(src.getinfo(name).external_attr, dst.getinfo(name).external_attr)
            self.assertEqual(plistlib.loads(dst.read(ios.TRUST)), {k: self.pins[k] for k in ("fi", "rol")})
        with self.assertRaises(FileExistsError):
            self.personalize(["sc"])

    def test_wrong_input_rejected(self):
        with self.assertRaises(ValueError):
            self.personalize(["sc"], "0" * 64)
        for ids in ([], ["sc", "sc"], ["../bad"]):
            with self.assertRaises(ValueError):
                self.personalize(ids)
        self.assertFalse(self.personal.exists())

    def test_changed_local_assembly_or_pin(self):
        for text in ("bad pin", self.pins["fi"]):
            (self.base / "ios-trust/sc.sha256").write_text(text, encoding="ascii")
            with self.assertRaises(ValueError):
                self.personalize(["sc"])

    def test_no_existing_trust(self):
        with zipfile.ZipFile(self.ipa, "a") as archive:
            archive.writestr(ios.TRUST, b"existing")
        with self.assertRaises(ValueError):
            self.personalize(["sc"])

    def test_ci_refused(self):
        with patch.dict(os.environ, CI="true"), self.assertRaises(ValueError):
            self.personalize(["sc"])

    def test_packaging_rejects_unexpected_contents(self):
        app = self.base / "BoomRecompiled.app"
        app.mkdir()
        (app / "BoomTrust.plist").write_bytes(b"private")
        with self.assertRaisesRegex(ValueError, "BoomTrust.plist"):
            pkg.collect(self.base)
        for name in ("embedded.mobileprovision", "BoomTrust.plist", "ShatteredCrystal.dll", "image.cci"):
            self.assertNotIn(name, pkg.INVENTORY)

    def test_compiler_size_exception_is_scoped_to_ready_to_run(self):
        native = "Frameworks/BoomRecompiled.r2r.framework/BoomRecompiled.r2r"
        mib = 1024 * 1024
        self.assertIn(native, pkg.EXECUTABLES)
        pkg.check_size(native, 84 * mib)
        with self.assertRaises(ValueError):
            pkg.check_size(native, 84 * mib + 1)
        for name in ("BoomRecompiled", "BoomRecompiled.r2r", "Microsoft.CodeAnalysis.dll"):
            pkg.check_size(name, 64 * mib)
            with self.assertRaises(ValueError):
                pkg.check_size(name, 64 * mib + 1)

    def test_device_checks(self):
        pkg.check_file("Info.plist", plistlib.dumps(self.info))
        self.info["CFBundleSupportedPlatforms"] = ["iPhoneSimulator"]
        with self.assertRaises(ValueError):
            pkg.check_file("Info.plist", plistlib.dumps(self.info))
        with self.assertRaises(ValueError):
            pkg.check_file("BoomRecompiled", b"unexpected CPU")


if __name__ == "__main__":
    unittest.main()

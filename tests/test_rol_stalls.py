"""Synthetic TV captures for the local story stall diagnostic."""
import runpy
import struct
import tempfile
import unittest
from pathlib import Path

review = runpy.run_path(str(Path(__file__).resolve().parents[1] / "tools/rol-stalls.py"))["review"]


class StallTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.batch = self.root / "step-00001.txt"
        self.batch.write_text("30 .\n40 . -1 0\n60 .\n", encoding="utf-8")
        self.lines = ["[story] applying step-00001.txt at 100"]
        for frame in (100, 160, 220):
            name = f"story-{frame:07}.bmp"
            with (self.root / name).open("wb") as f:
                f.write(b"BM" + bytes(8) + struct.pack("<IIiiHHI", 54, 40, 1280, -720, 1, 32, 0))
                f.truncate(54 + 1280 * 720 * 4)
            self.lines.append(f"[display] saved frame {frame} to {name}")
        self.lines.append("[gx2] swap 200 (4 draws this frame)")
        self.middle = self.root / "story-0000160.bmp"

    def scan(self):
        (self.root / "play.log").write_text("\n".join(self.lines), encoding="utf-8")
        return review(self.root)

    def test_ignores_hud_and_counts_motion_overlap(self):
        with self.middle.open("r+b") as f:
            f.seek(54 + 20 * 1280 * 4)
            f.write(b"X")
        self.assertEqual(self.scan(), [(100, 220, 3, 40, [4])])
        self.batch.write_text("100 .\n50 B", encoding="utf-8")
        self.assertEqual(self.scan(), [(100, 220, 3, 20, [4])])

    def test_moving_scene(self):
        with self.middle.open("r+b") as f:
            f.seek(54 + (170 * 1280 + 500) * 4)
            f.write(b"X")
        self.assertEqual(self.scan(), [])

    def test_idle_or_unknown_timing(self):
        for text in ("130 .", "130 . 0 0 1 0", "130 touch 0.4 0.2", "20 @movie\n100 B"):
            self.batch.write_text(text, encoding="utf-8")
            self.assertEqual(self.scan(), [])

    def test_does_not_span_loads(self):
        self.lines.insert(2, "[fs] open levels/example.wiiu.stream -> #1")
        self.lines.insert(4, "[thread] RenderLoadingThread returned 0x0")
        self.assertEqual(self.scan(), [])

    def test_incomplete_capture(self):
        self.middle.write_bytes(b"BM")
        with self.assertRaises(ValueError):
            self.scan()

    def test_requires_three_samples(self):
        self.lines.pop(2)
        self.assertEqual(self.scan(), [])

    def test_short_interval(self):
        self.lines[3] = self.lines[3].replace("220", "180")
        (self.root / "story-0000220.bmp").rename(self.root / "story-0000180.bmp")
        self.assertEqual(self.scan(), [])

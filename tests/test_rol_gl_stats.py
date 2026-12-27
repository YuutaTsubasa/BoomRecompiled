from contextlib import redirect_stdout
from io import StringIO
import runpy
import tempfile
from pathlib import Path
import unittest
from unittest.mock import patch

stats = runpy.run_path(str(Path(__file__).resolve().parents[1] / "tools/rol-gl-stats.py"))
frame_costs = stats["frame_costs"]


class GlTimingTests(unittest.TestCase):
    def test_group_builds_and_restores_by_frame(self):
        frames = frame_costs([
            "[gpu] GL frame=7 reused=False lookup_ms=1.250 build_ms=5.100\n",
            "[gpu] matched a prelinked effect\n",
            "[gpu] GL frame=7 reused=True lookup_ms=0.250 build_ms=0.000\n",
            "[gpu] GL frame=9 reused=True lookup_ms=3.000 build_ms=0.000\n",
            "[gpu] GL frame=7 reused=False lookup_ms=0.500 build_ms=1.000\n",
        ])
        self.assertEqual(frames, {7: [1, 2, 2.0, 6.1], 9: [1, 0, 3.0, 0.0]})

    def test_no_usable_data(self):
        self.assertEqual(frame_costs(["[story] stopped at 500"]), {})
        with self.assertRaises(ValueError):
            frame_costs(["[gpu] GL frame=11 reused=True lookup_ms="])

    def test_inclusive_range_totals_include_rows_beyond_top_ten(self):
        output = StringIO()
        with tempfile.TemporaryDirectory() as folder:
            lines = [f"[gpu] GL frame={n} reused=False lookup_ms=1.0 build_ms={n}.0\n"
                     for n in range(1, 14)]
            (Path(folder) / "play.log").write_text("".join(lines), encoding="utf-8")
            with patch("sys.argv", ["stats", folder, "--first", "2", "--last", "12"]), redirect_stdout(output):
                stats["main"]()
        report = output.getvalue().splitlines()
        self.assertEqual([int(row.split()[0]) for row in report[1:-1]], list(range(12, 2, -1)))
        self.assertEqual(report[-1].split(), ["Total", "0", "11", "11.000", "77.000"])

"""Synthetic evidence checks, no game or GPU required."""
import runpy
import unittest
from pathlib import Path

compare = runpy.run_path(str(Path(__file__).resolve().parents[1] / "tools/rol-replay.py"))["compare"]


def frame(n, reads=1, buttons="A", cpu="B", stack="-", heroes="-", draws=4):
    return f"[replay-v1] {n} {reads} {buttons * 64} {cpu * 64} {stack} {heroes} {draws}\n"


def run(*rows):
    return ["[boot] start\n", *rows, f"[story] stopped at {len(rows)}\n"]


class ReplayTests(unittest.TestCase):
    def test_equal(self):
        pair = run(frame(1, reads=0), frame(2))
        self.assertEqual(compare(pair, pair), (2, {}))

    def test_first_difference_per_field(self):
        a = run(frame(1), frame(2), frame(3))
        b = run(frame(1, cpu="C"), frame(2, cpu="D", heroes="A" * 64),
                frame(3, reads=2, buttons="F", draws=7, stack="B" * 64))
        self.assertEqual(compare(a, b), (3, {
            "CPU": 1, "heroes": 2, "controller reads": 3, "stack": 3, "read count": 3, "draw count": 3
        }))

    def test_different_lengths(self):
        self.assertEqual(compare(run(frame(1)), run(frame(1), frame(2))), (1, {"length": 2}))

    def test_incomplete_or_spliced(self):
        valid = run(frame(1))
        for evidence in ([], run(), run(frame(1, reads=0)), valid[:-1], run(frame(2)),
                         run(frame(1), frame(1)), run(frame(1), frame(3)), valid + valid,
                         valid + ["[fatal] bad"], run("[replay-v1] 1 2 xyz"),
                         [frame(1, cpu="D"), "[story] stopped at 2"]):
            with self.subTest(evidence=evidence), self.assertRaises(ValueError):
                compare(valid, evidence)


if __name__ == "__main__":
    unittest.main()

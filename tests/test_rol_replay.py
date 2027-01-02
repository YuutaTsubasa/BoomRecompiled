"""Synthetic evidence checks, no game or GPU required."""
import runpy
import unittest
from pathlib import Path

replay = runpy.run_path(str(Path(__file__).resolve().parents[1] / "tools/rol-replay.py"))
compare = replay["compare"]
lan_summary = replay["lan_summary"]


def frame(n, reads=1, buttons="A", cpu="B", stack="-", heroes="-", draws=4):
    return f"[replay-v1] {n} {reads} {buttons * 64} {cpu * 64} {stack} {heroes} {draws}\n"


def run(*rows):
    return ["[boot] start\n", *rows, f"[story] stopped at {len(rows)}\n"]


class ReplayTests(unittest.TestCase):
    def test_lan(self):
        first = "[lan-v1] 1 reads=match draws=match heroes=unavailable coop=neither pair=" + "A" * 64
        end = "[lan-v1] 2 reads=different draws=match heroes=one-sided coop=both pair=stop"
        inputs, digest, totals, starts = lan_summary(run(first, end))
        aligned = [first, "[lan-arrival] swap=10 tick=2", end, "[story] stopped at 2"]
        self.assertEqual(lan_summary(aligned), (inputs, digest, totals, starts))
        self.assertEqual(inputs, 1)
        self.assertEqual(len(digest), 64)
        self.assertEqual(totals["heroes=match"], 0)
        self.assertEqual(starts["reads=different"], 2)
        for rows in (run(first), run(end), run(first, first), run(first, end, end),
                     run(first, end) + ["[fatal] bad"], [first, end]):
            with self.subTest(rows=rows), self.assertRaises(ValueError):
                lan_summary(rows)

    def test_resume_reporting(self):
        report = replay["resume_summary"]
        pose = "[pose-v1] 9 - 6:1,2,3:1 - -"
        world = "[tails-v1] 9 world 6:1,2,3:1 0 1.5"
        self.assertIsNone(report([pose]))
        rows = [pose, world, "[resume-v1] 8 late extra=1", "[tails-v1] 8 system -"]
        self.assertIn("8 late extra=1", report(rows))
        self.assertIn("9 advancing extra=3", report(["[resume-v1] 9 advancing extra=3"]))
        original = report([world]).split("world ")[1].split(",")[0]
        delayed = report([world.replace("9 world", "10 world")]).split("world ")[1].split(",")[0]
        self.assertNotEqual(original, delayed)
        self.assertEqual(original.split("/")[1], delayed.split("/")[1])
        self.assertIn("system 0 (1 missing)", report(rows))
        self.assertEqual(report(rows, (9, 10)), report([pose, world]))
        self.assertEqual(report(rows), report([s.replace("6:", "7:") for s in rows]))
        self.assertNotEqual(report(rows), report([s.replace("1,2,3", "1,2,4") for s in rows]))
        for line in ("[resume-v1] 8 late extra=-1", "[tails-v1] 8 unknown -"):
            with self.assertRaises(ValueError):
                report([line])

    def test_compare_companion_phases(self):
        report = replay["resume_summary"]
        rows = ["[pose-v1] 6 5:1,2,3:1 6:4,5,6:0 - -",
                "[sonic-v1] 6 world 5:1,2,3:1 68 7.5",
                "[tails-v1] 6 world 6:4,5,6:0 68 7.5"]
        tails, sonic = report(rows).splitlines()
        self.assertIn("Sonic position", sonic)
        self.assertIn("Tails position", tails)
        self.assertNotIn("Sonic", report(rows[::2]))
        changed = report([rows[0].replace("1,2,3", "1,2,4"), *rows[1:]]).splitlines()
        self.assertEqual(tails, changed[0])
        self.assertNotEqual(sonic, changed[1])
        self.assertEqual(sonic.partition("swap")[0], changed[1].partition("swap")[0])
        self.assertEqual(report(rows), report([r.replace("5:1,", "9:1,") for r in rows]))
        self.assertIn("world 0 (1 missing)", report(["[sonic-v1] 6 world -"]))
        with self.assertRaises(ValueError):
            report(["[sonic-v1] 6 swap -"])

    def test_advancing_world_ignores_only_frozen_calls(self):
        report = replay["resume_summary"]
        active = "[sonic-v1] 9 world 3:2,3,4:1 1 5"
        frozen = "[sonic-v1] 9 world 3:1,3,4:1 1 5"
        clock = "[clock-v1] 9 0 0 0 0 2 2 2 1 "
        both = report([frozen, active, clock + "w415=0,m=0,w415=0.033"])
        one = report([active, clock + "w415=0.033"])
        self.assertIn("world 2", both)
        self.assertIn("advancing 1", both)
        self.assertEqual(both.partition("advancing ")[2], one.partition("advancing ")[2])
        with self.assertRaises(ValueError):
            report([active, clock + "w415=0,w415=0.033"])
        with self.assertRaises(ValueError):
            report([active, clock.replace("9 ", "10 ") + "w415=0.033"])

    def test_ring_reporting(self):
        report = replay["ring_summary"]
        self.assertIsNone(report([]))
        rows = ["[rings-v1] tick=1 host=- guest=0", "[rings-v1] tick=2 host=4 guest=5",
                "[rings-v1] tick=2 applied=4", "[rings-v1] tick=3 host=4 guest=4"]
        self.assertIn("first tick 2, local corrections 1", report(rows))
        self.assertIn("host=4 guest=4", report(rows))
        self.assertIn("first tick 2, local corrections 0", report(rows[:2]))
        with self.assertRaises(ValueError):
            report(["[rings-v1] tick=2 incomplete"])

    def test_pickup_reporting(self):
        summary = replay["pickup_summary"]
        self.assertIsNone(summary(["[rings-v1] tick=3 applied=2"]))
        pose = "[pose-v1] 2" + " 6:1,2,3:1" * 4
        rows = [pose, "[pose-v1] 3 - - - -", "[pickup-v1] 2 placed 7:1,2,3 6 3 0 0 0 0 -",
                "[pickup-v1] 3 placed 7:1,2,3 6 1 0 1 0 1 -", "[pickup-v1] 3 spawned 8:1,2,3 6 1 0 1 1 2 -",
                "[pickup-v1] 3 spawned 8:1,2,3 6 1 1 1 - - -"]
        for field in ("Complete poses 1/2", "Attractions 1 (first 2)", "consumed 2 (first 3)",
                      "peak per tick 2", "observed stat delta 2", "unknown deltas 1", "Pending attractions 0", "unmatched pickups 1"):
            self.assertIn(field, summary(rows))
        self.assertIn("Pending attractions 1", summary(rows[:3]))
        self.assertIn("unknown IDs 1", summary([rows[2].replace("7:1,2,3", "-")]))
        self.assertNotEqual(summary(rows), summary([pose.replace("2,3", "2,4"), *rows[1:]]))
        with self.assertRaises(ValueError):
            summary(["[pickup-v1] 2 placed"])

    def test_clock_window(self):
        summary = replay["clock_summary"]
        rows = ["[clock-v1] 11 2 4 0.1 0.2 1 1 1 1 w3=0.1",
                "[clock-v1] 12 2.1 4.2 0.1 0.2 1 1 1 1 w3=0.04,w3=0.06,m=0.1",
                "[clock-v1] 13 2.1 4.4 0 0.2 1 1 0 0 -"]
        self.assertIsNone(summary([]))
        for field in ("2 intervals", "Game elapsed 0.100000s", "UI elapsed 0.400000s", "w3=2 (0.100000s)",
                      "game dt sum 0.100000s", "real dt sum 0.400000s", "System 2"):
            self.assertIn(field, summary(rows))
        self.assertIn("Game elapsed 0.000000s", summary(rows, [12, 13]))
        for invalid in ([], rows[1:], rows[::2], rows + rows, [rows[0], rows[1].replace("0.04", "nan"), rows[2]]):
            with self.assertRaises(ValueError):
                summary(invalid, [11, 13])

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

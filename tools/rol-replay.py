"""Compare complete, local Rise of Lyric --replay-probe traces."""
import argparse
import re
import sys
from itertools import zip_longest
from pathlib import Path

HASH = r"[0-9A-F]{64}"
SAMPLE = re.compile(rf"\[replay-v1\] (\d+) (\d+) ({HASH}) ({HASH}) ({HASH}|-) ({HASH}|-) (\d+)")
STOP = re.compile(r"\[story\] stopped at (\d+)")
FIELDS = ("read count", "controller reads", "CPU", "stack", "heroes", "draw count")


def samples(lines):
    frame = reads = 0
    stopped = False
    for line in lines:
        line = line.rstrip("\r\n")
        if line.startswith(("[fatal]", "[story] failed", "[story] rejected")):
            raise ValueError("failed route")
        if line.startswith("[story] stopped"):
            stop = STOP.fullmatch(line)
            if stopped or not stop or int(stop[1]) != frame:
                raise ValueError(f"invalid stop after frame {frame}")
            stopped = True
        if not line.startswith("[replay"):
            continue
        sample = SAMPLE.fullmatch(line)
        if stopped or not sample or int(sample[1]) != frame + 1:
            raise ValueError(f"malformed or out-of-order sample after frame {frame}")
        frame += 1
        reads += int(sample[2])
        yield sample.groups()[1:]
    if not frame or not stopped or not reads:
        raise ValueError("need a complete --replay-probe run with controller reads and a clean stop")


def compare(first, second):
    """Scan through both stops even when an early difference was found."""
    differences = {}
    count = 0
    for n, (a, b) in enumerate(zip_longest(samples(first), samples(second)), 1):
        if a is None or b is None:
            differences.setdefault("length", n)
            continue
        count += 1
        for field, left, right in zip(FIELDS, a, b):
            if left != right:
                differences.setdefault(field, n)
    return count, differences


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("first", type=Path)
    parser.add_argument("second", type=Path)
    args = parser.parse_args()
    try:
        left, right = (folder / "play.log" for folder in (args.first, args.second))
        if left.samefile(right):
            raise ValueError("use two distinct runs")
        with left.open(encoding="utf-8-sig") as a, right.open(encoding="utf-8-sig") as b:
            count, differences = compare(a, b)
    except (ValueError, OSError) as error:
        print(f"Incomplete evidence: {error}", file=sys.stderr)
        return 2
    print(f"Compared {count} common swaps. This probe samples partial state.")
    for field, frame in sorted(differences.items(), key=lambda entry: entry[1]):
        print(f"First {field} difference at frame {frame}")
    if differences:
        return 1
    print("All recorded fields match. Snapshot restore remains untested.")
    return 0


if __name__ == "__main__":
    sys.exit(main())

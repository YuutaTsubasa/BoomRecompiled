"""Rank on-demand OpenGL program work in a local Rise of Lyric story run."""
import argparse
from pathlib import Path
import re

PREFIX = "[gpu] GL frame="
SAMPLE = re.compile(r"([1-9]\d*) reused=(True|False) lookup_ms=(\d+\.\d+) build_ms=(\d+\.\d+)")


def frame_costs(lines):
    frames = {}
    for line in lines:
        if not line.startswith(PREFIX):
            continue
        match = SAMPLE.fullmatch(line[len(PREFIX):].rstrip())
        if not match:
            raise ValueError("Malformed OpenGL timing sample")
        frame, reused, lookup, build = match.groups()
        row = frames.setdefault(int(frame), [0, 0, 0.0, 0.0])
        row[0] += reused == "True"
        row[1] += reused == "False"
        row[2] += float(lookup)
        row[3] += float(build)
    return frames


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--first", type=int, default=1)
    parser.add_argument("--last", type=int)
    args = parser.parse_args()
    try:
        with (args.folder / "play.log").open(encoding="utf-8", errors="replace") as source:
            frames = frame_costs(source)
    except (OSError, ValueError) as exc:
        parser.error(str(exc))
    rows = [(n, *row) for n, row in frames.items()
            if n >= args.first and (args.last is None or n <= args.last)]
    if not rows:
        parser.error("No OpenGL timing samples in this range")
    rows.sort(key=lambda row: row[3] + row[4], reverse=True)
    print("Frame    Reused   Builds   Lookup ms   Build ms")
    for n, hits, misses, lookup, build in rows[:10]:
        print(f"{n:5d} {hits:9d} {misses:8d} {lookup:11.3f} {build:10.3f}")
    _, hits, misses, lookup, build = map(sum, zip(*rows))
    print(f"Total {hits:9d} {misses:8d} {lookup:11.3f} {build:10.3f}")


if __name__ == "__main__":
    main()

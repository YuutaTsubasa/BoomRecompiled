"""Find repeated TV samples during movement in a local Rise of Lyric run."""
import argparse
import re
import struct
from pathlib import Path

CAPTURE = re.compile(r"\[display\] saved frame (\d+) to (story-\d+\.bmp)")
APPLY = re.compile(r"\[story\] applying (step-\d+\.txt) at (\d+)")
SWAP = re.compile(r"\[gx2\] swap (\d+) \((\d+) draws this frame\)")
MIN_SAMPLES = 3
MIN_SPAN = 90


def sample(path):
    """Sample twelve horizontal strips away from the HUD and subtitles."""
    with path.open("rb") as source:
        header = source.read(54)
        if len(header) != 54 or header[:2] != b"BM":
            raise ValueError(f"Invalid capture: {path.name}")
        offset, dib, width, height, planes, bits, compression = struct.unpack_from("<IIiiHHI", header, 10)
        if (offset, dib, width, height, planes, bits, compression) != (54, 40, 1280, -720, 1, 32, 0):
            raise ValueError(f"Unexpected TV format: {path.name}")
        if path.stat().st_size != offset + width * -height * 4:
            raise ValueError(f"Incomplete capture: {path.name}")
        data = bytearray()
        for y in range(170, 570, 35):
            source.seek(offset + 4 * (y * width + 180))
            data.extend(source.read(920 * 4))
        return data


def motions(path, start):
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        fields = line.split()
        if not fields or line.lstrip().startswith("#"):
            continue
        if len(fields) < 2:
            raise ValueError(f"Invalid step: {path.name}")
        if fields[1].startswith("@"):
            return  # Later actions in this batch have unknown start times.
        end = start + int(fields[0])
        if fields[1] != "touch":
            jump = "B" in fields[1].upper().split(",")
            if jump or (len(fields) >= 4 and any(float(v) for v in fields[2:4])):
                yield start, end
        start = end


def read_run(folder):
    inputs, draws, frames = [], [], []
    loading = False
    scene = 0
    with (folder / "play.log").open(encoding="utf-8", errors="replace") as log:
        for line in log:
            line = line.rstrip()
            if line.startswith("[fs] open ") and "levels/" in line and ".wiiu.stream -> #" in line:
                loading = True
                scene += 1
            elif line == "[thread] RenderLoadingThread returned 0x0":
                loading = False
            elif match := APPLY.fullmatch(line):
                inputs.extend(motions(folder / match[1], int(match[2])))
            elif match := SWAP.fullmatch(line):
                draws.append((int(match[1]), int(match[2])))
            elif not loading and (match := CAPTURE.fullmatch(line)):
                frame = int(match[1])
                if match[2] != f"story-{frame:07}.bmp" or (frames and frame <= frames[-1][1]):
                    raise ValueError(f"Invalid capture sequence at {frame}")
                frames.append((scene, frame, folder / match[2]))
    if not frames:
        raise ValueError("No TV captures outside loading")
    return frames, inputs, draws


def review(folder):
    frames, inputs, draws = read_run(folder)
    previous = None
    count = 0
    first = last = 0
    result = []

    def record():
        if count < MIN_SAMPLES or last - first < MIN_SPAN:
            return
        active = sum(max(0, min(last, end) - max(first, start)) for start, end in inputs)
        if active:
            samples = [n for t, n in draws if first <= t <= last]
            result.append((first, last, count, active, samples))

    for scene, frame, path in frames:
        current = scene, sample(path)
        if current != previous:
            record()
            count = 0
            first = frame
            previous = current
        count += 1
        last = frame
    record()
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    args = parser.parse_args()
    try:
        findings = review(args.folder)
    except (OSError, ValueError) as error:
        parser.error(str(error))
    for first, last, count, active, draws in findings:
        print(f"Review {first}..{last}  samples={count}  input_frames={active}  draws={draws}")
    if findings:
        raise SystemExit(1)
    print("No matching static intervals in the available TV samples.")


if __name__ == "__main__":
    main()

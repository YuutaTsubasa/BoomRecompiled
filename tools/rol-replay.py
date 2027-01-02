"""Compare complete, local Rise of Lyric --replay-probe traces."""
import argparse
import hashlib
import math
from collections import Counter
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


LAN = re.compile(rf"\[lan-v1\] (\d+) reads=(match|different) draws=(match|different) "
                 rf"heroes=(unavailable|one-sided|match|different) coop=(neither|one-sided|both) pair=({HASH}|stop)")


RINGS = re.compile(r"\[rings-v1\] tick=(\d+) (?:host=(\d+|-) guest=(\d+|-)|applied=(\d+))")


def ring_summary(lines):
    """Report observed differences separately from local guest corrections."""
    first = last = None
    rows = applied = 0
    for line in lines:
        if not line.startswith("[rings-v1]"):
            continue
        row = RINGS.fullmatch(line.rstrip("\r\n"))
        if not row:
            raise ValueError("invalid ring observation")
        tick, host, guest, correction = row.groups()
        if correction is not None:
            applied += 1
            continue
        last = (host, guest)
        if "-" not in last and host != guest:
            first = first or tick
            rows += 1
    if last is None:
        return None
    return (f"Total Rings Collected, last pre-correction sample host={last[0]} guest={last[1]}. "
            f"Different observed rows {rows}, first tick {first or '-'}, local corrections {applied}.")


def pickup_summary(lines):
    """Summarize locally. Phase 3 starts attraction and does not award a ring."""
    poses = complete = contacts = taken = gains = unknown = 0
    first_contact = first_taken = None
    times, pending = Counter(), Counter()
    unmatched = unidentified = 0
    positions, events = hashlib.sha256(), hashlib.sha256()
    for line in lines:
        if line.startswith("[pose-v1] "):
            _, tick, *heroes = line.split()
            if len(heroes) != 4 or not tick.isdecimal():
                raise ValueError("invalid pose sample")
            poses += 1
            if all("," in hero for hero in heroes):
                complete += 1
                positions.update((tick + " " + " ".join(hero.partition(":")[2] for hero in heroes) + "\n").encode())
        if not line.startswith("[pickup-v1] "):
            continue
        _, tick, kind, ring, collector, phase, before, after, start, end, source = line.split()
        if kind not in ("placed", "spawned") or not tick.isdecimal():
            raise ValueError("invalid pickup event")
        key = kind, ring.partition(":")[0]
        if phase == "3":
            if ring != "-":
                pending[key] += 1
            else:
                unidentified += 1
            first_contact = first_contact or tick
            contacts += 1
        if (before, after) == ("0", "1"):
            first_taken = first_taken or tick
            taken += 1
            times[tick] += 1
            if ring == "-":
                unidentified += 1
            elif pending[key]:
                pending[key] -= 1
            else:
                unmatched += 1
        if "-" in (start, end):
            unknown += 1
        else:
            gains += int(end) - int(start)
        events.update(f"{tick} {kind} {ring} {collector} {phase} {before} {after} {source}\n".encode())
    if not poses and not contacts and not taken:
        return None
    return (f"Complete poses {complete}/{poses}, SHA-256 {positions.hexdigest() if complete else '-'}. "
            f"Attractions {contacts} (first {first_contact or '-'}), consumed {taken} (first {first_taken or '-'}), "
            f"peak per tick {max(times.values(), default=0)}, observed stat delta {gains}, unknown deltas {unknown}. "
            f"Pending attractions {pending.total()}, unmatched pickups {unmatched}, unknown IDs {unidentified}. "
            f"Local event SHA-256 {events.hexdigest() if contacts or taken else '-'}.")


def clock_summary(lines, window=None):
    '''Compare the same presentation intervals using local measurements.'''
    first = last = previous = None
    calls, seconds = Counter(), Counter()
    game_delta = real_delta = 0.0
    intervals = 0
    for line in lines:
        if not line.startswith("[clock-v1]"):
            continue
        _, tick, game, ui, delta, real, system, update, pre, hero, steps = line.split()
        tick = int(tick)
        if window and not window[0] <= tick <= window[1]:
            continue
        if previous is not None and tick != previous + 1:
            raise ValueError("nonconsecutive clock samples")
        previous = tick
        current = tuple(map(float, (game, ui, delta, real)))
        if not all(map(math.isfinite, current)):
            raise ValueError("nonfinite clock sample")
        if first is None:
            first = (tick, *current[:2])
            continue
        last = (tick, *current[:2])
        intervals += 1
        game_delta += current[2]
        real_delta += current[3]
        for key, number in zip(("system", "game", "pre", "hero"), (system, update, pre, hero)):
            if not number.isdecimal():
                raise ValueError("invalid update count")
            calls[key] += int(number)
        for step in steps.split(",") if steps != "-" else ():
            key, value = step.split("=")
            dt = float(value)
            if not re.fullmatch(r"w\d+|m|s", key) or not math.isfinite(dt):
                raise ValueError("invalid step")
            calls[key] += 1
            seconds[key] += dt
    if first is None and not window:
        return None
    if not last or (window and (first[0], last[0]) != tuple(window)):
        raise ValueError("need complete clock coverage for the selected interval")
    details = ", ".join(f"{key}={calls[key]} ({seconds[key]:.6f}s)" for key in sorted(seconds))
    return (f"Clock {first[0]}..{last[0]} ({intervals} intervals). "
            f"Game elapsed {last[1]-first[1]:.6f}s, UI elapsed {last[2]-first[2]:.6f}s. "
            f"Sampled game dt sum {game_delta:.6f}s, real dt sum {real_delta:.6f}s. "
            f"System {calls['system']}, game {calls['game']}, pre-update {calls['pre']}, "
            f"Sonic pre-physics {calls['hero']}. Steps {details or '-'}.")


def resume_summary(lines, window=None):
    """Separate pause recovery swaps from logical inputs and compare Tails at each phase."""
    phases = ("system", "state", "pre", "world", "swap")
    digests = {phase: hashlib.sha256() for phase in phases}
    ordered = {phase: hashlib.sha256() for phase in phases}
    samples, missing = Counter(), Counter()
    resumes = []
    for line in lines:
        if not line.startswith(("[resume-v1]", "[tails-v1]", "[pose-v1]")):
            continue
        tag, tick, *fields = line.split()
        if not tick.isdecimal():
            raise ValueError("invalid resume sample tick")
        if window and not window[0] <= int(tick) <= window[1]:
            continue
        if tag == "[resume-v1]":
            role, extra = fields
            if role not in ("early", "late", "together") or not re.fullmatch(r"extra=\d+", extra):
                raise ValueError("invalid resume record")
            resumes.append(f"{tick} {role} {extra}")
            continue
        if tag == "[pose-v1]":
            _, pose, _, _ = fields
            phase = "swap"
        else:
            phase, pose, *motion = fields
            if phase not in phases[:-1] or len(motion) != (0 if pose == "-" else 2):
                raise ValueError("invalid Tails phase sample")
        if "," not in pose:
            missing[phase] += 1
            continue
        samples[phase] += 1
        observation = pose.partition(":")[2]
        digests[phase].update(f"{tick} {observation}\n".encode())
        ordered[phase].update(f"{observation}\n".encode())
    if not resumes and not any(samples[k] or missing[k] for k in phases[:-1]):
        return None
    stats = ", ".join(f"{k} {samples[k]} ({missing[k]} missing) {digests[k].hexdigest()[:16]}/{ordered[k].hexdigest()[:16]}"
                      for k in phases)
    return f"Resume {', '.join(resumes) or '-'}. Tails position and ground by tick/in order (SHA-256 prefixes) {stats}."


def lan_summary(lines):
    """Validate paired exchanges locally without collecting either peer's replay log."""
    count = 0
    totals, first = Counter(), {}
    digest = hashlib.sha256()
    ended = stopped = False
    for line in lines:
        line = line.rstrip("\r\n")
        if line.startswith(("[fatal]", "[story] failed", "[story] rejected")):
            raise ValueError("failed route")
        if line.startswith("[story] stopped"):
            stop = STOP.fullmatch(line)
            if stopped or not ended or not stop or int(stop[1]) != count:
                raise ValueError("invalid LAN stop")
            stopped = True
        if line.startswith("[lan-arrival] "):
            continue
        if not line.startswith("[lan-"):
            continue
        record = LAN.fullmatch(line)
        if ended or not record or int(record[1]) != count + 1:
            raise ValueError(f"invalid LAN exchange after {count}")
        count += 1
        ended = record[6] == "stop"
        if not ended:
            digest.update(bytes.fromhex(record[6]))
        for name, value in zip(("reads", "draws", "heroes", "coop"), record.groups()[1:5]):
            field = f"{name}={value}"
            totals[field] += 1
            first.setdefault(field, count)
    if not stopped or count < 2:
        raise ValueError("missing paired inputs or clean LAN stop")
    return count - 1, digest.hexdigest(), totals, first


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("first", type=Path)
    parser.add_argument("second", type=Path, nargs="?")
    parser.add_argument("--lan", action="store_true", help="Summarize one local paired run")
    parser.add_argument("--clock-window", nargs=2, type=int, metavar=("START", "END"),
                        help="Measure clock changes after START through END with --lan")
    args = parser.parse_args()
    if args.clock_window and (not args.lan or args.clock_window[0] >= args.clock_window[1]):
        parser.error("use --lan with an increasing --clock-window START END")
    if args.lan == bool(args.second):
        parser.error("pass --lan and one run, or two local runs")
    try:
        if args.lan:
            with (args.first / "play.log").open(encoding="utf-8-sig") as log:
                count, digest, totals, first = lan_summary(log)
                log.seek(0)
                rings = ring_summary(log)
                log.seek(0)
                pickups = pickup_summary(log)
                log.seek(0)
                clock = clock_summary(log, args.clock_window)
                log.seek(0)
                resume = resume_summary(log, args.clock_window)
            print(f"{count} input pairs, SHA-256 {digest}")
            for field in sorted(totals):
                print(f"{field} on {totals[field]} exchanges, first at {first[field]}")
            if rings:
                print(rings)
            if pickups:
                print(pickups)
            if clock:
                print(clock)
            if resume:
                print(resume)
            print("Includes the final stop observation. Matching input pairs do not prove simulation sync.")
            return 0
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

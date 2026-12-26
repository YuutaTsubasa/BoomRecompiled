"""Run a local, muted Wii U input route. No game data belongs in this tree."""
import argparse
import datetime
import json
import os
import re
from pathlib import Path
import shutil
import subprocess
import tempfile

WORK = Path(__file__).resolve().parents[1] / "__work__"


def plan(text):
    batches = []
    current = []
    for line in text.splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        if line == "---":
            if not current:
                raise ValueError("Empty batch")
            batches.append(current)
            current = []
        else:
            if line == "stop":
                raise ValueError("Stop is reserved for the runner")
            current.append(line)
    if not current:
        raise ValueError("Missing last batch")
    return batches + [current]


def submit(folder, lines):
    # Publish a complete batch. The game will never see a partially written line.
    index = len(list(folder.glob("step-*.txt"))) + 1
    path = folder / f"step-{index:05}.txt"
    with tempfile.NamedTemporaryFile(dir=folder, mode="w", encoding="utf-8", delete=False) as f:
        f.write("\n".join(lines) + "\n")
    os.rename(f.name, path)
    return path.name


def play(args):
    root = args.app.resolve().parent / "__work__"
    files = json.loads((args.binding or root / "launcher/rol.json").read_text(encoding="utf-8-sig"))
    rpx = root / "rol/portable-v2/code/WiiULauncher.rpx"
    if not rpx.is_file() or not args.app.is_file():
        raise ValueError("Prepare the game in this portable launcher first.")
    batches = plan(args.route.read_text(encoding="utf-8-sig"))
    WORK.mkdir(exist_ok=True)
    prefix = datetime.date.today().isoformat() + "-story-"
    folder = Path(tempfile.mkdtemp(prefix=prefix, dir=WORK))
    print(folder, flush=True)
    if args.resume:
        save = folder / "save"
        save.mkdir()
        shutil.copyfile(args.resume / "save/game_01.sav", save / "game_01.sav")
    for lines in batches:
        submit(folder, lines)
    if not args.interactive:
        submit(folder, ["stop"])
    cmd = [str(args.app.resolve()), "--run-local", "rol", "--rpx", str(rpx),
           "--wux", files["Image"], "--disc-key", files["DiscKey"], "--common-key", files["CommonKey"],
           "--main-menu", "--headless", "--layout", "Single", "--step-input", "--log", "play.log"]
    if args.vulkan:
        cmd.append("--vulkan-wiiu")
    env = dict(os.environ, SDL_AUDIO_DRIVER="dummy", SDL_AUDIODRIVER="dummy")
    env.pop("BOOM_LAUNCHER_HWND", None)
    flags = subprocess.CREATE_NO_WINDOW | subprocess.BELOW_NORMAL_PRIORITY_CLASS if os.name == "nt" else 0
    with (folder / "stderr.log").open("wb") as err:
        proc = subprocess.Popen(cmd, cwd=folder, env=env, stdin=subprocess.DEVNULL,
                                stdout=subprocess.DEVNULL, stderr=err, creationflags=flags)
        try:
            code = proc.wait(timeout=args.seconds)
        except subprocess.TimeoutExpired:
            raise SystemExit("Route timed out. Inspect play.log.") from None
        finally:
            if proc.poll() is None:
                proc.kill()
                proc.wait()
    log = folder / "play.log"
    text = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
    for line in text.splitlines():
        if any(key in line for key in ("[story] failed", "[story] stopped", "[fatal]", "RenderLoadingThread returned",
                                        ".wiiu.stream -> #", "/vol/save/game_01.sav ->", "Playing BINK Video")):
            print(line)
    if code or "[story] stopped" not in text or "[fatal]" in text or "[story] failed" in text:
        raise SystemExit(f"Run incomplete (exit {code}). Inspect play.log and stderr.log.")
    print("Input finished. Review the captured frames before marking any gameplay milestone complete.")


def export_route(args):
    folder = args.folder.resolve()
    if folder.parent != WORK.resolve():
        raise SystemExit("Expected an isolated story run.")
    log = (folder / "play.log").read_text(encoding="utf-8", errors="replace")
    route = []
    for line in log.splitlines():
        if not line.startswith("[story] applying "):
            continue
        filename = f"step-{len(route) + 1:05}.txt"
        if line.split()[2] != filename:
            raise SystemExit("Unexpected input sequence.")
        route.append((folder / filename).read_text(encoding="utf-8-sig").strip())
    if not route:
        raise SystemExit("No applied inputs.")
    target = folder / "applied.route"
    with target.open("x", encoding="utf-8") as output:
        output.write("\n---\n".join(route) + "\n")
    print(target)


def first_movement(path, frame):
    for step in path.read_text(encoding="utf-8-sig").splitlines():
        fields = step.split()
        if len(fields) < 2 or fields[1].startswith("@"):
            # An event wait has no fixed duration. Look in the next batch.
            return None
        if fields[1] != "touch":
            if "B" in fields[1].upper().split(",") or (len(fields) >= 4 and any(float(x) for x in fields[2:4])):
                return frame
        frame += int(fields[0])
    return None


def check_chase(folder):
    """Check the evidence chain for the first level, without certifying the images."""
    save = folder / "save/game_01.sav"
    if not save.is_file() or not save.stat().st_size:
        raise ValueError("Missing save")
    opened = "[fs] open /vol/save/game_01.sav -> "
    loaded = "[thread] RenderLoadingThread returned 0x0"
    movie = "Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L01-"
    expected = iter([
        opened + "-6", opened + "#",
        "levels/level01_lyricstomb.wiiu.stream -> #", loaded,
        movie + "05.bk2'", movie + "06.bk2'", movie + "11.bk2'",
        opened + "#", "levels/hub01_excavationsite.wiiu.stream -> #", loaded,
    ])
    target = next(expected)
    images = []
    movement_at = None
    stopped = False
    for line in (folder / "play.log").read_text(encoding="utf-8", errors="replace").splitlines():
        if "[fatal]" in line or "[story] failed" in line:
            raise ValueError("Abnormal termination")
        if stopped and line.startswith(("[story]", "[display] saved frame")):
            raise ValueError("Unexpected evidence after stop")
        new_level = "levels/" in line and ".wiiu.stream -> #" in line
        if target:
            if target == opened + "-6" and line.startswith(opened + "#"):
                raise ValueError("File 1 already existed")
            if target in line:
                target = next(expected, None)
            elif new_level:
                raise ValueError(f"Unexpected level while waiting for {target}")
            continue
        if line.startswith("[story] stopped at "):
            stopped = True
        if len(images) == 3:
            continue
        if new_level:
            raise ValueError("Changed levels before capturing the hub response")
        batch = re.fullmatch(r"\[story\] applying (step-\d+\.txt) at (\d+)", line)
        if batch and images and movement_at is None:
            movement_at = first_movement(folder / batch[1], int(batch[2]))
        match = re.fullmatch(r"\[display\] saved frame (\d+) to (story-\d+\.bmp)", line)
        if match and (not images or (movement_at is not None and int(match[1]) > movement_at)):
            frame = int(match[1])
            path = folder / match[2]
            if path.name != f"story-{frame:07}.bmp" or not path.is_file() or not path.stat().st_size:
                raise ValueError(f"Missing capture at {frame}")
            if not images or frame > images[-1]:
                images.append(frame)
    if target:
        raise ValueError(f"Missing milestone: {target}")
    if not stopped or len(images) < 3:
        raise ValueError("Missing a clean stop or captures before and after another input batch")
    return images


def inspect_chase(args):
    try:
        frames = check_chase(args.folder)
    except (OSError, ValueError) as error:
        raise SystemExit(f"Incomplete chase evidence: {error}") from None
    print(f"Chase events present. Review TV frames {frames[:3]} for resumed control.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(required=True)
    start = commands.add_parser("run")
    start.add_argument("app", type=Path)
    start.add_argument("route", type=Path)
    start.add_argument("--binding", type=Path)
    start.add_argument("--resume", type=Path, help="Previous isolated run containing save/game_01.sav")
    start.add_argument("--interactive", action="store_true")
    start.add_argument("--vulkan", action="store_true")
    start.add_argument("--seconds", type=int, default=1800)
    start.set_defaults(action=play)
    step = commands.add_parser("step")
    step.add_argument("folder", type=Path)
    step.add_argument("batch", help="Semicolon-separated commands or stop")
    step.set_defaults(action=advance)
    export = commands.add_parser("export")
    export.add_argument("folder", type=Path)
    export.set_defaults(action=export_route)
    check = commands.add_parser("check-chase")
    check.add_argument("folder", type=Path)
    check.set_defaults(action=inspect_chase)
    args = parser.parse_args()
    args.action(args)


def advance(args):
    folder = args.folder.resolve()
    if folder.parent != WORK.resolve() or not (folder / "step-00001.txt").is_file():
        raise SystemExit("Expected an isolated story run.")
    print(submit(folder, args.batch.split(";")))


if __name__ == "__main__":
    main()

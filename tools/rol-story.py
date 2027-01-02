"""Run a local, muted Wii U input route. No game data belongs in this tree."""
import argparse
import datetime
import hashlib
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


def file1_digest(folder):
    return hashlib.sha256((folder / "save/game_01.sav").read_bytes()).hexdigest()


MAX_INVITE_BYTES = 192


def probe_options(args):
    if args.probe_live and not args.probe_serial:
        raise ValueError("Live input requires --probe-serial.")
    if args.probe_physics and args.probe_serial:
        raise ValueError("Select only one physics probe.")
    if (args.probe_physics or args.probe_serial) and not args.probe_resume:
        raise ValueError("Character placement ordering requires resume alignment.")
    if args.probe_resume and not args.probe_fixed30:
        raise ValueError("Resume alignment requires fixed stepping.")
    if args.probe_fixed30 and not args.probe_pickups:
        raise ValueError("Fixed stepping requires an isolated pickup probe.")
    if args.probe_pickups and (args.probe_rings or not args.probe_align or args.resume):
        raise ValueError("Pickup tracing needs an aligned fresh run without ring corrections.")
    if args.probe_rings and (not args.probe_align or args.resume):
        raise ValueError("Ring authority requires aligned runs with empty test saves.")
    if args.probe_align and not (args.probe_listen or args.probe_join):
        raise ValueError("Select a LAN role before enabling arrival alignment.")
    if (args.probe_listen or args.probe_join) and (not args.replay_probe or args.interactive):
        raise ValueError("LAN requires --replay-probe and a noninteractive route.")
    if args.probe_join:
        with args.probe_join.open("rb") as source:
            invite = source.read(MAX_INVITE_BYTES + 1)
        prefix = b"boom-lc-arrival-v1~" if args.probe_align else b"boom-lc-probe-v1~"
        if args.probe_rings:
            prefix = b"boom-lc-rings-v1~"
        if args.probe_pickups:
            prefix = b"boom-lc-fixed30-v1~" if args.probe_fixed30 else b"boom-lc-pickups-v1~"
        if args.probe_resume:
            prefix = b"boom-lc-resume-v1~"
        if args.probe_physics:
            prefix = b"boom-lc-physics-v1~"
        if args.probe_serial:
            prefix = b"boom-lc-serial-v1~"
        if args.probe_live:
            prefix = b"boom-lc-live-v1~"
        if len(invite) > MAX_INVITE_BYTES or not invite.startswith(prefix):
            raise ValueError("Use a matching LC probe invitation.")
        return invite
    return None


def play(args):
    invitation = probe_options(args)
    root = args.app.resolve().parent / "__work__"
    files = json.loads((args.binding or root / "launcher/rol.json").read_text(encoding="utf-8-sig"))
    version = files.get("Version", 0)
    if version not in (0, 16):
        raise ValueError("Unsupported game version.")
    cache = "portable-v3-v16" if version else "portable-v3"
    rpx = root / "rol" / cache / "code/WiiULauncher.rpx"
    if not rpx.is_file() or not args.app.is_file():
        raise ValueError("Prepare the game in this portable launcher first.")
    batches = plan(args.route.read_text(encoding="utf-8-sig"))
    if args.probe_live and not any(re.fullmatch(r"[1-9][0-9]* +@live(?: +\*\*?)?", line)
                                   for batch in batches for line in batch):
        raise ValueError("Add a bounded N @live segment to both routes.")
    WORK.mkdir(exist_ok=True)
    prefix = datetime.date.today().isoformat() + "-story-"
    folder = Path(tempfile.mkdtemp(prefix=prefix, dir=WORK))
    print(folder, flush=True)
    if args.resume:
        save = folder / "save"
        save.mkdir()
        shutil.copyfile(args.resume / "save/game_01.sav", save / "game_01.sav")
        # Record what the new process actually starts with before it can autosave.
        (folder / "resume.sha256").write_text(file1_digest(folder), encoding="ascii")
    for lines in batches:
        submit(folder, lines)
    if not args.interactive:
        submit(folder, ["stop"])
    cmd = [str(args.app.resolve()), "--run-local", "rol", "--rpx", str(rpx),
           "--wux", files["Image"], "--main-menu", "--step-input", "--log", "play.log"]
    cmd.extend(["--probe-live", "--layout", "SideBySide"] if args.probe_live else ["--headless", "--layout", "Single"])
    if files.get("DiscKey") and files.get("CommonKey"):
        cmd.extend(["--disc-key", files["DiscKey"], "--common-key", files["CommonKey"]])
    if args.vulkan:
        cmd.append("--vulkan-wiiu")
    if args.replay_probe:
        cmd.append("--replay-probe")
    if args.probe_rings:
        cmd.append("--probe-rings")
    if args.probe_pickups:
        cmd.append("--probe-pickups")
    if args.probe_fixed30:
        cmd.append("--probe-fixed30")
    if args.probe_resume:
        cmd.append("--probe-resume")
    if args.probe_physics:
        cmd.append("--probe-physics")
    if args.probe_serial:
        cmd.append("--probe-serial")
    if args.probe_align:
        cmd.append("--probe-align")
    if args.probe_listen:
        cmd.extend(["--probe-listen", args.probe_listen])
    if invitation:
        (folder / "lan.invite").write_bytes(invitation)
        cmd.append("--probe-join")
    if args.interactive:
        cmd.append("--retry-step-input")
    env = dict(os.environ, SDL_AUDIO_DRIVER="dummy", SDL_AUDIODRIVER="dummy")
    if args.replay_probe:
        env.pop("BOOM_REMOTE_PLAY", None)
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


def first_movement(path, frame, from_frame=0, *, allow_jump=True):
    for step in path.read_text(encoding="utf-8-sig").splitlines():
        fields = step.split()
        if len(fields) < 2 or fields[1].startswith("@"):
            # An event wait has no fixed duration. Look in the next batch.
            return None
        if frame >= from_frame and fields[1] != "touch":
            if (allow_jump and "B" in fields[1].upper().split(",")) or (
                len(fields) >= 4 and any(float(x) for x in fields[2:4])
            ):
                return frame
        frame += int(fields[0])
    return None


OPENED = "[fs] open /vol/save/game_01.sav -> "
LOADED = "[thread] RenderLoadingThread returned 0x0"
HUB = "levels/hub01_excavationsite.wiiu.stream -> #"
FACTORY = "levels/level02_ancientfactorypresent_a.wiiu.stream -> #"
WEAPON = "levels/level03_ancientfactorypast.wiiu.stream -> #"
PIT_ROAD = "levels/road_h1-r4.wiiu.stream -> #"
BYGONE = "levels/hub02_seasidevillage.wiiu.stream -> #"
LAKE = "levels/hub02b_craterlake.wiiu.stream -> #"
SLOWPOKE_ROAD = "levels/road_h2-r5.wiiu.stream -> #"
RUINS = "levels/level05_sunkenruins.wiiu.stream -> #"
PLANT = "levels/level06_oceanwaterfall.wiiu.stream -> #"
DIVE = "levels/vehicle_06-su.wiiu.stream -> #"
GORGE_ROAD = "levels/road_h2-r7.wiiu.stream -> #"
GORGE = "levels/level07_mysteryisland.wiiu.stream -> #"
SKY = "levels/level09_cloudcity.wiiu.stream -> #"
LAIR = "levels/level10_lyricslair.wiiu.stream -> #"


def movie(name):
    return f"Playing BINK Video '/vol/content/Sonic_Crytek/Movies/{name}.bk2'"


def check_chase(folder):
    return check_transitions(folder, [[
        OPENED + "-6", OPENED + "#",
        "levels/level01_lyricstomb.wiiu.stream -> #", LOADED,
        movie("L01-05"), movie("L01-06"), movie("L01-11"),
        OPENED + "#", HUB, LOADED,
    ]])[0]


def check_factory(folder):
    return check_transitions(folder, [
        [HUB, LOADED, OPENED + "#", "levels/road_h1-r2.wiiu.stream -> #", LOADED],
        [OPENED + "#", FACTORY, LOADED],
    ])


def check_shadow(folder):
    return check_transitions(folder, [[
        FACTORY, LOADED,
        movie("L02-06"), movie("L02-11"), movie("L02-12"), movie("L02-07"),
        OPENED + "#", WEAPON, LOADED,
        movie("L02-13"),
    ]])[0]


def check_return(folder):
    return check_transitions(folder, [[
        WEAPON, LOADED, movie("L03-05"), OPENED + "#", HUB, LOADED,
        movie("L03-06"), movie("L03-07"),
    ]])[0]


def check_river(folder):
    return check_transitions(folder, [
        [HUB, LOADED, OPENED + "#", "levels/vehicle_h1-bo.wiiu.stream -> #", LOADED],
        [movie("Boat-10"), movie("L04-01"), OPENED + "#", PIT_ROAD, LOADED],
    ])


def check_pit(folder):
    return check_transitions(folder, [[
        "levels/level04_lyricsdigsite.wiiu.stream -> #", LOADED,
        movie("L04-06"), movie("L04-07"), movie("L04-02"), movie("L04-03"),
        OPENED + "#", HUB, LOADED,
    ]])[0]


def check_island(folder):
    return check_transitions(folder, [[
        HUB, LOADED, movie("H01-12"), OPENED + "#",
        BYGONE, LOADED, movie("H01-12B"),
    ]])[0]


def check_lake(folder):
    return check_transitions(folder, [[BYGONE, LOADED, OPENED + "#", LAKE, LOADED]])[0]


def check_radiant(folder):
    return check_transitions(folder, [[LAKE, LOADED, OPENED + "#", BYGONE, LOADED]])[0]


def check_farm(folder):
    return check_transitions(folder, [[
        BYGONE, LOADED, movie("L05-01"), OPENED + "#", SLOWPOKE_ROAD, LOADED,
    ]])[0]


def check_ruins(folder):
    return check_transitions(folder, [[
        SLOWPOKE_ROAD, LOADED, OPENED + "#", RUINS, LOADED, movie("L05-11"),
    ]])[0]


def check_metal(folder):
    return check_transitions(folder, [[
        RUINS, LOADED, movie("L05-02"), movie("L05-15"), OPENED + "#", BYGONE, LOADED,
    ]])[0]


def check_plant(folder, from_frame=0):
    return check_transitions(folder, [[
        BYGONE, LOADED, movie("L06-01"), OPENED + "#", PLANT, LOADED,
    ]], from_frame=from_frame)[0]


def check_dive(folder):
    return check_transitions(folder, [
        [PLANT, LOADED, movie("L06-03"), OPENED + "#", DIVE, LOADED],
        [OPENED + "#", BYGONE, LOADED],
    ])


def check_bay(folder):
    return check_transitions(folder, [[BYGONE, LOADED, OPENED + "#", GORGE_ROAD, LOADED]])[0]


def check_gorge(folder):
    return check_transitions(folder, [[GORGE_ROAD, LOADED, OPENED + "#", GORGE, LOADED]])[0]


def check_eggman(folder):
    return check_transitions(folder, [[
        GORGE, LOADED, movie("L07-01"), OPENED + "#", BYGONE, LOADED,
    ]])[0]


def check_harbor(folder):
    return check_transitions(folder, [[
        BYGONE, LOADED, movie("L09-01"), OPENED + "#", SKY, LOADED,
    ]])[0]


def check_sky(folder):
    return check_transitions(folder, [[
        SKY, LOADED, movie("L09-02"), movie("L09-04"),
        OPENED + "#", LAIR, LOADED, movie("L10-10"),
    ]])[0]


def reviewed_capture(folder, frame):
    path = folder / f"story-{frame:07}.bmp"
    if not path.is_file() or not path.stat().st_size:
        raise ValueError(f"Missing capture at {frame}")
    return f"[display] saved frame {frame} to {path.name}"


def check_ending(folder, movies, from_frame):
    finale, credits, epilogue = movies
    if not 0 < finale < credits < epilogue < from_frame:
        raise ValueError("Expected finale, credits, epilogue and free play in order")
    return check_transitions(folder, [[
        LAIR, LOADED, movie("L10-10"), movie("L10-03"),
        movie("L10-11"), movie("L10-12"), movie("L10-13"), movie("L10-14"),
        movie("L10-Finale"), reviewed_capture(folder, finale),
        movie("UI/boom_credits"), reviewed_capture(folder, credits),
        movie("L10-05-All"), reviewed_capture(folder, epilogue),
        OPENED + "#", BYGONE, LOADED, movie("ui/logbook_bg_01"),
    ]], from_frame=from_frame, require_stick=True)[0]


def check_reload(folder, reload):
    if reload.resolve() == folder.resolve():
        raise ValueError("Reopen File 1 in a new run")
    if (reload / "resume.sha256").read_text(encoding="ascii") != file1_digest(folder):
        raise ValueError("The reloaded File 1 does not match the ending save")
    return check_transitions(reload, [[OPENED + "#", BYGONE, LOADED]], require_stick=True)[0]


def check_transitions(folder, stages, *, from_frame=0, require_stick=False):
    """Require captures around a new movement batch after each ordered stage."""
    save = folder / "save/game_01.sav"
    if not save.is_file() or not save.stat().st_size:
        raise ValueError("Missing save")
    remaining = iter(stages)
    expected = iter(next(remaining))
    target = next(expected)
    responses = []
    images = []
    movement_at = None
    stopped = False
    for line in (folder / "play.log").read_text(encoding="utf-8", errors="replace").splitlines():
        if "[fatal]" in line or "[story] failed" in line:
            raise ValueError("Abnormal termination")
        if stopped and line.startswith(("[story]", "[display] saved frame")):
            raise ValueError("Unexpected evidence after stop")
        if line.startswith("[story] stopped at "):
            stopped = True
        if len(responses) == len(stages):
            continue
        new_level = "levels/" in line and ".wiiu.stream -> #" in line
        if target:
            if target == OPENED + "-6" and line.startswith(OPENED + "#"):
                raise ValueError("File 1 already existed")
            if line == target or (not target.startswith("[display]") and target in line):
                target = next(expected, None)
            elif new_level:
                raise ValueError(f"Unexpected level while waiting for {target}")
            continue
        if new_level:
            raise ValueError("Changed levels before capturing the response")
        batch = re.fullmatch(r"\[story\] applying (step-\d+\.txt) at (\d+)", line)
        if batch and images and movement_at is None:
            movement_at = first_movement(folder / batch[1], int(batch[2]), from_frame,
                                         allow_jump=not require_stick and DIVE not in stages[len(responses)])
        match = re.fullmatch(r"\[display\] saved frame (\d+) to (story-\d+\.bmp)", line)
        if match:
            frame = int(match[1])
            if responses and frame <= responses[-1][-1]:
                raise ValueError("Reused captures across levels")
            if line != reviewed_capture(folder, frame):
                raise ValueError(f"Unexpected capture path at {frame}")
            if movement_at is None or frame <= movement_at:
                images = [frame]
            elif images[-1] < from_frame:
                raise ValueError("Missing a playable capture before movement")
            elif frame > images[-1]:
                images.append(frame)
                if len(images) == 3:
                    responses.append(images)
                    images = []
                    movement_at = None
                    expected = iter(next(remaining, []))
                    target = next(expected, None)
    if target:
        raise ValueError(f"Missing milestone: {target}")
    if not stopped or len(responses) != len(stages):
        raise ValueError("Missing a clean stop or captures before and after another input batch")
    return responses


def inspect_transition(args):
    try:
        if args.stage == "ending":
            frames = check_ending(args.folder, args.movies, args.from_frame)
            reopened = check_reload(args.folder, args.reload)
            print(f"Review finale, credits and epilogue at {args.movies}, "
                  f"then check movement at {frames} and after reloading at {reopened}.")
            return
        frames = args.check(args.folder, args.from_frame) if args.stage == "plant" else args.check(args.folder)
    except (OSError, ValueError) as error:
        raise SystemExit(f"Incomplete {args.stage} evidence: {error}") from None
    print(f"{args.stage} events present. Review TV frames {frames} for resumed control.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(required=True)
    start = commands.add_parser("run")
    start.add_argument("app", type=Path)
    start.add_argument("route", type=Path)
    start.add_argument("--binding", type=Path)
    start.add_argument("--resume", type=Path, help="Previous isolated run containing save/game_01.sav")
    start.add_argument("--interactive", action="store_true")
    start.add_argument("--probe-live", action="store_true", help="Show both screens and read this PC's primary pad during N @live")
    start.add_argument("--probe-serial", action="store_true", help="Wait for physics on each system dispatch")
    start.add_argument("--probe-physics", action="store_true", help="Wait for physics before roster placement")
    start.add_argument("--probe-resume", action="store_true", help="Synchronize co-op resume on neutral input")
    start.add_argument("--probe-fixed30", action="store_true", help="Request 30 Hz steps during the pickup experiment")
    start.add_argument("--probe-pickups", action="store_true", help="Observe first-level ring contacts without corrections")
    start.add_argument("--probe-rings", action="store_true", help="Test host total-ring authority in the first level")
    start.add_argument("--probe-align", action="store_true", help="Align the first observed hero sample")
    lan = start.add_mutually_exclusive_group()
    lan.add_argument("--probe-listen", metavar="IP:PORT", help="LAN replay probe host (P1)")
    lan.add_argument("--probe-join", type=Path, metavar="INVITE", help="LAN replay probe guest (P2)")
    start.add_argument("--replay-probe", action="store_true", help="Log per-swap replay fingerprints")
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
    ending = commands.add_parser("check-ending")
    ending.add_argument("folder", type=Path)
    ending.add_argument("--movies", type=int, nargs=3, required=True, metavar=("FINALE", "CREDITS", "EPILOGUE"))
    ending.add_argument("--from-frame", type=int, required=True, help="First playable frame after the unlock menus.")
    ending.add_argument("--reload", type=Path, required=True, help="Separate run resumed from the ending save.")
    ending.set_defaults(action=inspect_transition, stage="ending")
    for stage, reader in (("chase", check_chase), ("factory", check_factory),
                          ("shadow", check_shadow), ("return", check_return),
                          ("river", check_river), ("pit", check_pit),
                          ("island", check_island), ("lake", check_lake),
                          ("radiant", check_radiant), ("farm", check_farm),
                          ("ruins", check_ruins), ("metal", check_metal),
                          ("plant", check_plant), ("dive", check_dive),
                          ("bay", check_bay), ("gorge", check_gorge),
                          ("eggman", check_eggman), ("harbor", check_harbor),
                          ("sky", check_sky)):
        check = commands.add_parser(f"check-{stage}")
        check.add_argument("folder", type=Path)
        if stage == "plant":
            check.add_argument("--from-frame", type=int, required=True,
                               help="Ignore movement before the first playable frame after the intro.")
        check.set_defaults(action=inspect_transition, check=reader, stage=stage)
    args = parser.parse_args()
    args.action(args)


def advance(args):
    folder = args.folder.resolve()
    if folder.parent != WORK.resolve() or not (folder / "step-00001.txt").is_file():
        raise SystemExit("Expected an isolated story run.")
    print(submit(folder, args.batch.split(";")))


if __name__ == "__main__":
    main()

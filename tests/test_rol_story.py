"""Synthetic checks for the transition evidence reader."""
import runpy
import tempfile
import unittest
from unittest.mock import patch
from argparse import Namespace
from pathlib import Path

story = runpy.run_path(str(Path(__file__).resolve().parents[1] / "tools/rol-story.py"))


class ProbeOptionsTests(unittest.TestCase):
    def test_live_runner(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            app = root / "test.exe"
            app.touch()
            rpx = root / "__work__/rol/portable-v3/code/WiiULauncher.rpx"
            rpx.parent.mkdir(parents=True)
            rpx.touch()
            binding = root / "binding.json"
            binding.write_text('{"Image":"test"}', encoding="ascii")
            route = root / "route"
            flags = ["--replay-probe", "--probe-align", "--probe-pickups", "--probe-fixed30",
                     "--probe-resume", "--probe-serial", "--probe-listen", "127.0.0.1:27316"]
            args = ["story", "run", str(app), str(route), "--binding", str(binding), *flags]

            def start(cmd, *, cwd, **kwargs):
                (cwd / "play.log").write_text("[story] stopped at 51\n", encoding="ascii")
                self.assertEqual((cwd / "step-00002.txt").read_text(), "stop\n")
                return proc

            main = story["main"]
            with (patch.dict(main.__globals__, WORK=root / "trials"),
                  patch("subprocess.Popen", side_effect=start) as launch,
                  patch("builtins.print"), patch("sys.argv", args)):
                proc = launch.return_value
                proc.wait.return_value = 0
                route.write_text("50 .", encoding="ascii")
                main()
                self.assertIn("--headless", launch.call_args.args[0])
                args.append("--probe-live")
                with self.assertRaisesRegex(ValueError, "@live"):
                    main()
                launch.assert_called_once()
                route.write_text("1 .\n49 @live", encoding="ascii")
                main()
                cmd = launch.call_args.args[0]
                self.assertNotIn("--headless", cmd)
                self.assertIn("--probe-live", cmd)
                self.assertEqual(cmd[cmd.index("--layout") + 1], "SideBySide")

    def test_roles(self):
        options = story["probe_options"]
        args = Namespace(probe_live=False, probe_serial=False, probe_physics=False, probe_resume=False, probe_fixed30=False,
                         probe_pickups=False, probe_rings=False, resume=None, probe_listen=None, probe_join=None, probe_align=True,
                         replay_probe=True, interactive=False)
        with self.assertRaises(ValueError):
            options(args)
        with tempfile.TemporaryDirectory() as folder:
            args.probe_join = Path(folder) / "lan.invite"
            for invalid in (b"boom-fi-v1~code", b"boom-lc-probe-v1~code", b"boom-lc-arrival-v1~" + b"x" * 192):
                args.probe_join.write_bytes(invalid)
                with self.assertRaises(ValueError):
                    options(args)
            code = b"boom-lc-arrival-v1~code"
            args.probe_join.write_bytes(code)
            self.assertEqual(options(args), code)
            args.probe_pickups = True
            with self.assertRaises(ValueError):
                options(args)
            pickups = b"boom-lc-pickups-v1~code"
            args.probe_join.write_bytes(pickups)
            self.assertEqual(options(args), pickups)
            args.probe_fixed30 = True
            with self.assertRaises(ValueError):
                options(args)
            fixed = b"boom-lc-fixed30-v1~code"
            args.probe_join.write_bytes(fixed)
            self.assertEqual(options(args), fixed)
            args.probe_resume = True
            with self.assertRaises(ValueError):
                options(args)
            resume = b"boom-lc-resume-v1~code"
            args.probe_join.write_bytes(resume)
            self.assertEqual(options(args), resume)
            args.probe_physics = True
            with self.assertRaises(ValueError):
                options(args)
            physics = b"boom-lc-physics-v1~code"
            args.probe_join.write_bytes(physics)
            self.assertEqual(options(args), physics)
            args.probe_resume = False
            with self.assertRaises(ValueError):
                options(args)
            args.probe_physics = False
            args.probe_serial = True
            serial = b"boom-lc-serial-v1~code"
            args.probe_join.write_bytes(serial)
            with self.assertRaises(ValueError):
                options(args)
            args.probe_resume = True
            self.assertEqual(options(args), serial)
            args.probe_live = True
            with self.assertRaises(ValueError):
                options(args)
            args.probe_join.write_bytes(b"boom-lc-live-v1~code")
            with self.assertRaises(ValueError):
                options(args)
            args.probe_join.write_bytes(b"boom-lc-live-v2~code")
            with self.assertRaises(ValueError):
                options(args)
            args.probe_join.write_bytes(b"boom-lc-live-v3~code")
            with self.assertRaises(ValueError):
                options(args)
            live = b"boom-lc-live-v4~code"
            args.probe_join.write_bytes(live)
            self.assertEqual(options(args), live)
            args.probe_serial = False
            with self.assertRaises(ValueError):
                options(args)
            args.probe_serial = True
            args.probe_live = False
            args.probe_join.write_bytes(serial)
            args.probe_physics = True
            with self.assertRaises(ValueError):
                options(args)
            args.probe_physics = False
            args.probe_join.write_bytes(physics)
            with self.assertRaises(ValueError):
                options(args)
            args.probe_serial = False
            args.probe_join.write_bytes(resume)
            args.probe_fixed30 = False
            with self.assertRaises(ValueError):
                options(args)
            args.probe_fixed30 = True
            args.probe_resume = False
            args.probe_join.write_bytes(fixed)
            args.probe_pickups = False
            with self.assertRaises(ValueError):
                options(args)
            args.probe_pickups = True
            args.probe_fixed30 = False
            args.probe_join.write_bytes(pickups)
            args.resume = Path(folder)
            with self.assertRaises(ValueError):
                options(args)
            args.resume = None
            args.probe_rings = True
            with self.assertRaises(ValueError):
                options(args)
            args.probe_pickups = False
            with self.assertRaises(ValueError):
                options(args)
            rings = b"boom-lc-rings-v1~code"
            args.probe_join.write_bytes(rings)
            self.assertEqual(options(args), rings)
            args.resume = Path(folder)
            with self.assertRaises(ValueError):
                options(args)
            args.resume = None
            args.interactive = True
            with self.assertRaises(ValueError):
                options(args)


RESPONSE = """[thread] RenderLoadingThread returned 0x0
[display] saved frame 40 to story-0000040.bmp
[story] applying step-00002.txt at 40
[display] saved frame 50 to story-0000050.bmp
[display] saved frame 60 to story-0000060.bmp
[story] stopped at 60
"""

LOG = """[fs] open /vol/save/game_01.sav -> -6
[fs] open /vol/save/game_01.sav -> #1
[fs] open levels/level01_lyricstomb.wiiu.stream -> #2
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L01-05.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L01-06.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L01-11.bk2'
[fs] open /vol/save/game_01.sav -> #3
[thread] RenderLoadingThread returned 0x0
[fs] open levels/hub01_excavationsite.wiiu.stream -> #4
""" + RESPONSE

FACTORY = """[fs] open levels/hub01_excavationsite.wiiu.stream -> #1
[thread] RenderLoadingThread returned 0x0
[fs] open /vol/save/game_01.sav -> #2
[fs] open levels/road_h1-r2.wiiu.stream -> #3
[thread] RenderLoadingThread returned 0x0
[display] saved frame 10 to story-0000010.bmp
[story] applying step-00001.txt at 10
[display] saved frame 20 to story-0000020.bmp
[display] saved frame 30 to story-0000030.bmp
[fs] open /vol/save/game_01.sav -> #4
[fs] open levels/level02_ancientfactorypresent_a.wiiu.stream -> #5
""" + RESPONSE


SHADOW = """[fs] open levels/level02_ancientfactorypresent_a.wiiu.stream -> #1
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L02-06.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L02-11.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L02-12.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L02-07.bk2'
[fs] open /vol/save/game_01.sav -> #2
[fs] open levels/level03_ancientfactorypast.wiiu.stream -> #3
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L02-13.bk2'
""" + RESPONSE[RESPONSE.index("[display]"):]


RETURN = """[fs] open levels/level03_ancientfactorypast.wiiu.stream -> #1
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L03-05.bk2'
[fs] open /vol/save/game_01.sav -> #2
[fs] open levels/hub01_excavationsite.wiiu.stream -> #3
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L03-06.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L03-07.bk2'
""" + RESPONSE[RESPONSE.index("[display]"):]


RIVER = """[fs] open levels/hub01_excavationsite.wiiu.stream -> #1
[thread] RenderLoadingThread returned 0x0
[fs] open /vol/save/game_01.sav -> #2
[fs] open levels/vehicle_h1-bo.wiiu.stream -> #3
[thread] RenderLoadingThread returned 0x0
[display] saved frame 10 to story-0000010.bmp
[story] applying step-00001.txt at 10
[display] saved frame 20 to story-0000020.bmp
[display] saved frame 30 to story-0000030.bmp
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/Boat-10.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L04-01.bk2'
[fs] open /vol/save/game_01.sav -> #4
[fs] open levels/road_h1-r4.wiiu.stream -> #5
""" + RESPONSE


PIT = """[fs] open levels/level04_lyricsdigsite.wiiu.stream -> #1
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L04-06.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L04-07.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L04-02.bk2'
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L04-03.bk2'
[fs] open /vol/save/game_01.sav -> #2
[thread] RenderLoadingThread returned 0x0
[fs] open levels/hub01_excavationsite.wiiu.stream -> #3
""" + RESPONSE


ISLAND = """[fs] open levels/hub01_excavationsite.wiiu.stream -> #1
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/H01-12.bk2'
[fs] open /vol/save/game_01.sav -> #2
[thread] RenderLoadingThread returned 0x0
[fs] open levels/hub02_seasidevillage.wiiu.stream -> #3
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/H01-12B.bk2'
""" + RESPONSE[RESPONSE.index("[display]"):]


class TransitionEvidence(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.folder = Path(tmp.name)
        (self.folder / "save").mkdir()
        (self.folder / "save/game_01.sav").write_bytes(b"synthetic")
        (self.folder / "step-00002.txt").write_text("10 . 0 1 *\n10 B", encoding="utf-8")
        for frame in (40, 50, 60):
            (self.folder / f"story-{frame:07}.bmp").write_bytes(b"placeholder")

    def check(self, log, reader="check_chase"):
        (self.folder / "play.log").write_text(log, encoding="utf-8")
        return story[reader](self.folder)

    def add_first_response(self):
        (self.folder / "step-00001.txt").write_text("10 B *\n10 .", encoding="utf-8")
        for frame in (10, 20, 30):
            (self.folder / f"story-{frame:07}.bmp").write_bytes(b"placeholder")

    def test_factory_needs_both_responses(self):
        self.add_first_response()
        self.assertEqual(self.check(FACTORY, "check_factory"), [[10, 20, 30], [40, 50, 60]])
        for marker in ("hub01", "road_h1-r2", "applying step-00001", "saved frame 30",
                       "game_01.sav -> #4", "level02", "applying step-00002", "saved frame 60"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                self.check(FACTORY.replace(marker, "missing"), "check_factory")
        with self.assertRaises(ValueError):
            self.check(FACTORY[FACTORY.index("[fs] open levels/level02"):], "check_factory")

    def test_ordered_chase(self):
        self.assertEqual(self.check(LOG), [40, 50, 60])

    def test_ending_needs_all_movies_and_play_after_the_unlock(self):
        self.add_first_response()
        log = """[fs] open levels/level10_lyricslair.wiiu.stream -> #1
[thread] RenderLoadingThread returned 0x0
"""
        for name in ("L10-10", "L10-03", "L10-11", "L10-12", "L10-13", "L10-14"):
            log += f"[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/{name}.bk2'\n"
        log += """[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L10-Finale.bk2'
[display] saved frame 10 to story-0000010.bmp
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/UI/boom_credits.bk2'
[display] saved frame 20 to story-0000020.bmp
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L10-05-All.bk2'
[display] saved frame 30 to story-0000030.bmp
[fs] open /vol/save/game_01.sav -> #2
[fs] open levels/hub02_seasidevillage.wiiu.stream -> #3
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/ui/logbook_bg_01.bk2'
""" + RESPONSE[RESPONSE.index("[display]"):]

        def ending(text, movies=(10, 20, 30), playable=40):
            (self.folder / "play.log").write_text(text, encoding="utf-8")
            return story["check_ending"](self.folder, movies, playable)

        self.assertEqual(ending(log), [40, 50, 60])
        for marker in ("level10", "L10-03", "L10-11", "L10-12", "L10-13", "L10-14", "L10-Finale",
                       "boom_credits", "L10-05-All", "game_01.sav", "hub02", "logbook_bg", "stopped",
                       "saved frame 10", "saved frame 20", "saved frame 30", "saved frame 60"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                ending(log.replace(marker, "missing"))
        with self.assertRaises(ValueError):
            ending(log, (10, 30, 20))
        with self.assertRaises(ValueError):
            ending(log, playable=41)
        (self.folder / "story-0000020.bmp").write_bytes(b"")
        with self.assertRaises(ValueError):
            ending(log)

    def test_reload_uses_the_ending_file_before_autosave(self):
        ending = self.folder / "ending"
        (ending / "save").mkdir(parents=True)
        (ending / "save/game_01.sav").write_bytes(b"before autosave")
        digest = self.folder / "resume.sha256"
        digest.write_text(story["file1_digest"](ending), encoding="ascii")
        log = ("[fs] open /vol/save/game_01.sav -> #1\n"
               "[fs] open levels/hub02_seasidevillage.wiiu.stream -> #2\n" + RESPONSE)
        (self.folder / "play.log").write_text(log, encoding="utf-8")
        check = story["check_reload"]
        self.assertEqual(check(ending, self.folder), [40, 50, 60])
        with self.assertRaises(ValueError):
            check(self.folder, self.folder)
        digest.write_text(story["file1_digest"](self.folder), encoding="ascii")
        with self.assertRaises(ValueError):
            check(ending, self.folder)
        digest.write_text(story["file1_digest"](ending), encoding="ascii")
        (self.folder / "play.log").write_text(log.replace("hub02", "other"), encoding="utf-8")
        with self.assertRaises(ValueError):
            check(ending, self.folder)
        (self.folder / "play.log").write_text(log, encoding="utf-8")
        (self.folder / "step-00002.txt").write_text("10 B *\n10 .", encoding="utf-8")
        with self.assertRaises(ValueError):
            check(ending, self.folder)

    def test_shadow_requires_the_fight_before_the_weapon_facility(self):
        self.assertEqual(self.check(SHADOW, "check_shadow"), [40, 50, 60])
        for marker in ("L02-06", "L02-11", "L02-12", "L02-07", "game_01.sav", "level03", "L02-13"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                self.check(SHADOW.replace(marker, "missing"), "check_shadow")
        with self.assertRaises(ValueError):
            self.check(SHADOW[SHADOW.index("[fs] open levels/level03"):], "check_shadow")
        swapped = SHADOW.replace("L02-11", "L02-temp").replace("L02-12", "L02-11")
        with self.assertRaises(ValueError):
            self.check(swapped.replace("L02-temp", "L02-12"), "check_shadow")

    def test_return_requires_the_weapon_facility_and_both_hub_movies(self):
        self.assertEqual(self.check(RETURN, "check_return"), [40, 50, 60])
        for marker in ("level03", "L03-05", "game_01.sav", "hub01", "L03-06", "L03-07", "saved frame 50"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                self.check(RETURN.replace(marker, "missing"), "check_return")
        with self.assertRaises(ValueError):
            self.check(RETURN[RETURN.index("[fs] open levels/hub01"):], "check_return")
        swapped = RETURN.replace("L03-06", "L03-temp").replace("L03-07", "L03-06")
        with self.assertRaises(ValueError):
            self.check(swapped.replace("L03-temp", "L03-07"), "check_return")

    def test_river_needs_the_boat_and_the_landing(self):
        self.add_first_response()
        self.assertEqual(self.check(RIVER, "check_river"), [[10, 20, 30], [40, 50, 60]])
        for marker in ("vehicle_h1-bo", "saved frame 30", "Boat-10", "L04-01",
                       "game_01.sav -> #4", "road_h1-r4", "applying step-00002"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                self.check(RIVER.replace(marker, "missing"), "check_river")
        with self.assertRaises(ValueError):
            self.check(RIVER.split("[OSReport]")[0] + "[story] stopped at 30\n", "check_river")

    def test_pit_requires_the_reunion_and_boss_before_the_docks(self):
        self.assertEqual(self.check(PIT, "check_pit"), [40, 50, 60])
        for marker in ("level04", "L04-06", "L04-07", "L04-02", "L04-03",
                       "game_01.sav", "hub01", "saved frame 60"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                self.check(PIT.replace(marker, "missing"), "check_pit")
        with self.assertRaises(ValueError):
            self.check(PIT.replace(RESPONSE, RESPONSE[RESPONSE.index("[display]"):]), "check_pit")
        with self.assertRaises(ValueError):
            self.check(PIT[PIT.index("[fs] open levels/hub01"):], "check_pit")

    def test_island_requires_both_sides_of_the_flight(self):
        self.assertEqual(self.check(ISLAND, "check_island"), [40, 50, 60])
        for marker in ("hub01", "H01-12.bk2", "game_01.sav", "hub02", "H01-12B.bk2",
                       "#3\n[thread]", "applying step-00002"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                self.check(ISLAND.replace(marker, "missing"), "check_island")
        with self.assertRaises(ValueError):
            self.check(ISLAND[ISLAND.index("[fs] open levels/hub02"):], "check_island")

    def test_island_transitions(self):
        island = "hub02_seasidevillage"
        lake = "hub02b_craterlake"
        road = "road_h2-r5"
        ruins = "level05_sunkenruins"
        plant = "level06_oceanwaterfall"
        gorge_road = "road_h2-r7"
        gorge = "level07_mysteryisland"
        for check, start, end, before, after in (
            ("check_lake", island, lake, "", ""),
            ("check_radiant", lake, island, "", ""),
            ("check_farm", island, road, "L05-01", ""),
            ("check_ruins", road, ruins, "", "L05-11"),
            ("check_metal", ruins, island, "L05-02 L05-15", ""),
            ("check_plant", island, plant, "L06-01", ""),
            ("check_bay", island, gorge_road, "", ""),
            ("check_gorge", gorge_road, gorge, "", ""),
            ("check_eggman", gorge, island, "L07-01", ""),
            ("check_harbor", island, "level09_cloudcity", "L09-01", ""),
            ("check_sky", "level09_cloudcity", "level10_lyricslair", "L09-02 L09-04", "L10-10"),
        ):
            log = (f"[fs] open levels/{start}.wiiu.stream -> #1\n"
                   "[thread] RenderLoadingThread returned 0x0\n")
            for name in before.split():
                log += f"[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/{name}.bk2'\n"
            log += "[fs] open /vol/save/game_01.sav -> #2\n"
            arrival = f"[fs] open levels/{end}.wiiu.stream -> #3\n" + RESPONSE
            if after:
                arrival = arrival.replace("[display] saved frame 40",
                    f"[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/{after}.bk2'\n"
                    "[display] saved frame 40")
            with self.subTest(stage=check):
                self.assertEqual(self.check(log + arrival, check), [40, 50, 60])
                with self.assertRaises(ValueError):
                    self.check(arrival, check)
                for token in filter(None, (start, end, "game_01.sav", *before.split(), after, "applying")):
                    with self.subTest(marker=token), self.assertRaises(ValueError):
                        self.check((log + arrival).replace(token, "missing"), check)

    def test_plant_intro_does_not_count_as_play(self):
        self.add_first_response()
        log = """[fs] open levels/hub02_seasidevillage.wiiu.stream -> #1
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L06-01.bk2'
[fs] open /vol/save/game_01.sav -> #2
[fs] open levels/level06_oceanwaterfall.wiiu.stream -> #3
[thread] RenderLoadingThread returned 0x0
[display] saved frame 10 to story-0000010.bmp
[story] applying step-00001.txt at 10
[display] saved frame 20 to story-0000020.bmp
[display] saved frame 30 to story-0000030.bmp
""" + RESPONSE
        (self.folder / "step-00002.txt").write_text("10 B *\n10 B *\n10 .", encoding="utf-8")
        (self.folder / "story-0000070.bmp").write_bytes(b"placeholder")
        log = log.replace("[story] stopped at 60", "[display] saved frame 70 to story-0000070.bmp\n[story] stopped at 70")
        (self.folder / "play.log").write_text(log, encoding="utf-8")
        self.assertEqual(story["check_plant"](self.folder, 50), [50, 60, 70])
        with self.assertRaises(ValueError):
            story["check_plant"](self.folder, 51)

    def test_dive_needs_steering_and_the_return_to_land(self):
        self.add_first_response()
        log = """[fs] open levels/level06_oceanwaterfall.wiiu.stream -> #1
[thread] RenderLoadingThread returned 0x0
[OSReport] Playing BINK Video '/vol/content/Sonic_Crytek/Movies/L06-03.bk2'
[fs] open /vol/save/game_01.sav -> #2
[fs] open levels/vehicle_06-su.wiiu.stream -> #3
[thread] RenderLoadingThread returned 0x0
[display] saved frame 10 to story-0000010.bmp
[story] applying step-00001.txt at 10
[display] saved frame 20 to story-0000020.bmp
[display] saved frame 30 to story-0000030.bmp
[fs] open /vol/save/game_01.sav -> #4
[fs] open levels/hub02_seasidevillage.wiiu.stream -> #5
""" + RESPONSE
        (self.folder / "step-00001.txt").write_text("10 X,Y -1 0 *\n10 .", encoding="utf-8")
        self.assertEqual(self.check(log, "check_dive"), [[10, 20, 30], [40, 50, 60]])
        for marker in ("L06-03", "vehicle_06-su", "game_01.sav -> #4", "hub02", "applying step-00002"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                self.check(log.replace(marker, "missing"), "check_dive")
        for buttons in ("X,Y", "B"):
            (self.folder / "step-00001.txt").write_text(f"10 {buttons} *\n10 .", encoding="utf-8")
            with self.subTest(buttons=buttons), self.assertRaises(ValueError):
                self.check(log, "check_dive")

    def test_no_control_input(self):
        for steps in ("20 .", "20 touch 0.3 0.4", "20 . 0 0 1 0", "10 . *\n10 B"):
            with self.subTest(steps=steps), self.assertRaises(ValueError):
                (self.folder / "step-00002.txt").write_text(steps, encoding="utf-8")
                self.check(LOG)

    def test_missing_evidence(self):
        for marker in ("-6", "L01-11", "applying", "stopped", "hub01", "saved frame 50"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                self.check(LOG.replace(marker, "missing"))
        with self.assertRaises(ValueError):
            self.check(LOG + "[fatal] crash\n")
        with self.assertRaises(ValueError):
            self.check("[fs] open /vol/save/game_01.sav -> #7\n" + LOG)
        with self.assertRaises(ValueError):
            self.check(LOG.replace("Playing BINK Video", "Requesting open"))
        with self.assertRaises(ValueError):
            self.check(LOG.replace("[story] applying", "[fs] open levels/other.wiiu.stream -> #5\n[story] applying"))
        with self.assertRaises(ValueError):
            self.check(LOG.replace("-> #4\n[thread]", "-> #4\n[ignored]"))
        (self.folder / "story-0000060.bmp").write_bytes(b"")
        with self.assertRaises(ValueError):
            self.check(LOG)

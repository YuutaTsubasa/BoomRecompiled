# Rise of Lyric story checks

Use a Windows portable developer build with the current launcher, a locally
prepared US game and an existing launcher binding. Keep the binding, routes,
saves, screenshots and logs under the ignored `__work__` folder. Run on the
machine holding the game. The source CI runs only synthetic tests.

```powershell
python tools/rol-story.py run __work__/host/BoomRecompiled.exe __work__/opening.route --interactive
```

The runner prints a new private working directory, starts with empty saves,
hides the window and disables sound. The default renderer is OpenGL.
Use `--vulkan` for a prepared Vulkan build, `--binding PATH` for another
local rol.json or `--resume DIRECTORY` to copy File 1 from a previous test
into the new run. A resumed run counts as a checkpoint test only.

Use [the replay probe](netplay-replay.md) to compare controller reads and
sampled guest state across two noninteractive runs of the same route.

## Excavation Site timing

For a checkpoint comparison use the same File 1, layout, driver, and
native frame rate for both visits. Start with empty application caches
in a separate local installation. Exit and restart that installation for
the warm visit. Keep the driver cache intact. Record the transition,
first ten seconds of movement, and following five seconds separately.
Use a separate capture run to locate the fade and verify the route.
Repeat with at least three fresh installations per renderer. Include
outliers and note any difference in the path taken.

In Vulkan, the first view can be followed by a burst of new mesh
programs as the camera turns. Compare whole frame time, time in stage
compilation, and the draw that first uses each pipeline. On hosts with
at least eight logical processors one background worker can prepare up
to eight mesh candidates per batch while pipeline prediction runs.
It uses copies of shader data collected on the render thread. The
existing per-scene limits on regions, candidates, and compiles still
apply. Lookup accepts a completed result only for the requested stage
and source. An unfinished prediction never blocks lookup.

## OpenGL timing

Run `python tools/rol-gl-stats.py $run --first 1 --last 900` on a local
story run. Omit the frame bounds for the entire log. The report ranks
the ten frames with the most synchronous program work and totals all
samples in the selected range. Use the frame numbers to check the
surrounding scene. Loading durations vary even with the same route.

Each sample follows a renderer program miss. Lookup includes checking
the prelinked effects, waiting for a match and restoring cached binaries.
Reused counts successful lookups. Builds counts synchronous attempts
after misses, including compilation, linking, binary storage and cleanup.
These timings exclude shader translation, background warmup and the
rest of the frame. The existing 300-frame compiles counter includes
lookup time. An empty application cache can still benefit from a warm
driver cache. Keep the driver and test route consistent across runs.

On Windows NVIDIA drivers a speculative link can still block the render
thread even with parallel compilation enabled. During an Excavation Site
visit the renderer skips speculative linking during presentation once
a draw uses a successfully restored binary. Preloading alone does not
trigger this. The renderer continues to restore cached programs and build
missing ones on demand. Check the time in presentation as well as the
lookup and build samples when investigating a pause on a cache hit.

For a warm-cache comparison, keep the same save and run the same route
twice. The full game saves up to 192 program digests in `startup.keys`
alongside the local OpenGL binaries. It records one batch after at least
64 distinct requests and 30 frames without a new entry. On the next
launch, up to 12 MiB of matching programs get priority within the existing
512-program, 32 MiB queue. The rest are selected by write time. Loading
a different scene can give different results. A missing binary still
needs compilation. Compare total elapsed time as well as peak lookup time.

## Input batches

Write a UTF-8 route. One line holds a state for a number of **game frames**.
The first input is applied just after frame 1 is presented. No input from the
desktop is mixed in. Use `.` for no buttons, comma-separated button names
for chords and optional floating-point stick axes in [-1, 1] in the order
left X, left Y, right X, right Y. Use `STICK_L` or `STICK_R` for a stick
click, including the objective marker. Positive Y moves up. Unspecified axes
are reset. Append `*` for a TV capture immediately after that interval.
Use `**` to capture both the TV and GamePad. The two images have the same
frame number and separate `story-` and `pad-` prefixes. A line with `---`
ends a batch. Its last TV frame is always captured.

Use `4 touch 0.5 0.25` to hold a touch halfway across and a quarter down
the GamePad for four frames. Coordinates start at the top left, with zero
included and one excluded. A touch releases buttons and sticks. Follow
it with `8 . **` to release and inspect both screens.

```text
# Example inputs only
30 .
5 PLUS
80 . *
---
8 B 0 1
4 . 0 1
12 B 0 1
20 . 0 0 -0.5 0
```

A line such as `1200 @scene.movie` releases all buttons and waits at most
1200 frames for the next successful file open with that basename. It ignores
earlier opens and fails on timeout. Begin the wait **before** the expected
event. An open indicates a loading attempt. Require separate evidence that
loading finished and gameplay resumed.

In interactive mode inspect the latest `story-*.bmp` when `play.log` says
`[story] waiting`. From a second shell use the printed directory as `$run`.

```powershell
python tools/rol-story.py step $run "10 B 0 1;4 . 0 1;12 B 0 1;30 ."
python tools/rol-story.py step $run stop
```

The runtime pauses the guest clock while waiting, for at most five minutes.
In interactive mode submit one batch after each waiting message. If the
runtime logs `[story] rejected`, correct the batch and submit it again
before the original deadline. The whole batch stays unapplied. Its file
is preserved with a unique `.invalid` suffix and the next submission uses
the same step number. Invalid prequeued routes still fail immediately.
The overall timeout is 1800 seconds by default. Set `--seconds` for longer
runs. Without `--interactive` the runner queues a stop after the last batch.
Keep one writer per run. After stopping, use `python tools/rol-story.py export $run`
to save the submitted batches logged as applied to `applied.route`. Retain
the original evidence. The last batch can be partial after a crash.
Timing, enemy movement and the camera can diverge. Inspect the first
differing capture before changing a route.

## Check for a stalled picture

Run `python tools/rol-stalls.py $run` on a finished local run. Capture the
TV at least three times while moving or jumping, preferably every 30 to
45 frames for several seconds. The tool compares strips of the central
1280 × 720 TV picture, ignoring most of the HUD where a character change
can still animate over a stale scene. It reports matching samples spanning
at least 90 frames with overlapping left stick or B input. It skips level
loads until the loading thread returns. After an event wait it resumes
input timing at the next batch.

Exit 1 lists intervals to inspect and any logged draw counts in the interval.
Exit 2 indicates a read or format error. Exit 0 means no matching intervals
were found. Sparse sampling and moving effects can hide a stall, and a
static menu or repeated camera position can trigger a match. Check the
original frames before reporting a regression.

## Lyric’s Tomb checkpoint and tube (#261)

Use **Save + Quit** after the fight outside the tomb, while Sonic is still
on the first solo route. Keep a copy of File 1 for a second run with
`--resume`. Completion percentage alone cannot identify a checkpoint.
Record the game version, renderer and movement settings. Record
**Native 60 FPS (Experimental)** separately from the interpolation rate.

1. Load File 1 from the title screen. Repeat in a fresh process from the
   same save. Look for Knuckles with the whole team at the entrance to
   the round room. Capture the starting view before moving the camera.
2. Hold the left stick straight ahead **past the middle of the round floor**
   toward the far arch. The screen should fade and the camera should show
   a crystal with beams of light. This sequence runs in the level. The
   earlier `L01-04.bk2` movie can be absent on reload. Check the picture
   and verify that control passes to Sonic at the first spin ramp.
3. At the last blue bounce pad below the gold tube, start on the flat
   platform to its left. Hold right without jumping. Look for a blue trail
   into the tube, then verify that Sonic reaches the platform with a beam
   of light and can move there. Capture the approach, launch, tube entry
   and landing separately.
4. Repeat the approach with **Native 60 FPS (Experimental)** enabled.
   The game should use its original 30 FPS cap just before the bounce
   and resume targeting 60 once Sonic enters the tube. The title bar
   averages a full second and may miss this brief change. Check the
   sequence of game frame limits when investigating timing.

Keep the two outcomes separate. Record whether the scene starts after
walking across the room and whether Sonic enters the tube. For a missed
launch, record the direction held and the timing of any jump relative to
contact with the pad. Save a successful attempt for comparison.

## Evidence

Record the commit, renderer, starting save state and last demonstrated
milestone. Check loading thread completion, several frames showing a
response to input, and the next objective. Reopen the saved game in a new
isolated directory to confirm persistence. For issue #36 follow the entire
chase through the normal transition. A forced level change, a seeded hub
save or a log mentioning the hub file cannot certify that route.

For the opening chase, end a batch after the hub loads. In a new batch
move the left stick or press B, then record at least two TV captures.
Put event waits in their own batch. After a clean stop run
`python tools/rol-story.py check-chase $run`. It checks for a missing
File 1 at startup, ordered level and movie events, the save file, load
completion and local captures. It rejects a seeded hub load. Inspect the
listed frames for gameplay and a response to input. A loading screen can
still be present after the loading thread exits.

For the second transition in #36, start in the excavation site using
the previous isolated save. Perform the same capture and movement steps
twice, on the road and inside the research facility. After stopping, run
`python tools/rol-story.py check-factory $run`. It requires the hub, road
and facility to load in that order, with a File 1 open before each transfer.
Review both groups of frames. Loading a facility save directly only checks
persistence and cannot stand in for the transfer.

For the transition after Shadow, start in the research facility before
the fight. Play through all three arenas. Once the weapon facility loads
and the map objective appears, capture the scene, then use a new batch
to move and jump. Run `python tools/rol-story.py check-shadow $run` after
stopping. It checks the ordered movie starts around the fight, File 1
access, the next level load and the opening movie there. Review the
returned frames, then independently reload the resulting save and check
that the weapon facility is playable. A File 1 access alone does not
show where the game will resume.

For the return from the weapon facility, play through the elevator shaft.
Wait for both movies after the excavation site loads, then capture the
map tutorial and use a new batch to move and jump. After stopping, run
`python tools/rol-story.py check-return $run`. Verify movement in the
listed frames and reopen File 1 separately. This checks the transfer
from the facility. It can start at the elevator checkpoint and does not
establish how the player reached that checkpoint.

For River Rush, start at the excavation site and board the boat. Capture
the river and the landing after the last gate, with a new movement batch
and two more captures at each stop. Run `python tools/rol-story.py check-river $run`.
Review both groups, including the landing on the road to The Pit. Starting
a boat replay and quitting there must fail this check.

Follow the road into the jungle and save there. File 1 can display the
same level and percentage at both checkpoints. Verify the jungle after
reloading, then play through the reunion, the Driller Worm fight and the
crystal pickup. After returning to the docks, capture the new objective
and test movement in a fresh batch. Run `python tools/rol-story.py check-pit $run`
after stopping. Review the captures and verify that a separate reload
returns to the docks. This check starts in the jungle and does not cover
the preceding road.

To check the flight to Bygone Island, start at the excavation site,
open the crystal lock and take both roads to the plane. Wait for the
arrival movie and the beach, then capture the party and try moving and
jumping in a new batch. Stop and run `python tools/rol-story.py check-island $run`.
Review the beach captures and independently reopen File 1. A direct
island load cannot establish that boarding the plane works.

For each transition below, capture the destination, then move
in a new batch with two more captures. After a clean stop, run
`python tools/rol-story.py <check> $run` and review the listed TV frames.

| Check | Start | What to verify |
| --- | --- | --- |
| `check-lake` | Bygone Island | Cross into Crater Lake and start the speed section. |
| `check-radiant` | Crater Lake | Collect the crystal and regain control on Bygone Island. |
| `check-farm` | Bygone Island | Open the farm gate and enter the road to Slowpoke Isle. |
| `check-ruins` | Road to Slowpoke Isle | Reach the flooded ruins, complete the first water chase and steer after the team switch. |
| `check-metal` | Sunken Ruins | Defeat Metal Sonic and move on Bygone Island. |
| `check-plant` | Bygone Island | Open the Coral Bay gate and move in the Ocean Purification Plant. |
| `check-dive` | Ocean Purification Plant | Retrieve the Tidal Crystal, steer in Undersea Bolt and move on the beach after the Guardians. |
| `check-bay` | Bygone Island | Unlock Mystery Bay and start running on the road to Creeper Gorge. |
| `check-gorge` | Road to Creeper Gorge | Enter the gorge and move after the camera settles. |
| `check-eggman` | Creeper Gorge | Reach the first Eggman movie, defeat Eggman and move back on Bygone Island. |
| `check-harbor` | Bygone Island | Use Seaside Harbor Light to reach Sky Citadel and move after the flight. |
| `check-sky` | Sky Citadel | Recover the last crystal, escape to the plane and move after the crash in Lyric's Lair. |

For `check-sky`, review the last crystal, both locks above the gate,
the flight and the first playable frames beside the wreck. Allow the
arrival movie to end or skip it before sending a movement batch.

For `check-eggman`, review all three cockpit attacks, the crystal pickup
and the new objective at Seaside Harbor Light. The movie precedes the
battle and the log alone cannot distinguish a victory from an early exit.

For `check-plant`, also pass `--from-frame N`. Review the TV captures
first and use the frame where the in-engine intro finishes. Earlier
inputs can coincide with camera motion before Sonic becomes playable.
Capture the playable scene at or after that frame before moving. All
load and save events are required.

Review the crystal pickup and gate opening separately. The log records
the transfers but cannot confirm inventory. Check that the farm gate
opens after reloading the island save. The ruins check ends on the first
bridge, before the second water chase.

## Ending and reload

Start the last segment in Lyric's Lair. Capture the four barrier pulls,
the four character routes and the final attack. Let the finale, credits
and post-credits movie play through. Send neutral input with periodic TV
captures during playback. Keep a clear frame from each movie and the
Extreme Mode unlock prompt. Close the menus, capture free play on Bygone
Island, then move with the left stick in a new batch and capture twice.
Use Save + Quit and stop at the title.

Launch another run with `--resume $ending` and select File 1. The runner
stores a local SHA-256 digest of the copied save in `resume.sha256` before
the game can overwrite it. Capture the island, then move and capture twice
in a new batch. Verify the remaining exploration objective and Extreme Mode
in Options. Stop and supply both run directories and the reviewed frame numbers.

```powershell
python tools/rol-story.py check-ending $ending --movies $finale $credits $epilogue --from-frame $freePlay --reload $reopened
```

The check requires the ordered movies, captures, save access, island loads,
matching initial save digest and clean stops. Closing the menus with B
does not count as movement. Inspect the listed pictures for the correct
content and actual movement. The checker cannot tell whether playback
was skipped between captures. A successful final segment alone cannot
prove a playthrough from an empty slot. Keep the earlier runs and review
their transitions too. Report hangs, crashes, incomplete routes and
unexpected menus separately.

# Rise of Lyric replay probe

Before testing rollback, check whether two local executions consume the same
controller input and arrive at the same observed state. The probe is opt-in
and requires a developer build with the headless [story runner](rol-story.md).
The ordinary probe opens no network connection. Keep game files, logs, routes, captures and saves
on the machine holding the game, under the ignored `__work__` directory.

## Repeat a route

Use the same executable, game version, mods, renderer, settings and starting
save. Start with a short fixed route. For example, put the following in
`__work__/probe.route` to observe the first 150 game frames after the first
swap.

```text
150 .
```

Run these commands sequentially. Each run prints a new directory and starts
with an empty save. For gameplay, use the same longer route and pass the same
`--resume DIRECTORY` to both runs. The runner copies File 1. Avoid interactive
waits and live controllers.

```powershell
python tools/rol-story.py run __work__/host/BoomRecompiled.exe __work__/probe.route --replay-probe
python tools/rol-story.py run __work__/host/BoomRecompiled.exe __work__/probe.route --replay-probe
python tools/rol-replay.py FIRST_RUN_DIRECTORY SECOND_RUN_DIRECTORY
```

For a prepared standalone runtime, add `--replay-probe` alongside
`--headless --step-input --log play.log` in each isolated run. Finish with a
separate step file containing only `stop`. The comparator needs only the two
`play.log` files, each in its own directory. It cannot check that the two
installations or routes were identical.

The comparison returns **0** when all recorded fields match, **1** for
differences, or **2** for incomplete evidence such as a missing swap, no
input reads, a failed run or a missing stop. A difference report names the
first frame for each differing field, including an early end. Run
`python tests/test_rol_replay.py` for synthetic checks without game data.

## Interpreting differences

Each `[replay-v1]` line records the following fields at the guest's
`GX2SwapScanBuffers` call, before the renderer presents and advances the
script. The first input step takes effect **after** swap 1. Frame numbers
count game swaps, independent of interpolated display frames.

| Field | What it measures |
| --- | --- |
| Frame | One-based swap number |
| Read count and controller digest | Ordered VPAD and KPAD reads since the last swap, including device type, channel, result, status length and returned status bytes |
| CPU digest | The swapping thread's 32 general registers, CR, LR and CTR |
| Stack digest | 128 bytes at that thread's guest stack pointer, or `-` when unmapped |
| Heroes digest | Human flag, movement state and base speed for each roster slot in recognized story areas. Missing actors use sentinel values. Other scenes and unsupported builds report `-`. |
| Draw count | Draw submissions counted by the runtime since the last swap |

Digests use SHA-256. If reads differ, check the actual polling cadence and
event waits before comparing simulation behavior. Register and stack values
can reflect allocation order, temporary data or scheduling. A draw-count
difference alone can reflect loading. The probe samples a running guest and
introduces some logging overhead. It does not pause all worker threads.

## Pair two native runs over a LAN

This developer experiment runs two independent instances of Rise of Lyric.
Each machine needs its own prepared game and a matching probe build. Use
the same region, revision, renderer and settings. Start with empty saves.
The headless runner exchanges scripted input. To try live controllers
from the desktop launcher, see [LAN Play](lan-play.md).

Give each machine a local route with **the same total frame count**. Use
fixed button and stick steps only. Interactive input, touch and file-open
waits cannot be paired. For example, use these two 260-frame routes to
check the path from boot. They do not establish that a level is playable.

Host (GamePad, P1)

```text
29 .
5 PLUS
5 .
6 A
74 .
6 A
74 .
6 A
55 .
```

Guest (first Pro Controller, P2)

```text
81 .
7 X 0.5 -1
60 .
6 PLUS
106 .
```

1. On the host, replace the example address with a private IPv4 address
   of this machine. Use a free port above 1023. For same-machine tests
   use loopback and two isolated runs.

   ```powershell
   python tools/rol-story.py run __work__/host/BoomRecompiled.exe __work__/p1.route --replay-probe --probe-listen 192.168.1.2:27316
   ```

2. Wait for `lan.invite` in the printed run directory. Pass only this
   single-use file privately to the guest. Keep it out of source control,
   screenshots and issue reports. The connection uses the existing pinned
   TLS transport with a dedicated probe invitation prefix. The host waits
   up to 120 seconds for the guest to reach its first exchange. A failed
   handshake needs a fresh run.
3. On the guest, run

   ```powershell
   python tools/rol-story.py run __work__/host/BoomRecompiled.exe __work__/p2.route --replay-probe --probe-join __work__/lan.invite
   ```

4. Run `python tools/rol-replay.py --lan RUN_DIRECTORY` separately on
   each machine. Compare the input counts and SHA-256 summaries. Keep
   logs, captures and saves local. A successful report means a complete
   exchange through the stop frame, even when samples differ.

Each presentation exchanges a sequence number, the next local pad
(buttons and signed 8-bit axes), a draw count, controller-read and hero
digests, and observation flags. Both peers apply the same quantized P1
and P2 values. They wait for each other on every presentation. A slow
peer slows both runs. A sequence error, mismatched end or stalled
connection fails the run. Each stream read or write has a 60-second
timeout.

Add `--probe-align` on **both** machines to test the first level load.
The first machine to see a hero waits up to 150 seconds at presentation.
The other machine continues rendering loading frames with neutral pads,
without consuming route ticks. Both resume on the same input tick. The
invitation prefix distinguishes this mode. Check `[lan-arrival]` for the
local swap and shared tick. Subsequent LAN observations use the shared
tick while the ordinary replay trace keeps local swap numbers. This
barrier runs once and assumes matching routes and levels. It cannot
synchronize guest clocks, other threads or later transitions.

### Check the first level transition

For a longer US base-game test, replace the last line of the host example
with the following steps. They repeat confirm, then skip the opening movies.

```text
144 .
6 A
194 .
6 A
94 .
5 PLUS
74 .
6 A
245 .
6 PLUS
315 .
```

Use this guest route in place of the entire short one. Both routes now
have 1,300 ticks. Repeat with and without `--probe-align` on both peers.
The guest tries Plus several times during the transition. Menu and movie
timings can vary. Inspect the local capture and check `coop=both` before
counting the run as a two-player sample.

```text
81 .
7 X 0.5 -1
592 .
8 PLUS
42 . 0 1
3 A
156 .
8 PLUS
138 . 0 1
8 PLUS
115 . 0 1
8 A
134 . 0 1
```

### Check the cumulative ring counter

To isolate one source of divergence, add both `--probe-align` and
`--probe-rings` to **both** commands for the 1,300-tick test. Use fresh
disposable working directories. The runner rejects resumed saves for this
experiment. The extra flag selects a separate invitation type. Leave it
off for the baseline run.

In the supported US opening stage, the peers exchange the current Total
Rings Collected counter. When both counters are available and differ, only
the guest replaces its local total with the host's value. The guest
rechecks the local entry and its type before updating the counter and
any matching cached value. The experiment rejects totals above 25,000.
No address, memory dump or save is sent.

Use the same `--lan` report to find the first difference and number of
local corrections. Look for `[rings-v1]` in each local log. The host and guest values are
sampled **before** correction. A dash means unavailable. Changes produce
a new row. The guest logs `applied` after reading the corrected value
back. Compare both final Collectibles screens separately. This changes a
progress statistic in the test run and may affect its autosaves. It does
not reconcile individual ring objects, health, collision timing or
player positions. Even identical totals can hide different pickups.

### Trace individual rings without corrections

For the same US opening-stage route, use `--probe-align --probe-pickups`
on both peers with fresh test saves. This has a distinct invitation
and cannot be combined with `--probe-rings`. Both peers still exchange
the cumulative count. Neither writes it back. Coordinates and entity
IDs stay in the local log. Run the same `--lan` report on each machine.

* `[pose-v1]` records the exchange tick, then Sonic, Tails, Knuckles
  and Amy in that order. Each sample contains `entity:x,y,z:ground`.
  Missing values use `-`. The pose digest covers complete samples,
  including ticks and ground flags but excluding local IDs.
* `[pickup-v1]` records the last observed tick at callback entry,
  placed or spawned ring, ring `entity:x,y,z`, collector ID, phase,
  used flag before and after, cumulative count before and after, and
  collector pose if found. Coordinates are sampled before the handler.
  Multiple events can share a tick. Phase 3 starts attraction. A change
  from 0 to 1 in the used flag marks consumption. Count changes are
  reported independently, even when one handler produces no increase.

The report pairs attractions with subsequent consumption by ring kind
and local ID. A pending attraction at the end of a route may simply have
been interrupted by pausing. A missing ID cannot establish a match.

Use the first attraction position to compare placed rings. A moving
ring can reach the collector at a different location. IDs are local
and pooled objects may be reused. The event digest includes local IDs,
so inspect the sequence before attributing a difference to physics.
The probe observes the game's magnetic contact and pickup callbacks,
not every internal collision test. Presentation ticks are not physics
steps. Other threads can advance between samples, and logging can
affect timings.

### Compare simulation timing

With `--probe-pickups`, each peer records local clock samples after the
first valid timer boundary. Compare the same interval on both peers.

```sh
python tools/rol-replay.py --lan <run-directory> --clock-window 654 668
```

The start is the baseline. The report counts calls after it through
the end, so this example measures 14 presentation intervals. It rejects
gaps inside the selected window. The game and UI elapsed times come
from the engine's accumulated clocks. The sums of sampled frame deltas
may differ from those times, especially when the game pauses or resumes.

Each `[clock-v1]` line contains the tick, game seconds, UI seconds,
current game delta (zero when paused), real frame delta, counts for
system update, game update, action pre-update and Sonic pre-physics,
then a list of calls and their delta arguments in seconds.

- `w<flags>` records a physical world TimeStep entry with its update
  flags. A zero-duration call still counts. Internal solver iterations
  are outside the probe.
- `s` records Sonic's state update and `m` the magnetic object manager.
  A dash means no observed calls in these categories.
- An update on a worker thread can cross a presentation boundary.
  Compare ordered sequences and totals over a window before treating
  an empty interval as a missed update.

For a controlled second run, add `--probe-fixed30` to both pickup
commands. This uses a separate invitation and requests a 1/30-second
engine step during system updates in the opening stage. It only fills
an unset fixed-step value and restores it on return if unchanged.
Check measured deltas for the actual effect. This can slow down play
on a low-spec machine and change where the route pauses. Keep the
fresh test saves isolated. This option does not set a presentation
frame rate, change normal play or synchronize wall clocks.

### Compare a co-op pause and resume

For a fresh two-player route, add `--probe-resume` on both ends alongside
`--probe-align --probe-pickups --probe-fixed30`. Use a new invitation.
Release both pads after closing the pause menu and leave a neutral tail
on the route. The peers exchange a timer state byte before each input.
The probe latches the pause flag on system update entry, since the
flag can change while the presentation thread is exchanging inputs.
After both observe a paused co-op timer, the first running peer waits
at the swap boundary. The other can finish up to eight additional local
swaps while still paused, with neutral pads and no new input pair.
Missing timer observations during recovery, held input on a mismatch,
an invalid signal or a timeout abort the run.

`[resume-v1]` records the logical tick, local role and extra swaps.
The last swap supplies the read digest. Clock calls and Tails samples
accumulate across extra swaps, so compare positive physics steps separately.
`[sonic-v1]` and `[tails-v1]` record local position, ground flag, state
and speed at system, companion state, companion pre-physics and world
step entry. Each companion's state and pre-physics samples come from its
own callbacks. The `--lan` report groups position and ground digests
by hero and phase, ignoring entity IDs. Older Tails-only logs still work. Each pair shows a digest with tick numbers followed by one
in call order only. A shifted swap boundary can change the first digest
while preserving the second. Use `--clock-window START END` to narrow both reports.
The phase digests include both endpoints. The clock measures elapsed
time from START. Only compare complete samples from the same interval.

The `world` digest includes all physics calls. The `advancing` digest
uses only positive time steps, paired by call order within each clock
sample. A peer catching up at resume may run an extra zero-time step.
Compare the advancing digests across that boundary.

If the swap digests differ, check the ordered world and system digests
for the same hero. A movement can land on opposite sides of the swap
while both games enter the next physics step at the same position.
Differences in ordered samples warrant checking individual updates and
the first pickup after the discrepancy. Equal digests cover the sampled
positions and ground flags only.

This experiment does not repair differences before a shared pause, send
coordinates or write hero state. The extra handshake affects wall time.

### Order character placement after physics

To test whether roster changes overlap the physics worker, add
`--probe-physics` to both resume probes and use a new invitation.
This requires matching game symbols. After the system posts physics
work, the first position write from character selection waits for that
worker to return to its event wait with no signal pending. A two-second
timeout aborts the probe. Other position updates and normal play do
not wait.

Each local `[placement-v1]` entry identifies the last sample before
the placement check (`after=0` if inactive) and whether it waited.
A wait may cross a swap. Compare world entries in call order, then
check positions after landing and individual pickup times across the
pause. Use the same route with `--probe-resume` alone as a control.
The two peers exchange no additional game data. This orders a local
worker transition only and does not guarantee deterministic play.

### Isolate physics scheduling

For a stronger comparison, use `--probe-serial` in place of
`--probe-physics` on both resume probes. Start with a fresh invitation.
Each system dispatch to the physics worker now waits for the worker to
return to its idle event before continuing. The wait starts after the
event lock is released and uses the same two-second timeout. Placement
checks remain active. Their wait flag covers only the placement check.

This trades CPU overlap for more consistent ordering in a diagnostic
run. Compare the same fixed route under both modes. Check positive
steps separately when a pause or loading screen falls in the window.

### Keep post-resume input on the same physics step

For a scripted co-op pause in `--probe-serial` mode, replace **one**
neutral input line of length one with `1 @resume` on both routes at
the same logical tick. Split a longer neutral interval if needed.
Place it after releasing the menu button while both timers are still
paused. For example, to replace a ten-tick neutral interval, use

```text
3 .
1 @resume
6 .
```

Both peers send a neutral pad for the marker. Each side can then
present up to eight extra local swaps without consuming more input.
The next logical tick waits for both peers to observe exactly one
positive world step after the marker. A missing peer marker, held pad,
late marker, multiple advances or an exhausted wait fails the run.
The `advancing` resume record reports the next logical tick and the
number of local swaps omitted. Raw clocks still include frozen calls.

This aligns the start of the following route segment. It does not
reschedule subsequent inputs if physics falls behind later. Unmarked
pauses keep the existing timer handshake.

### Take over with one local controller per PC

This is a bounded two-PC experiment for the US opening stage. Follow the
host and guest steps above with fresh isolated runs. Append these flags
to **both** commands and use a new invitation.

```text
--probe-align --probe-pickups --probe-fixed30 --probe-resume --probe-serial --probe-live
```

Use the following host route to start, join and pause once before the
handoff. The final line gives the players 1,800 logical ticks.

```text
29 .
5 PLUS
5 .
6 A
74 .
6 A
74 .
6 A
144 .
6 A
194 .
6 A
214 .
5 PLUS
74 .
6 A
80 .
6 PLUS
49 .
6 B
7 .
1 @resume
1800 @live
```

Use this guest route. Both sides start taking local input at tick 1,004.

```text
81 .
7 X 0.5 -1
712 .
8 PLUS
42 . 0 1
3 A
149 .
1 @resume
1800 @live
```

The runner shows both views side by side and keeps audio muted. Focus
each game window. Wait for the title to switch from SCRIPT to LIVE.
The local P1 keyboard or gamepad controls Sonic on the
host and Tails on the guest. Only the agreed pad pair reaches the game.
Mouse, touch, overlay shortcuts and other local seats are disabled.
Use one PC per player since a background window sends neutral input.

A sampled tap between ticks survives until the next exchange. Repeated
taps on the same button within one tick coalesce. Sticks use the latest
sample. Focus loss or a 250 ms gap in polling clears pending input.
The first tick can be neutral while the window starts polling.

Both peers must agree on every live tick. A mismatch stops the run.
Scripted steps can follow a live segment. The explicit resume marker
above only covers the scripted pause.

For a manual resume in this mode, either player can keep holding the
left stick or D-pad. Release action buttons and center the right stick.
If the timers resume on different swaps, the faster peer waits. The
slower peer keeps the last agreed pad pair for up to eight frozen
swaps. No new pair is consumed until both peers have resumed. For
held movement, each frozen swap must have zero positive world steps
and the first running swap must have exactly one. A mismatch with
other controls held or inconsistent step counts stops the probe.

This applies to both scripted and live inputs under `--probe-live`.
Generate a fresh v4 live invitation. Earlier live peers cannot join.

The live probe and [desktop LAN mode](lan-play.md) run the original random
calls, then substitute repeatable samples at the verified first-stage enemy
steering and damage-ring call sites. Each entity and call site has a separate
sequence. Compare hit times and velocities as well as totals. The same number
of collected rings does not prove that the same objects were collected.

The launcher uses a separate invitation format. During play it exchanges
a frame number and a quantized pad with the peer. Both sides apply the
same quantization to local and remote input. Only the developer probe sends
diagnostic digests or compares ring statistics.

In a supported opening-stage run, the live probe gives positive pause
menu animation updates a fixed 1/30-second step. The engine can otherwise
advance that animation by slightly different amounts even with fixed
physics. A one-tick change in when the menu closes can change how long a
held direction moves the player and which rings they reach. The probe
checks both the UI update and animation functions before connecting.
Controller events with zero elapsed time, other callers and regular
gameplay retain their original timing.

Other modes and the explicit `1 @resume` marker still require neutral
pads for alignment. Check the per-player traces for divergence as usual.

### Read the results

The samples describe the preceding swap, before applying the new pair.
The final stop includes one last observation. `reads` compares the ordered
controller calls including their results and status bytes. `heroes`
compares the sampled human flags, states and speeds. `unavailable` means
neither side had a usable sample, and `one-sided` means only one did.
`coop=both` indicates both games detected two players. It does not verify
positions, level identity or the rest of the simulation. A matching pair
digest alone cannot establish any of these.

## What remains for rollback

[ChaotixRecompiled](https://github.com/YuutaTsubasa/ChaotixRecompiled/blob/3758e60/docs/NETPLAY.md)
compares synchronized machine state after agreeing on inputs. This probe
only compares selected observations. Matching runs still leave most memory,
floating-point state, other threads, outstanding I/O, audio and GPU work
untested. Before enabling prediction, establish a repeatable tick and clock,
record all player inputs per tick, capture and restore the complete relevant
state at a safe boundary, then replay from a previous checkpoint. Verify the
same outcome and measure the CPU and memory cost. Keep saves and other
external side effects isolated from speculative frames.

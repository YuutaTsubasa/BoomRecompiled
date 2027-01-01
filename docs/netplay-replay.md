# Rise of Lyric replay probe

Before testing rollback, check whether two local executions consume the same
controller input and arrive at the same observed state. The probe is opt-in
and requires a developer build with the headless [story runner](rol-story.md).
It adds no network service. Keep game files, logs, routes, captures and saves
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
waits and live controllers. The probe option also clears `BOOM_REMOTE_PLAY`
for the child process.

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

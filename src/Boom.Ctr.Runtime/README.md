# 3DS runtime notes

## Generated code

The ARM and Thumb emitters call the public register fields, arithmetic operations and guest dispatch entry points by name. Existing local builds also read the field `Guest.Tracing`. Keep that binary interface stable when changing implementation details. The loader sets tracing from `BOOM_TRACE` when the guest starts.

Guest addresses are offsets into a 4 GiB reservation. Mapped pages are tracked in a bitmap with one bit per 4 KiB page. A memory map may start or end partway through a bitmap byte. Preserve other mappings in both boundary bytes. The shared-page and IPC layouts are little-endian.

## Scheduling and display

An application-core thread hands the core back before blocking. Waiters acquire ready objects under the scheduler lock. Lower priority numbers run first, with ties resolved by queue order. An address-arbiter wake selects specific waiters so an unrelated monitor pulse must never complete the wait.

The guest consumes the GSP interrupt queue using exclusive word operations. Publish updates to its header with compare-and-exchange. Leave capacity for transfer completions while the GPU starts. During launcher preloading, only the SDL main thread should reveal the child window and open audio. Filter held confirmation buttons when handing input to the game.

The two US releases dispatch their first world-map states indirectly. The introductory logo shortcut checks the program ID, state address and caller before updating the state age. The two original timing fields must still be zero.

## Shattered Crystal visibility

Shattered Crystal builds separate matrices for scene visibility and the rotated LCD. The vertex shader widens the LCD image. During scene setup, the runtime widens the visibility frustum by the same factor before the game selects objects to draw. The two return addresses in the ARM call stack distinguish this calculation from the render and camera update passes. The lower screen uses a different aspect ratio and the HUD uses a separate far plane.

## Audio and video

The DSP reads the latest shared-memory region and writes status to the other one. Every 160-sample frame at 32,728 Hz mixes up to 24 PCM8, PCM16 or ADPCM voices, applies rate conversion, filters and gain ramps, and exchanges auxiliary buses with the game. Delay and reverb remain unimplemented. The accepted playback rate is capped at 64 input samples per output sample.

Y2R copies transfer units separated by optional gaps. Wide planar inputs carry their sample in the high byte. A tiled output uses Morton order within each 8 by 8 tile. Keep linear, packed YUYV and subsampled inputs in regression coverage.

## Local diagnostics

`BOOM_CHECKED` enables guest memory checks. `BOOM_SNAPSHOT` and `BOOM_SNAPSHOT_EVERY` control thread snapshots in seconds. Trace files, audio dumps, save data, memory dumps and any locally generated game code must stay outside version control.

# Synthetic regression tests

From the repository root with the .NET 11 SDK, run

```sh
dotnet run --project tests/Boom.Tests -c Release
```

The runner prints each passing case and exits with a nonzero status on the
first failure. It uses the existing project dependencies. All inputs are
constructed in memory, so the tests run without a ROM, keys, game builds,
a display or an audio device.

- **Shaders** — exercise PICA varying locations, a GX2 instanced attribute,
  a texture fetch and shader resource bindings. Synthetic GFD files check
  variant selection, search limits, stale or malformed source blocks,
  incompatible registers, invalid lengths and truncated programs. The optional
  [compiler check](../docs/building.md#development-checks) also links the
  stages and validates SPIR-V using the Vulkan SDK.
- **ARM and Thumb** — discover a call across instruction sets, sample 65,536
  ARM conditional branch encodings, check instruction widths for all 65,536
  Thumb first halfwords with a fixed suffix, and verify signed branch targets
  and BL/BLX alignment.
- **PowerPC** — load a synthetic big-endian ELF, check the 16,384 aligned
  relative conditional branch displacements and exercise absolute, linked
  and indirect transfers. Compile and run a synthetic `setjmp` and
  `longjmp` pair to check where execution resumes and which value it returns.
- **CPU runtimes** — compare carry, borrow and signed overflow with wider
  arithmetic, then check shifts, floating-point register aliases and
  condition register updates.
- **Animated titles** — load the embedded layout and create a scene without
  opening a game image or initializing a display. Check RoL frame timing,
  PCM samples and loop bounds, silent playback and malformed stream rejection.
- **Formats and display** — exercise bounded reads, overlapping BLZ copies,
  layout cycling, centering on square and ultrawide monitors, 3DS stage
  hints and separate 1920×1080 and 1240×1080 displays. Verify that only
  the touch image accepts input, excluding its letterbox bars. Test automatic
  and explicit assignments, conflicts, swaps, unavailable monitors, a third
  monitor and independent settings across game launches.
- **Recompiled menu** — exercise both stick press orders, held buttons,
  separate controllers, standalone stick actions and repeated layout
  exchanges between the game and the launcher. Check that normal pause
  navigation and confirmation inputs do not trigger the shortcut.
- **Platform integration** — check overlapping 3DS and Wii U memory mappings,
  title and preload notifications, activation, disconnects and cancellation
  before the game connects. These tests need a 64-bit process and local pipes.
- **GPU shutdown** — stop the 3DS queue with a command in progress. Verify
  that nested work completes, a failing command releases its caller, duplicate
  presents coalesce, and submissions after shutdown return without running.

## Offscreen draws

These optional local tests exercise both guest shader generators on a GPU.
They use a two-by-two RGBA texture, one oversized triangle and an asymmetric
scissor rectangle. Each runner checks all 3,072 pixels, including the clear
border and the discarded lower-right quadrant. Alpha 128 must pass and
127 must fail. A mismatch reports the first failing pixel and exits nonzero.

Run from the repository root with the .NET 11 SDK, `glslangValidator` and
`spirv-val` on PATH. The readback options run independently of the normal
suite so they work without guest memory support. They run the specified local executable
once per shader pair in a fresh temporary directory. Only use the executable
you built. No ROM, game assembly, window or audio device is needed.

### Native 3DS runtime

On Windows x64 with the [native backend prerequisites](../docs/building.md#native-vulkan-for-3ds),
run `./tools/build-ctr-vulkan.ps1 -Test` from the repository root.
This compiles the runtime DLL and runs the same C implementation offscreen
in a test executable. It resizes the target, round-trips packed D24S8,
draws an indexed triangle with a negative base vertex and samples it in
a second pass using LCD push constants. It reuses an unchanged uniform, checks the pixel after a write and
checks a fresh upload after readback. The test checks every output pixel
and tears down the device without requiring a surface or any game files.

### Native Wii U runtime

On Windows x64 with the [GX2 prerequisites](../docs/building.md#native-vulkan-for-wii-u),
run `./tools/build-gx2-vulkan.ps1 -Test`. This uses the same implementation
as the game DLL. It verifies a BC1 texture round trip, channel swizzle,
D24S8 clear and readback, per-stage resource bindings, an instanced indexed
triangle strip with restart, two simultaneous color outputs including an
array slice, the final framebuffer blit, independently resized TV and GamePad
buffers and isolated clears of 3D texture slices.
It also measures the bytes staged for 32 draws sharing one 512 KiB vertex
buffer and checks invalidation after writes, readback and arena rollover.
No ROM or window is needed.

On a Windows desktop, the following test opens two hidden Vulkan windows for
Wii U, alternates presentation and resizes the secondary window. Run it after
building the GX2 module above.

```powershell
dotnet build tests/vulkan/Presentation.csproj -c Release -p:Backend=Wiiu -o __work__/gx2-vulkan
& ./__work__/gx2-vulkan/Presentation.exe --vulkan-wiiu
```

### Android arm64

With the [Android prerequisites](../docs/building.md#android-arm64), run
`./tools/build-android-vulkan.ps1 -Test` in PowerShell. This generates
`ctr-smoke` and `gx2-smoke` in `__work__/android-vulkan/out`. Run these
executables on your own arm64 device using ADB from a writable executable
test directory. They need no APK or game files. Both exercise unscaled
depth copies and nearest-neighbor scaling with a vertical flip. The latter
uses CPU staging on drivers without depth blits. On GX2, the destination
stencil must remain intact.

For the picker, install the developer APK on an empty profile. Tap Settings,
switch between the three layouts, press Android Back and tap a gray panel.
The import instruction should appear and no game should launch.

### Apple Silicon

With the [macOS prerequisites](../docs/building.md#macos-on-apple-silicon),
run `./tools/build-macos.sh test` for both offscreen tests. On M1 these
exercise the conversion between packed guest D24S8 and host D32FS8.
Run `./tools/build-macos.sh present` from a graphical session for the
managed bindings, hidden SDL surfaces and swapchain recreation. Both
commands use synthetic data only.

### Vulkan

Use a Vulkan 1.0 driver, Vulkan headers and loader, and a C11 compiler.
In an x64 Visual Studio developer PowerShell with the Vulkan SDK installed, run

```powershell
New-Item -ItemType Directory -Force __work__/gpu-tests
cl /std:c11 /D_CRT_SECURE_NO_WARNINGS /I"$env:VULKAN_SDK\Include" tests/vulkan/readback.c /Fo:__work__/gpu-tests/readback.obj /Fe:__work__/gpu-tests/readback.exe /link /LIBPATH:"$env:VULKAN_SDK\Lib" vulkan-1.lib
dotnet run --project tests/Boom.Tests -c Release -- --vulkan-readback __work__/gpu-tests/readback.exe
```

On Linux with the Vulkan development package installed, run

```sh
mkdir -p __work__/gpu-tests
cc -std=c11 -Wall -Wextra tests/vulkan/readback.c -lvulkan -o __work__/gpu-tests/readback
dotnet run --project tests/Boom.Tests -c Release -- --vulkan-readback __work__/gpu-tests/readback
```

The Vulkan command also writes a synthetic indexed PICA triangle strip in
the local replay format and checks the resulting 32 × 16 image. It exercises
index rebasing, UV orientation and alpha discard without game data. A second
case starts with a colored target, applies two overlapping draws, and checks
both intermediate and final images. It uses different viewports and scissors,
source-alpha blending and a masked green channel.

The Vulkan suite also composites a 1280 × 720 display twice using the
[3DS display shaders](../src/Boom.Ctr.Runtime/LcdShaders.cs). The inputs
include a regular top image, a rotated 2× top image and a cropped touch
overlay with rounded corners. A narrow subtitle strip places two samples
on opposite sides of the green outline threshold. A CPU calculation checks the position,
orientation, overlap and black margins independently of the shaders.

A separate 320 × 240 striped pattern scales to 912 × 684, the size of
the touch map in Single Screen mode. The CPU reference uses integer
weights and rounds after both dimensions. The Vulkan shader samples
four neighbors and keeps intermediate values in floating point to
avoid accumulating rounding errors on sharp edges. OpenGL continues
to use hardware filtering for the main image.

Two more cases use a queue supporting both graphics and compute. They
convert asymmetric RGBA patterns to the two screens via BGR8 and RGB565.
Each screen must exactly match the CPU reference, including the area
outside any visible crop. The same images feed the compositor.

### Local LCD comparison

Use only a local diagnostic build on the maintainer desktop. Keep the game,
the separate save directory and all output under ignored local paths.
Never upload screenshots, textures, binaries or translated shaders to a PR,
CI, a release or cloud storage.

1. Build the isolated runtime as described in [step 1 below](#local-pica-draw-comparison).
2. In a fresh working directory under `__work__/`, set `BOOM_PICA_REPLAY=lcd`
   for the isolated game process. Pass `--capture-layout --screenshot 1200`
   and choose `--layout Single`, `Inset` or `SideBySide`. Choose a frame number
   that shows content. The frame number is a display tick and can land during loading.
3. Exit the game. Alongside the usual BMPs, `layout_1200/` contains
   `lcd.bin`, `lcd.vert` and `lcd.frag`. Capture skips an existing directory
   or a frame with the expanded touch pointer visible. With `runner` set to the
   absolute path of the Vulkan executable, run the following commands inside that directory.

```sh
glslangValidator -V -l lcd.vert lcd.frag &&
spirv-val --target-env vulkan1.0 vert.spv &&
spirv-val --target-env vulkan1.0 frag.spv &&
"$runner" lcd
```

The Vulkan pass uploads both actual LCD textures, binds the source for each
layer and applies its crop, viewport, rotation and style in order. OpenGL's
composited image is used only for comparison. The check rejects a uniform
reference, requires opaque output and allows at most one level of RGB
rounding per channel. It covers final composition only. The game still
renders the two source images using OpenGL.

### Local display transfer comparison

Follow the [LCD comparison](#local-lcd-comparison) precautions and steps
with `BOOM_PICA_REPLAY=transfer` and `--resolution-scale 1 --layout Inset`.
The diagnostic records native RGBA8 targets before the display transfer.
It pairs each screen with a transfer by framebuffer address, width,
stride and format. It skips a capture when either source is missing,
the top screen uses a scaled texture or the formats differ.

| Transfer dimensions | LCD format | Top | Bottom |
| --- | --- | --- | --- |
| 240 × 400 | BGR8 | 400 × 240 | 320 × 240 |
| 256 × 512 | RGB565 | 400 × 240 | 320 × 240 |

The transfer starts at the top of the render target. A 240 × 320 touch
target fills the first 320 columns of the 240 × 400 transfer, leaving the
unused part zeroed. A 256 × 1024 target supplies its top 512 rows.
The capture skips a target that cannot cover all visible columns.

In a fresh capture directory containing `transfer.bin` and `transfer.comp`
alongside the LCD files, run the following commands.

```sh
glslangValidator -V -l lcd.vert lcd.frag &&
glslangValidator -V transfer.comp &&
spirv-val --target-env vulkan1.0 vert.spv &&
spirv-val --target-env vulkan1.0 frag.spv &&
spirv-val --target-env vulkan1.0 comp.spv &&
"$runner" transfer
```

The compute pass crops the source padding, turns columns into upright
rows and expands packed color to opaque RGBA8. The runner uses the two
screen images in `lcd.bin` only as byte-for-byte references. A difference
on either screen fails the test even if the final layout hides it. Only
the scaled composite allows one level of RGB rounding per channel.
For each requested display tick, the diagnostic pairs each screen with
the transfer that had completed when that screen started reading its
framebuffer. The two transfers can finish on different ticks. It saves
the source pixels at display read time so a later write to the same
address cannot replace the captured input before composition.

Look for `[lcd]` in the local runtime log. A `Matched` line gives the
display tick, screen index (0 for top, 1 for touch) and transfer completion
tick. The capture skips the pair if either screen fails a check.

| Result | Meaning |
| --- | --- |
| `Missing` | No compatible source is available for this framebuffer. |
| `Writing` | A transfer is still in progress. |
| `Replaced` | A different transfer finished during the screen read. |
| `Changed` | The packed framebuffer bytes differ from the completed transfer. |

The comparison uses the packed guest bytes before any Vulkan work. It
cannot detect a temporary change that was undone before the check. The
runner still checks the generated screens against the displayed pixels
independently. It does not replay intermediate guest writes.

### Local PICA draw comparison

This optional diagnostic is for the maintainer's desktop only. Keep the
entire working directory under `__work__/`. Each capture includes translated
shaders, vertices, uniforms, a texture and OpenGL pixels. Never upload, sync,
attach, package or run these files in CI. Only replay files you generated
yourself on this computer.

1. Use a separate local game build and save directory. Build the 3DS runtime
   with `dotnet build src/Boom.Ctr.Runtime -c Release -p:BoomPicaReplay=true -o __work__/gpu-tests/runtime`.
   Put that runtime DLL beside the isolated game executable. Ordinary builds
   omit both hooks and the capture writer.
2. Run the isolated game with `--main-menu` and `BOOM_PICA_REPLAY=1` in
   its process environment. Use a fresh working directory under `__work__/`.
   Once startup releases the menu, the diagnostic tries up to 48 unlit draws
   using only 2D texture unit zero. It saves the first result with at least
   256 nonzero pixels and two distinct nonzero colors. An existing
   `pica-replay/` directory disables capture. Exit the game before replay.
3. Set `runner` to the absolute path of the Vulkan executable built above.
   In the new `pica-replay/` directory run these commands in order, stopping
   at the first failure.

```sh
glslangValidator -V -l draw.vert draw.frag &&
spirv-val --target-env vulkan1.0 vert.spv &&
spirv-val --target-env vulkan1.0 frag.spv &&
"$runner" replay
```

Use the same driver for both APIs. The selected draw can vary with startup
timing. Both passes use an isolated RGBA8 target, a full viewport and
clamp-to-edge sampling with the original min/mag filters. They omit depth,
stencil, culling, scissor and blend. The runner reports exact matches and
the largest byte difference. A change between zero and nonzero RGBA, an
empty reference or a channel difference above one fails replay. The two
original synthetic tests still require exact matches. This comparison
covers one draw and does not switch the launcher or game renderer.

### Two consecutive PICA draws

Use the same desktop-only setup and privacy rules as above. Select 1× render
scale and set `BOOM_PICA_REPLAY=pair` for the diagnostic process. In a fresh
working directory the probe looks for two adjacent commands in the same
frame on the same color surface. Both must use the supported single-texture
path and each must change at least 16 pixels. If the first 48 candidates do
not yield a pair, no complete capture is produced.

The diagnostic copies the original RGBA8 destination before the first draw.
OpenGL renders both commands in isolation using the original viewport,
inclusive scissor, color write mask, separate RGB/alpha blend equations,
factors and constant. It still uses clamp-to-edge and omits depth, stencil
and culling. This covers color composition only.

The capture contains two single-draw payloads in `pica-replay/` and its
`second/` subdirectory. The additional `pair.bin` holds both raster states
and the initial destination. After exiting the game, run from `pica-replay/`
with the absolute path to the Vulkan test executable in `runner`.

```sh
set -e
for dir in . second; do
    (cd "$dir" &&
        glslangValidator -V -l draw.vert draw.frag &&
        spirv-val --target-env vulkan1.0 vert.spv &&
        spirv-val --target-env vulkan1.0 frag.spv)
done
"$runner" pair
```

Vulkan uploads the initial destination once. The second draw loads the
same Vulkan image after the first readback. Each stage is compared against
its own OpenGL result with the same tolerance as single-draw replay. Both
must pass. The test waits for each readback and does not measure frame rate.

### Depth, stencil and back-face culling

The optional Vulkan test also uses a synthetic D24S8 attachment. It tests
masked stencil compare and writes, all three stencil outcomes, depth writes
and a read-only second pass. It reverses the winding for both draws and
checks that back faces leave every attachment unchanged. These cases
require Vulkan support for D24S8 attachment and transfer operations.
In depth mode the runner uses the OpenGL last-vertex convention when
Vulkan 1.1 and the `VK_EXT_provoking_vertex` feature are available. It
reports a first-vertex fallback otherwise. Both use the same thresholds.

For a desktop-only game comparison, follow the pair procedure above with
`BOOM_PICA_REPLAY=depth` and run `"$runner" depth` instead of `"$runner" pair`.
This mode requires the same native-resolution color and depth surfaces
across both draws. The first draw must also change depth or stencil.
The original depth, stencil and culling state is active on the isolated
target. The extra local `depth.bin` contains both states, the initial
packed depth/stencil image and the two OpenGL reference images. Keep it
under `__work__/` with the other private capture files.

Vulkan loads the initial D24 and S8 planes once. The runner checks the
color comparison, the set of pixels whose depth changed, each depth
value (at most one D24 step apart), and every stencil byte (exact).
Any failed comparison gives a nonzero exit status. Depth interpolation
can differ between drivers even when the same pixels change. Retain
failing inputs locally to distinguish arithmetic changes from different
draw selection on subsequent launches.

### Three to eight consecutive PICA draws

Use the desktop-only depth procedure with `BOOM_PICA_REPLAY=sequence`.
The diagnostic keeps the first run of three or more qualifying draws.
It stops at eight draws, a gap, a frame or surface change, or the end
of the 48-attempt budget. Each draw uses one texture and changes at least
16 color pixels. The first must also change depth or stencil. Shorter
runs are discarded. A run below eight draws needs a subsequent command
or the end of the attempt budget to finish the capture.

After exiting the game, run from the private `pica-replay/` directory.
Keep all numbered folders and `sequence.bin` together under `__work__/`.

```sh
set -e
for dir in draw-*; do
    (cd "$dir" &&
        glslangValidator -V -l draw.vert draw.frag &&
        spirv-val --target-env vulkan1.0 vert.spv &&
        spirv-val --target-env vulkan1.0 frag.spv)
done
"$runner" sequence
```

The runner uploads the initial color and D24S8 images once, then checks
each numbered draw against its own OpenGL result. A later match cannot
clear an earlier failure. The synthetic eight-draw test writes four
adjacent bands, then checks four full-screen draws that depend on the
previous stencil value.

### Independent PICA texture units

The Vulkan synthetic suite also draws a 32 × 16 target with three
independent samplers. The first draw combines repeating red, linearly
magnified green and mirrored blue. The second uses only units 0 and 2,
in reverse file order. It minifies red, shares the second coordinate
set with unit 2 and checks a white border on the vertical axis.

Two optional desktop capture modes preserve the original per-unit
samplers. Use the same private working directory rules as above.

| `BOOM_PICA_REPLAY` | Capture | Compile and run |
| --- | --- | --- |
| `multi` | One isolated draw with two or three enabled 2D textures | Follow the single-draw procedure and run `"$runner" replay` |
| `samplers` | A depth sequence with one to three enabled textures per draw | Follow the numbered folder procedure and run `"$runner" sequence` |

Both write PIC2 payloads with explicit unit numbers, dimensions, filters,
wrap modes, border colors and RGBA8 texels. A sequence may use only one
unit throughout. Scenes without a qualifying draw produce no capture in
`multi` mode. Lighting, projected and cube textures are excluded. Border
sampling supports transparent black, opaque black and opaque white.
The earlier modes still write PIC1 files with clamp-to-edge sampling.

### PICA fragment lighting

The synthetic Vulkan suite checks three draws on the same 32 × 16 target.
The first writes depth and shades a checkerboard with an unsigned lookup.
An unlit draw covers it in white. The last uses a signed lookup with a
different slope. Both later draws require equal depth. The expected
colors include ambient, diffuse and specular contributions.

For local comparison, follow the same desktop-only rules and use a fresh
working directory at 1× scale. Both modes can sample during startup.

| `BOOM_PICA_REPLAY` | Capture | Compile and run |
| --- | --- | --- |
| `lighting` | One isolated lit draw with at least 128 nonzero pixels and two nonzero colors, within 48 attempts | Use the single-draw procedure and `"$runner" replay` |
| `lit-sequence` | One to eight draws starting with lighting and a depth or stencil change | Use the numbered folders and `"$runner" sequence` |
| `lit-transition` | Two to eight draws starting with lighting and including a visible unlit draw | Use the numbered folders and `"$runner" transition` |

Both sequence probes space starting attempts at least eight frames apart
to avoid spending all 128 attempts on a small opening effect. The first
draw must change at least 256 color pixels and update depth or stencil.
In `lit-sequence`, each adjacent draw must
change at least 16 and use the same frame and attachments. A break ends
the run, so a lone lit object can be checked with its original depth.
The PLS1 header identifies this case. Ordinary PSQ1 sequences still
require at least three draws.

The display counter can advance while the GPU processes adjacent commands.
`lit-transition` follows draw order across these ticks. Before each
continuation it reads the live RGBA8 and D24S8 attachments. Every byte
must match the preceding isolated OpenGL result. A different attachment,
a skipped command or a mismatch ends the run. Draw numbering includes
skipped commands and is independent of the periodic statistics reset.

This mode keeps small and fully occluded draws in order. It saves a PLS1
run only if a later unlit draw changes at least 16 color pixels. The
`transition` runner checks that at least 16 of the same pixel positions
change on that draw in both OpenGL and Vulkan. It also applies the usual
color, depth and stencil checks to every draw. A lit-only capture or a
run with no qualifying transition fails this check.

Lit draws use PIC3, which appends 57 four-component lighting vectors and
a 256 × 24 RG32F lookup texture after the PIC2 texture records and before
the reference image. Unlit draws in the same run use PIC2. The 2D texture
and border restrictions above still apply. Keep all captures under
`__work__/` on the maintainer's desktop.

### Metal

On an Apple Silicon Mac with Swift and `spirv-cross` on PATH, run

```sh
mkdir -p __work__/gpu-tests
xcrun swiftc tests/metal/Readback.swift -o __work__/gpu-tests/readback-metal
dotnet run --project tests/Boom.Tests -c Release -- --metal-readback __work__/gpu-tests/readback-metal
```

The harness flips vertex Y during translation to Metal so the texture
orientation matches the positive-height Vulkan viewport. This test uses
the synthetic shader interfaces only. It does not launch any games.

These checks cover selected translation and runtime behavior. Run actual
gameplay and rendering checks separately on the maintainer's desktop.

## Desktop and mobile previews

Use clean, writable directories and synthetic inputs. Disable audio with
`SDL_AUDIODRIVER=dummy`. Keep device tests and packaging local. Before a
preview, record the revision, host, toolchain and which checks actually ran.

| Target | Check | Expected result |
| --- | --- | --- |
| Windows x64 | Build Release, run `tests/Boom.Tests` with `--validate-shaders` and `tools/build-ctr-vulkan.ps1 -Test` and `tools/build-gx2-vulkan.ps1 -Test`. | Shader compilation, depth-only copy with preserved stencil, texture fallback and LCD readback pass. |
| Linux x64 | Run the same managed suite on Linux. Record the driver and whether this was WSL. | Layout and repeated settings pipe exchanges pass. |
| macOS arm64 | Run the managed suite, then `./tools/build-macos.sh test` and `./tools/build-macos.sh present`. | Both backends read back correct pixels and resize in a graphical session. |
| Android arm64 | On an idle test device, run `./tools/build-android-vulkan.ps1 -Test` then `./tests/android/vulkan.ps1 -Serial SERIAL`, replacing SERIAL with the ADB device ID. | The three isolated probes check CTR, GX2 and forced software BC. They remove their own test executables. Test the picker and resizing separately. |
| iOS arm64 | Use [the iOS setup](../docs/building.md#ios-arm64). Run `bash tests/ios/smoke.sh DEVICE_TYPE RUNTIME` with installed simulator identifiers. | Both synthetic imports present, resize and return to the picker. Check an unsigned device build separately. |

For each [verified desktop preview](../docs/building.md#local-desktop-preview-checks),
extract into a new directory on the target system. Set `SDL_VIDEODRIVER=dummy`
for this one check and run the root executable with `--no-preload --screenshot`
followed by a path for a temporary BMP. Check for a 1280×720 picker with
three unbound panels. Clear the dummy video driver before GPU tests.

For the Windows x64 portable preview, also test with only the Windows system
directory on the player's PATH, an empty DOTNET_ROOT and a fresh bundle cache.
With your own US copies on the local test PC, prepare each title, restart the
launcher and check that each title still opens. Check both OpenGL and Vulkan.
Interrupt a preparation and check that it can be retried. Keep the local
outputs private. Only the synthetic compiler test may run in source checks.

These checks do not establish game compatibility. Before a release, test
real saves and input on authorized hardware, including Esc, F1, L3 + R3,
resume, confirmed exit and return to the picker. Check maps and hints on
3DS, plus the Wii U GamePad layout. Record any missing device, signing,
audio or gameplay coverage in the release notes.

### Mobile import checks

Run `python tests/test_ios_preview.py` with Python 3.12 to check local
personalization, archive permissions, device metadata and rejection of
untrusted inputs. Use `bash tests/ios/smoke.sh DEVICE_TYPE RUNTIME --preview`
on the Mac to exercise the XML trust list and signed-bundle lookup.

The Android stream parser can be checked with JDK 17 without a device.
Use a fresh output directory for each run.

~~~sh
javac -d __work__/checks src/Boom.Android/ImportFiles.java tests/android/ImportTests.java
java -cp __work__/checks org.boomrecompiled.dev.ImportTests __work__/test-inputs
~~~

This checks the per-game file order, hashes and interrupted updates. Test
the USB transport separately on an idle, authorized Android device.

## Widescreen and interpolation

The main suite checks six HUD anchors, 3DS projection, touch bounds, independent
preferences, deadlines at 60 and 120 Hz and restart after a long gap.
On a desktop with OpenGL 4.5, run
`dotnet run -c Release --project tests/opengl/Interpolation.csproj`
for an offscreen motion, static HUD and cut test. Both native Vulkan smoke
tests use the same moving stripe. Run the Vulkan presentation harness with
`--interpolate 60` and `--interpolate 120` to exercise both swapchains.

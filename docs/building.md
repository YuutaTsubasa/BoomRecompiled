# Building Sonic Boom Recompiled

[English overview](../README.md) · [繁體中文](../README.zh-TW.md)

## Linux x64 preview

Use a separate writable checkout on Linux x64 with the .NET 11 SDK,
PowerShell 7 and a driver providing OpenGL 4.5 core. Run these commands
from the project root. Replace the example with your own [supported image](local-games.md#supported-versions).
See [local game builds](local-games.md) for the other two games.

```sh
dotnet build BoomRecompiled.slnx -c Release -m:1
dotnet run --project tests/Boom.Tests -c Release --no-build
pwsh -File ./scripts/build-game.ps1 -Game sc -Image "/path/to/sc.cci"
./src/Boom.Launcher/bin/Release/net11.0/BoomRecompiled
```

Build the game locally on the same system. Windows executables and the
Windows ReadyToRun cache are not used. Keep the game image available.
Choose it on the gray panel and select the panel again to play. The launcher
hides while the game window is open. Close the game to return to the picker.
Use `--no-preload` to disable background loading.

The [Rise of Lyric title](#animated-titles) uses your local game build.
The new decoder path has been tested on Windows x64 only.

Testing used Ubuntu 22.04 under WSL, an isolated X11 display, Mesa software
rendering and existing locally generated game assemblies. All three games
reached their menus and returned to the picker. Native Linux GPU performance,
audio playback and a fresh Linux game build still need verification.

## macOS on Apple Silicon

This experimental source build targets arm64. Use an arm64 .NET 11 SDK,
Xcode command line tools and Homebrew in `/opt/homebrew`. Install the
`molten-vk`, `vulkan-headers` and `glslang` formulae. PowerShell 7 is needed
only for the local game build. Run from a writable checkout on the Mac.

```sh
dotnet build BoomRecompiled.slnx -c Release -m:1
dotnet run --project tests/Boom.Tests -c Release --no-build
./tools/build-macos.sh test
./tools/build-macos.sh present
./src/Boom.Launcher/bin/Release/net11.0/BoomRecompiled --no-preload
```

These steps need no game files. `test` compiles both native modules and
checks synthetic images on the GPU. `present` needs a graphical session.
It loads the modules through the game bindings and presents to hidden SDL
windows. The final command opens the three empty panels in a fresh checkout.

To try a game on your own Mac, quit the launcher, then follow the
[local game instructions](local-games.md). For example, with your own
matching US image of Shattered Crystal, run the following.

```sh
pwsh -File ./scripts/build-game.ps1 -Game sc -Image "/path/to/sc.cci"
./tools/build-macos.sh install
./src/Boom.Launcher/bin/Release/net11.0/BoomRecompiled
```

`install` builds and copies the matching `.dylib` beside each locally built
game in `__work__`. Repeat after adding a game or changing the native code.
Keep Homebrew dependencies installed. The script does not bundle them.
Use a separate checkout from Windows and Linux. Select the matching image
in the launcher, then select its panel again to start.

Games automatically use Vulkan 1.3 through MoltenVK and Metal. The picker
uses SDL's default renderer. It hides when the game is ready and returns
when the game closes. All three games offer separate windows for the main
and touch views. Keep the runtimes and native modules up to date together.

The M1 checks covered the empty picker, pipes, 16 KiB host pages, synthetic
GPU readback and presentation for both runtimes. Local recompilation from
game images, gameplay, audio and multi-display behavior still need testing.
This is a development build without an app bundle or distribution signing.

## Android arm64

Downloaded the preview APK? Follow the [mobile guide](mobile-preview.md).
Its USB importer takes `-Preview`. The steps below are for the separate
developer app and its private debug storage.

This is a local developer build for Android 13 or later with Vulkan 1.3.
It uses SDL3, .NET 11 CoreCLR and a separate Android process for each game
session. The launcher and both runtimes share a single APK. No game images,
keys, recompiled games or generated game code belong in it.

### Build the developer APK

Use a short checkout path without spaces on Windows x64. The build uses
PowerShell 7, Python 3.12, .NET 11 SDK, JDK 17, Android SDK platform 35,
Build Tools 36.0.0 and NDK 29.0.13599879. Use the standard SDK and JDK
locations configured through `ANDROID_HOME` and `JAVA_HOME`. The build
expects the standard Android debug keystore at `~/.android/debug.keystore`.
The .NET Android workload and Gradle are not needed.

```powershell
python tools/build-android.py
adb devices
adb -s SERIAL install -r ./__work__/android/Boom-dev.apk
```

Replace `SERIAL` with your own USB device. The first build downloads a
pinned Microsoft runtime pack, checks its SHA-256 and compiles the NDK's
Shaderc libraries locally. The debug APK is for personal testing only.
It requests Internet access for the release check and no shared-storage permissions. Keep USB debugging
limited to computers you trust. Do not redistribute the APK or its data.

Tap **No File** to [import a ROM on the device](mobile-preview.md) or
use the optional ADB workflow below. An ADB install takes precedence over
the previous picker import for that game. Use **Change ROM** in Settings
to select another image.

### Import from your computer

Close the launcher and game before importing. Run one command per game,
using the matching [US image and local keys](local-games.md) you own.

```powershell
./tools/install-android-game.ps1 -Serial SERIAL -Game sc -Image "./__ROMs__/sc.cci"
./tools/install-android-game.ps1 -Serial SERIAL -Game fi -Image "./__ROMs__/fi.3ds"
./tools/install-android-game.ps1 -Serial SERIAL -Game rol -Image "./__ROMs__/rol.wux"
```

This runs the existing local verification and recompilation script. The
importer streams only that game's inputs and assembly into private app
storage using ADB, then checks each file's SHA-256 before replacing the
installed inputs. For Wii U the two local key files are included in this
private transfer. Keep enough free space for a second copy during updates.
The importer leaves the `play` and `run` save directories alone. Uninstalling
the app or clearing its data removes imports, settings and saves.

Open **Boom Recompiled Dev** and tap the matching **No File** panel to
validate and bind the import. Select the panel again to enter the title
screen. The picker pauses while a game is open. Use Android Back to return.
The three layouts are Single Screen, Picture in Picture and Side by Side.
3DS starts at 1×. Use a gamepad for game controls. The touch interface
covers the picker and existing touch-screen actions. There is no virtual
gamepad, separate display or background game preload. Rise of Lyric uses
a static preview without launcher music because its desktop title worker
needs a separate desktop process.

Testing on an AYN Thor covered touch navigation, Android Back, the private
transfer with synthetic data, guest memory, GPU readback, presentation and
return from both synthetic game processes. Direct CCI and WUA imports and
game startup were also checked on Thor. Full gameplay, audio, controllers and
other Android GPUs are unverified.

## iOS arm64

Downloaded the unsigned IPA? Follow the [mobile guide](mobile-preview.md).
The developer build below uses fingerprints supplied at compile time.

This experimental development app targets iPhone and iPad in landscape on
iOS 16 or later. Use Apple Silicon, Xcode with an installed simulator runtime,
.NET 11 and its matching iOS workload. Build locally. The desktop solution
does not require any Apple tooling.

```sh
dotnet workload install ios
bash tools/build-ios.sh simulator
```

The build verifies pinned MoltenVK and glslang archives and builds a Metal-backed
Vulkan framework for each runtime. Install the resulting `BoomRecompiled.app`
from `platforms/ios/bin/Release/net11.0-ios/iossimulator-arm64/` on a simulator.
Without imports the three panels show **No File**.

For a synthetic test, pass installed identifiers from `xcrun simctl list`
to `bash tests/ios/smoke.sh DEVICE_TYPE RUNTIME`. It creates and removes a
dedicated simulator, checks the import fingerprint, guest memory and both
presentation paths, and saves picker screenshots in `__work__/ios/smoke/`.
No game files are required.

### Private device setup

1. On your own PC, use PowerShell 7 and the same source revision as the app.
   Run `./tools/prepare-ios-game.ps1 -Game sc -Image "./__ROMs__/sc.cci"`
   for a game you own. Use `fi` or `rol` with the appropriate
   [image and local keys](local-games.md). Allow room for a second image copy.
2. Copy **only** your own `__work__/ios-trust/<id>.sha256` into the same
   location in your local Mac checkout. Each fingerprint authorizes execution
   of one specific managed assembly. Never accept one from another person.
   Rebuild the app whenever a fingerprint changes.
3. Run `bash tools/build-ios.sh device -p:ApplicationId=YOUR_BUNDLE_ID`
   using your own development signing identity and provisioning profile.
   Install the development app with Xcode and open it once. Keep signing
   material outside the checkout.
4. Close the app. Use local USB storage and Files to copy the **game folder**
   `__work__/ios-import/Boom/<id>` into **On My iPhone (or iPad) → Boom
   Recompiled Dev → Boom**. Keep this data offline. Never use iCloud Drive,
   Git, CI or a shared build server. The app excludes imports and its private
   Application Support folder (including saves and settings) from backups.
   Deleting the app removes local saves.
5. Tap the matching panel to bind the import. Select it again to open the
   title and confirm to start. During play, touch with three fingers together
   or press L3 and R3 on one controller to return to the picker.

The app runs the locally translated C# through .NET 11 CoreCLR. There is
no game subprocess. Each launch permits one game session because static
runtime state, background threads and the guest mapping may survive a return.
Fully close and reopen the app to play again. Use a controller for gameplay.
Single Screen, Picture in Picture and Side by Side share one window. As on
Android, the picker skips preloading and the Wii U title movie and music.
Real games, device memory limits, audio and controllers remain unverified.
The Wii U backend requires eight color attachments. Without native BC texture
support it decodes BC1–BC5 on the CPU, increasing memory use. Devices without
mirror clamp use edge clamping, which can change sampling at negative coordinates.

## Trying Vulkan

Pass `--vulkan-launcher` on Windows or Linux to request SDL's Vulkan renderer
for the picker. The launcher reports the active renderer on standard error.
If Vulkan initialization fails, it retries with SDL's default renderer.
This switch leaves the games' graphics settings alone.

On Linux, open **Settings**, select a game, then change **Renderer** from
**Default** to **Vulkan (Zink)**. The launcher saves the choice per game and
discards any existing preload for that game. It sets
`MESA_LOADER_DRIVER_OVERRIDE=zink` only for that game's process.
**Default** preserves your environment.

[Mesa Zink](https://docs.mesa3d.org/drivers/zink.html) translates the games'
OpenGL calls to Vulkan. The 3DS and Wii U runtimes using Zink need an OpenGL
4.5 core context. Install Mesa with Zink and a compatible Vulkan driver.
Check the OpenGL renderer in `__work__/<game>/play/play.log` (or
`__work__/rol/run/play.log` for Rise of Lyric) for `zink`. If the game
fails to start, switch its renderer back to **Default**. If you already
exported `MESA_LOADER_DRIVER_OVERRIDE=zink`, unset it in the shell before
restarting the launcher to restore normal driver selection.

All three games reached their menus and returned to the launcher on Ubuntu
22.04 under WSL using Mesa's software Vulkan driver. Hardware performance
and full gameplay remain untested.

### Native Vulkan in the launcher

If your Windows x64 download includes a `Vulkan` folder, extract it next
to the launcher. With a compatible Vulkan 1.3 driver, you can select
**Settings → Renderer → Vulkan** before building the game. The portable
launcher loads the matching backend and Shaderc directly from this folder.
Keep it in place. The launcher works offline without Visual Studio or the
Vulkan SDK.

For a Windows x64 **source build**, build the launcher and your games from the same checkout.
Install the C++ tools and Vulkan SDK with Shaderc described under
[3DS](#native-vulkan-for-3ds) and check the additional [Wii U requirements](#native-vulkan-for-wii-u).
Close the launcher and games, including background preloads. From the repository root run

```powershell
./tools/install-vulkan.ps1
```

Use `-Game sc,fi` or `-Game rol` to install only selected games. The script
skips unbuilt games, builds and tests each required backend once, then copies
the module and Shaderc into the local game directories, including existing
ReadyToRun copies. Run it again after cleaning game outputs or updating the
native code. The SDK files stay out of Git.

In **Settings**, choose a game, highlight **Renderer** and press Left or Right
to switch between **OpenGL** and **Vulkan**. The launcher remembers the choice
per game and discards that game's old preload. The switch applies on the next
launch. Check for `[gpu] Vulkan 1.3` in the game's `play.log`. If the backend
cannot start, select **OpenGL** to recover. The launcher reports missing
modules or an older runtime before starting the game.

All three desktop games support all five layouts. For *Rise of Lyric*, update
both the game runtime and the native GX2 module before using Two Windows or
Dual Fullscreen. If the GamePad surface cannot be attached, the game switches
to Side by Side. The direct launch examples below use isolated save folders.

### Native Vulkan for 3DS

On Windows x64, install the Visual Studio C++ build tools and a Vulkan SDK
with Shaderc. Use a Vulkan 1.3 driver supporting dynamic rendering, D24S8 or D32S8
attachments and transfers, and an RGBA8 or BGRA8 UNORM presentation surface.
Run the [synthetic test](../tests/README.md#native-3ds-runtime) first.

```powershell
./tools/build-ctr-vulkan.ps1 -Test
```

After [building a 3DS game](#shattered-crystal-or-fire--ice), use the
same `$id`, `$dir` and `$image` variables from that step. Run from the repository
root. The game uses the working directory for saves and logs.

```powershell
$bin = Resolve-Path "$dir/gen/bin/Release/net11.0"
$exe = @{ sc = "ShatteredCrystal"; fi = "FireAndIce" }[$id]
$game = Resolve-Path $dir
$card = Resolve-Path $image
Copy-Item ./__work__/ctr-vulkan/boom_vulkan.dll, ./__work__/ctr-vulkan/shaderc_shared.dll $bin -Force
$play = New-Item -ItemType Directory -Force "$dir/vulkan-play"
Push-Location $play
try {
    & "$bin/$exe.exe" "$game" --cci "$card" --vulkan-3ds --layout Single --resolution-scale 1 --log play.log
} finally {
    Pop-Location
}
```

Look for `[gpu] Vulkan 1.3` in the log. Remove `--vulkan-3ds` to use OpenGL.
The option is specific to the generated 3DS executable. A failed Vulkan
request exits with graphics error 4. Even with `--headless`, this path uses
a hidden SDL window and requires a desktop session.

The backend compiles PICA shaders on demand and renders both LCDs through
Vulkan. It shares the existing layout and guest memory code with OpenGL.
Readbacks and presentation wait for the queue, so frame pacing and first
use of shaders can be slow. Sampler border colors are limited to transparent
black, opaque black and opaque white. Keep local captures, logs, generated
files and SDK binaries out of source control.

### Native Vulkan for Wii U

On Windows x64, use the same Visual Studio C++ tools, Vulkan SDK with
Shaderc and Vulkan 1.3 features as the 3DS backend. The Wii U path also
requires BC texture compression, anisotropic filtering, mirror clamp,
depth clamp and independent blending with eight color attachments.

Run `./tools/build-gx2-vulkan.ps1 -Test` from the repository root to build
the local module and [check its output](../tests/README.md#native-wii-u-runtime)
without a game. After [building Rise of Lyric](#rise-of-lyric), run the
following from the repository root. Adjust the three input paths to match
your own files. This example isolates saves and logs in `vulkan-play`.

```powershell
$dir = Resolve-Path ./__work__/rol
$bin = Resolve-Path "$dir/gen/bin/Release/net11.0"
$card = Resolve-Path ./__ROMs__/rol.wux
$disc = Resolve-Path ./__ROMs__/rol.disckey
$common = Resolve-Path ./__ROMs__/wiiu-common.key
Copy-Item ./__work__/gx2-vulkan/boom_gx2.dll, ./__work__/gx2-vulkan/shaderc_shared.dll $bin -Force
$play = New-Item -ItemType Directory -Force "$dir/vulkan-play"
Push-Location $play
try {
    $files = @('--rpx', "$dir/code/WiiULauncher.rpx", '--wux', "$card", '--disc-key', "$disc", '--common-key', "$common")
    & "$bin/RiseOfLyric.exe" @files --vulkan-wiiu --main-menu --layout Single --log play.log
} finally {
    Pop-Location
}
```

Check `play.log` for `[gpu] Vulkan 1.3`. The switch applies to the game
executable only. Omit it to use OpenGL. An explicit request fails with
graphics error 4 if initialization fails. A desktop session is required
even for hidden-window tests. This module is separate from launcher
rendering and Zink.

The backend translates GX2 draws, samples textures, renders into multiple
targets and blits the TV and GamePad surfaces into one window or separate
Vulkan swapchains. Both windows use the same device and queue. Its shader
layouts use the resource lists emitted by the existing translator. Integer
surface aliases use normalized or floating-point views. Missing or conflicting
texture bindings use placeholder images. Synchronous readbacks and shader
compilation can stall. Only the opening portion of the game has been tested.

On Windows and Linux, the native Wii U backend saves up to 32 MiB of
driver pipeline data in `__work__/rol/pipelines.v1.vkcache` beside the
executable. On macOS and mobile, it uses the local application data folder
when writable. Keep this file private. To test a cold application cache,
quit the game and move the file aside. On a successful restart, look for
`[gpu] loaded Vulkan pipeline cache` in the log. A checksum failure or a
different driver, GPU or pipeline cache UUID causes a fresh start.

With Shaderc, a single worker also prepares likely pixel shaders from nearby
game data and up to four compatible draw states per prediction. The log
reports `[gpu] matched a precompiled Vulkan pipeline` when an exact match
is used. The first draw still compiles on demand if the worker is late or
the state differs. A loaded driver cache alone does not prove a match.

The GX2 shaderc backend also caches individual stages in the local
`vk-stages` folder next to the pipeline cache. For a cold **stage** test,
quit and move just that folder aside. Keep the driver cache and graphics
settings unchanged when comparing runs. Never distribute either cache.

When both stages of a draw are missing, GX2 can compile the pixel stage
on a worker while the render thread compiles the vertex stage. Both
sources are already known. The worker returns only SPIR-V bytes, and
the render thread still creates both Vulkan modules in order. This needs
at least four logical processors available to the runtime and the native
`boomPrepareStage` entry point. A busy worker or failed preparation
leaves the normal synchronous path available.

On a stage miss at the Excavation Site, the runtime can prepare likely
vertex and pixel stages from the player's loaded shader archives. Size and
interface hints select candidates only. The draw must match the stage type
and complete translated source before it can use a result. Preparation
shares the worker with exact pairs. Speculation is limited to 64 shaderc
calls per session. Unused predictions stay out of the disk cache.
Pipeline creation, unpredicted stages and initial level loading can
still stall.

## Build the tools

Use Windows x64, PowerShell 7 and the .NET 11 SDK. Both graphics runtimes
request an OpenGL 4.5 core context by default. Run the commands from the repository root.

```powershell
dotnet build BoomRecompiled.slnx -c Release
$cli = ".\src\Boom.Cli\bin\Release\net11.0\Boom.Cli.exe"
```

This builds the launcher with animated title support, command-line tools,
runtimes and synthetic tests. No game files or other project checkouts
are needed. See [Animated titles](#animated-titles) for the optional Wii U
video and audio tools.

## Prepare a local game

Start with the [one-command local build for your game](local-games.md).
The manual steps below show what happens under the hood. They also let
developers investigate different container layouts. Only follow the
section for a title you own. The filenames below are examples.
Use the same image for preparation and play. Keep your images and keys in
the ignored `__ROMs__/` folder or outside the checkout. Keep all output under
`__work__/`. Stop if a command fails.

| Game | Local directory | Assembly |
| --- | --- | --- |
| Shattered Crystal | `__work__/sc` | `ShatteredCrystal` |
| Fire & Ice | `__work__/fi` | `FireAndIce` |
| Rise of Lyric | `__work__/rol` | `RiseOfLyric` |

### Shattered Crystal or Fire & Ice

Use a decrypted US card image. For Fire & Ice, change `$id` to `"fi"`.
Adjust the image path to match your copy. The two environment variables below
apply only to the developer tool during code generation.

```powershell
$id = "sc"
$image = ".\__ROMs__\$id.cci"
$dir = ".\__work__\$id"
& $cli extract $image $dir
if ($LASTEXITCODE) { throw "Extraction failed" }

$previousEmit = $env:BOOM_EMIT
$previousAssembly = $env:BOOM_ASSEMBLY
try {
    $env:BOOM_EMIT = "$dir\gen"
    $env:BOOM_ASSEMBLY = @{ sc = "ShatteredCrystal"; fi = "FireAndIce" }[$id]
    & $cli scan $dir
    if ($LASTEXITCODE) { throw "Code generation failed" }
} finally {
    $env:BOOM_EMIT = $previousEmit
    $env:BOOM_ASSEMBLY = $previousAssembly
}
dotnet build "$dir\gen\Boom.Generated.csproj" -c Release
```

Keep `code.bin` and `exheader.bin` in the game's directory. The runtime reads
the remaining assets from the original card image.

The CLI supplements discovery with verified entry points when the executable
and extended header match a [known profile](local-games.md#function-discovery).
If an indirect branch is still missing, see that guide for the optional
local `seeds.txt` procedure.

### Rise of Lyric

Use a US WUX image and your own two 16-byte binary key files. Pass file paths
so that key values never appear in shell history.

```powershell
$dir = ".\__work__\rol"
& $cli wux-get ".\__ROMs__\rol.wux" ".\__ROMs__\rol.disckey" ".\__ROMs__\wiiu-common.key" "/code/WiiULauncher.rpx" $dir
if ($LASTEXITCODE -or !(Test-Path "$dir\code\WiiULauncher.rpx")) { throw "Missing Wii U executable" }
& $cli ppc-emit "$dir\code\WiiULauncher.rpx" "$dir\gen"
if ($LASTEXITCODE) { throw "Code generation failed" }
dotnet build "$dir\gen\Boom.Generated.csproj" -c Release
```

Leave the RPX in `__work__/rol/code/`. The launcher looks beside the image
for a matching `.disckey` file and `wiiu-common.key`, or prompts for them.

## Run and troubleshoot

```powershell
.\src\Boom.Launcher\bin\Release\net11.0\BoomRecompiled.exe
```

- **No File** means you need to link an image. Select the panel, choose your
  image, then select the panel again. Use **Settings → Change ROM** to replace it.
- **Missing local build** means the launcher could not find the game executable
  or the files listed above. Rebuild the generated project after changing its
  runtime. Regenerate the project after moving the checkout or changing the
  recompiler. Generated project references contain local paths.
- Settings and image paths live in `__work__/launcher/`. Find saves, previews
  and `play.log` in `__work__/sc/play/`, `__work__/fi/play/` or
  `__work__/rol/run/`. Back up saves before clearing any working directory.
- Preloading prepares one game at a time, starting with your selection.
  It uses temporary save copies and checks for changes on launch. The three
  waiting games used about 1.9 GB of memory in local testing. Pass
  `--no-preload` to disable it.

### Rise of Lyric level profiles

On desktop builds with dynamic compilation and at least four available
logical processors, the first supported story hub or stage opened in a
game process starts a local .NET compilation profile. On later launches
into that level, .NET can compile previously used methods in the
background while the level loads. The first visit records the profile.
No SDK or extra setup is needed.

On Windows, the launcher requests a 30-second recording window for
Rise of Lyric so slower loads can include the first gameplay frames.
This is a background timer, with no added wait before play. Exiting early
may leave the profile incomplete. Existing runtime overrides take precedence.

The profiles are private to the player. They live under
`__work__/rol/jit/` beside the executable on Windows and Linux, or under
`BoomRecompiled/__work__/rol/jit/` in local application data on macOS.
To start fresh, quit the game and move that folder aside. An unwritable
folder leaves the game on its regular compilation path.

### Optional startup cache

After building a game, run `./precompile.ps1 -Game sc` for Shattered Crystal
or `./precompile.ps1` for all three. The script may download Microsoft's .NET
11 Crossgen2 compiler from NuGet. It writes ReadyToRun images to
`__work__/<id>/ready/`. Allow about 600 MB for all three games.
Rerun after rebuilding. Use `-Force` to refresh unchanged assemblies.
The launcher falls back to the ordinary Release build if the cache is stale.

### Animated titles

Build [Boom.Titles](../src/Boom.Titles) on its own with
`dotnet build src/Boom.Titles -c Release`. The launcher references it directly.
It includes the 3DS readers and software renderer, and shares the texture
decoder with the 3DS runtime. This build needs no other checkout, game
image or media helper.

Rise of Lyric plays its movie and music with the original Bink and HCA
routines from your local game build. No separate media tools are required.
Keep the game DLL, RPX and linked image available. The launcher runs the
decoders in a background process and reads both logo pages directly as DDS.

The PowerPC build writes a local cache beside `WiiULauncher.rpx` (about
21 MiB). Existing builds create it on first use, so the first preview can
take a few seconds. If the local build is missing, the panel keeps its
static preview. See [local game builds](local-games.md) to build the game.
Keep the cache private with the rest of `__work__`.

No title images, video or music are bundled. See [component credits](../THIRD_PARTY.md).

## Development checks

With `glslangValidator` and `spirv-val` from the Vulkan SDK on PATH, run
`dotnet run --project tests/Boom.Tests -c Release -- --validate-shaders`.
This optional check links the synthetic PICA and GX2 shaders and the 3DS
LCD compositor under OpenGL and Vulkan rules. It also compiles the Vulkan
display transfer compute shader. The check validates the resulting
SPIR-V modules against Vulkan 1.0 without game files or a graphics device.
The [offscreen tests](../tests/README.md#offscreen-draws) also check the
pixels returned by Vulkan or Metal on a local device.

The default game runtimes submit draws through OpenGL. The shared GLSL
prelude selects Vulkan indices and descriptor sets when the compiler
defines `VULKAN`. Set 0 retains existing buffer bindings. Set 1 holds
combined image samplers at their texture unit indices. GX2 uses set 2
for vertex fetch state (binding 0, two packed arrays of 16 signed 32-bit
integers in stride then base order) and alpha testing (binding 1, a 32-bit
integer function and a float reference at byte offsets 0 and 4).
The [LCD comparison](../tests/README.md#local-lcd-comparison) uses its own
pipeline layout with a sampler at set 0, binding 0 and 32 bytes of fragment
push constants. It combines two screen textures offscreen. The optional
[display transfer test](../tests/README.md#local-display-transfer-comparison)
first converts two native render targets into those textures on a Vulkan
queue with graphics and compute support. For a reference capture, produce
the original render targets through OpenGL.

Run `dotnet run --project tests/Boom.Tests -c Release` for the
[synthetic regression suite](../tests/README.md). Python 3.12 runs
`python tests/test_source_guard.py` and `python tools/check-source.py`.
Check each outgoing commit with `--ref <commit>` before pushing.

### YTS analysis

`dotnet build BoomRecompiled.slnx -c Release` builds Yts.Analyzers from
[the included sources](../tools/Yts.Analyzers/) with the .NET 11 SDK's Roslyn
assemblies. Each C# project under `src/`, `tests/` and `platforms/` loads
the analyzer through [Directory.Build.props](../Directory.Build.props).
This also applies when building a single project. Violations fail the build.
The analyzer stays out of the launcher and its runtime dependencies.

For a fresh pass, run `pwsh -File tools/check-yts.ps1`. Add `-Project Boom.Launcher`
to build just the launcher and its dependencies. Use `-Summary` to count unique
diagnostics reported before the build stops. The analyzer comes from this
checkout, so the old `-AnalyzerRoot` parameter has been removed.

The source workflow runs `python tests/check-yts-build.py` to verify that a
magic number fails with YTS0001, named constants compile, and disabling
analysis fails. Locally generated ARM and PowerPC translation projects turn
off analysis only for their generated code. Referenced runtime projects
still enforce YTS. The included analyzer sources match revision `ecfe0d6`
and use the repository's [license](../LICENSE).

### Local desktop preview checks

Run from a clean checkout on the maintainer desktop. These commands do
not create tags, upload artifacts or publish releases. Keep packaging out
of CI. Use the shared build lock. The version below is an example.

~~~powershell
python tests/test_launcher_package.py
./scripts/package-launcher.ps1 -Runtime all -PreviewVersion 0.1.13 -CheckOnly
~~~

The default is a Windows x64 picker. Use `linux-x64`, `osx-arm64` or `all`
for the other targets. Without `-PreviewVersion` the picker contains only
the version-independent list of launcher files, fonts and notices. The
versioned preview adds a bilingual `START-HERE.txt`.

For all desktop previews the packaging script sets `BoomPortable=true` and publishes a
self-contained single executable. The launcher runs a private child process
to verify the image against embedded profiles, translate it and compile it
with the bundled Roslyn compiler. It reads metadata from the bundled runtime.
Game sessions use the same executable to host the locally generated assembly.
Windows and Apple Silicon include native Vulkan libraries and their notices.

The Mac staging helper builds both backends on the maintainer Mac and checks
their relocated dependencies. The Homebrew steps above apply to source builds.
Linux uses the installed OpenGL driver.
The build uses a fresh export of HEAD under `__work__/packaging/`.
Never package an existing installation or a player's build directory.

Omit `-CheckOnly` to create and verify local ZIPs. Keep each ZIP with its
`.manifest.json` and `.zip.sha256` files. From the trusted checkout run
`python tools/launcher-package.py verify <path-to-zip>` to repeat verification.
The manifest records the commit, target, lengths and hashes. Verification
checks entries, modes, native formats, runtime target and checksums. For
versioned previews the original commit must be available to compare source
files and the approved launcher inventory. When checking older
previews, use the verifier from their original revision. A checksum
detects changes. It does not authenticate the publisher.

Use the [regression checklist](../tests/README.md#desktop-and-mobile-previews)
before considering distribution. Keep the desktop archives separate from
mobile packages. Never include signing material, personal fingerprints or
game data.

### Mobile preview packages

Work from a clean, source-checked checkout. Use the maintainer desktop and
the shared build locks. Never package in CI. Record the exact source revision
for supplementary mobile artifacts without moving the desktop release tag.

1. Use `python tools/build-android.py --preview` with the Android dependencies
   above. Inspect the manifest for `org.boomrecompiled.preview`, verify the
   signing certificate, APK and v4 sidecar, and audit the ZIP entries against
   the shared assemblies, native modules, runtime pack, fonts and notices.
2. On the build Mac run `bash tools/build-ios.sh preview-device` for
   `ios-arm64` in a clean source tree. For unsigned output pass
   `-p:EnableCodeSigning=false -p:CodesignRequireProvisioningProfile=false
   -p:BuildIpa=false -p:DebugType=None -p:DebugSymbols=false`. Do not supply
   game fingerprints. Check `tests/ios/smoke.sh DEVICE_TYPE RUNTIME --preview`
   separately. Transfer only the verified app and dependency notices to
   the maintainer desktop.
3. In an ignored staging folder place `BoomRecompiled.app` and a `notices`
   directory. Include the .NET iOS runtime license and third-party notices
   as `dotnet.txt` and `dotnet-third-party.txt`, the Microsoft.iOS runtime
   license as `dotnet-ios.txt` and the two checked archive licenses as
   `MoltenVK.txt` and `glslang.txt`. Run `python tools/package_ios.py STAGE`.
   Review any change to the strict inventory before accepting a new SDK.
4. Pass the verified original IPA's SHA-256 to the desktop packaging script
   with `-IosPreviewSha256`. Check the three desktop archives and test
   personalization separately. Distribute the original unsigned IPA, APK,
   v4 sidecar and desktop ZIPs. Keep all personalized files private.

The launcher includes a [Rubik font atlas](../src/Boom.Launcher/Fonts/OFL.txt).
To rebuild it on Windows, place `Rubik_600SemiBold.ttf`, `Rubik_800ExtraBold.ttf`
and `Rubik_900Black_Italic.ttf` from [Expo Google Fonts](https://github.com/expo/google-fonts/tree/main/font-packages/rubik)
and the [Rubik license](https://github.com/google/fonts/blob/main/ofl/rubik/OFL.txt)
in one directory. Run `./tools/import-launcher-font.ps1 -Source <directory>`.

Game builds and releases are restricted to the maintainer's own desktop.
Never use CI to build a game or publish a release. Never upload ROMs, keys,
extracted files, game-derived source, generated binaries, caches or saves.
Review the contents of every file before sharing it.

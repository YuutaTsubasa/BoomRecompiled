# Local game builds

## Portable desktop previews

Extract the complete ZIP to a writable folder and run `BoomRecompiled.exe`
on Windows or `./BoomRecompiled` on Linux and Mac.
Choose **No File** and select a supported game. See the Wii U options below.
Keep the launcher open while it verifies your selection and
compiles the game offline. This first step can take several minutes.
Select **Prepare** if you previously linked an image. Select a prepared
game to see its title screen and press **Start** or **Enter** to play.

Keep the image and keys available. The 3DS games use `__work__/<id>/portable-v1/`.
Rise of Lyric uses `__work__/rol/portable-v2/`. After upgrading from v0.1.2,
select **Prepare** once for Rise of Lyric to rebuild its code. The save
directory stays the same. Keep all of `__work__` private, including
the settings, saves and generated game code. Back up saves before upgrading.
Portable builds keep the same save paths and prepare their own cache once.
No installation of PowerShell, a .NET SDK or a .NET runtime is needed.

Enabling **Knuckles Jump Fix** for the base game requires code generated
with the HUD pause guard. Portable builds offer **Prepare** once if the
existing cache predates this change. Source builds should rerun
`scripts/build-game.ps1` for Rise of Lyric. The option is hidden for v16.

## Rise of Lyric sources

The new desktop picker accepts these US sources for Rise of Lyric (BSSE).

- **Choose Folder** opens an already decrypted Loadiine folder. Select
  the parent of `code/`, `content/` and `meta/`. The folder must contain
  the original `code/app.xml`, `meta/meta.xml`, `code/WiiULauncher.rpx`
  and the game data. **Choose File** can also select that RPX inside its folder.
- **Choose File** opens a Cemu `.wua` with the base title
  `0005000010175b00_v0`. Blocks are read on demand. The launcher checks
  the title metadata and executable, without hashing the entire archive.
- For a `.wux`, select the file and supply both keys. Mobile Export and
  the mobile setup scripts still require this format.

The launcher identifies European (BSSP) and Japanese (BSSJ) WUX discs
before asking for any keys. These releases support **image verification
only**. Run `./scripts/build-game.ps1 -Game rol -Image <path> -VerifyOnly`
to compare size and SHA-256 locally. This check requires no keys and
does not verify the executable. Only the US release can be prepared
and played.

### Choosing a Rise of Lyric version

On desktop, return to **Games** and select the US game. Open **Extras > Improvement > Gameplay > Game Update**. Confirm to switch between **Original** and **1.1.0 (v16)**. The first launch of each version may require local preparation. Each has its own build cache. Both use the same saves, so back up your saves before switching.

- For a WUX, an extracted base game or a base-only WUA, choose your own extracted US update folder containing `code/`, `content/` and `meta/` when prompted. Keep it available while playing. Switching to Original remembers the folder for later. If the linked folder becomes unavailable, the launcher warns you and tries the original game.
- A WUA containing both the base and `0005000e10175b00_v16`, or a base folder with a separate `update/` containing the update's three directories, still defaults to v16 on import. Switch to Original to ignore that layer.
- A merged v16 folder has no separate original files. To play Original, import an unmodified US base game.

The launcher checks the title, version and executable. It reads matching files from the update and everything else from the base without changing either source. A US WUX plus the extracted US update reached the 1.1.0 menu and Excavation Site on Windows. DLC is a separate selection.

**Known limits**

The movement speed options and automatic story co-op layout detection currently depend on the original executable. Switch back to Original to use them. In a Windows replay, the ring counter was visible on Original and absent on v16. The cause is still under investigation.

Version 1.1.0 fixes [Knuckles' infinite jump after pausing](https://www.nintendo-insider.com/sonic-boom-rise-of-lyric-receives-hefty-1-1gb-update/). The optional Knuckles Jump Fix only appears for Original. [Community comparisons reported by Nintendo Life](https://www.nintendolife.com/news/2015/01/sonic_boom_gets_a_whopping_1gbplus_update_in_europe_and_fans_figure_out_what_it_did) mention extra level boundaries, smoother speed sections and lighting changes. These reports concern the Wii U release and do not establish a performance gain in BoomRecompiled.

### Rise of Lyric add-ons

The US game checks for a local `dlc` folder next to the disc image or inside the extracted game directory on startup. A `dlc` folder next to a WUA takes precedence over its embedded add-on. For embedded add-ons the loader checks only the highest version for the matching title. The runtime logs the result under `[aoc]`. Missing or unreadable ticket data leaves the add-on unmounted and the base game playable.

Run `dotnet run --project src/Boom.Cli -c Release -- rol-addon "<folder-or-wua>"` with the extracted DLC folder containing `code`, `content` and `meta`, or with a WUA. The check is read-only and reports missing content separately from missing or unreadable ticket data. A successful structural check does not establish entitlement or confirm in-game outfit changes. The command does not install or enable DLC.

## Source builds and older previews

For older Windows previews containing `scripts/build.zip`, install PowerShell 7
and the .NET 11 SDK. For v0.1.1, follow the source build instructions below.

For source checkouts, build the [launcher and tools](building.md#build-the-tools) first.
For Shattered Crystal or Fire & Ice, select the image in the desktop launcher.
Select **Prepare** if the image is already linked. Both Debug and Release
use the built-in compiler when a standalone build is missing. The launcher
keeps the cache in the checkout's private `__work__/<id>/portable-v1` directory
with a version suffix for regional cards. Existing standalone builds take
precedence, and both paths use the same saves.

For Rise of Lyric or an optional standalone 3DS build, run one command
below for a game you own. Use PowerShell 7 on Windows or follow
the [Linux x64](building.md#linux-x64-preview) or
[Apple Silicon](building.md#macos-on-apple-silicon) instructions.
On macOS, run `./tools/build-macos.sh install` after building your games.
The [Android](building.md#android-arm64) and [iOS](building.md#ios-arm64) import scripts run this build for you.
Replace the example paths with your own files. The script does not run in CI.

```powershell
./scripts/build-game.ps1 -Game sc  -Image "./__ROMs__/sc.cci"
./scripts/build-game.ps1 -Game fi  -Image "./__ROMs__/fi.3ds"
./scripts/build-game.ps1 -Game rol -Image "./__ROMs__/rol.wux"
```

For a desktop source build, `-Image` also accepts a Loadiine root folder
or a `.wua` for Rise of Lyric. With those sources, `-VerifyOnly` builds
the CLI and checks the metadata and RPX without building the game.

For a Rise of Lyric WUX, put the matching `.disckey` and `wiiu-common.key` beside
the image, or pass `-DiscKey` and `-CommonKey` with their file paths.
Use 16-byte binary files. Keep keys private.

For WUX or 3DS cards (`.cci` or `.3ds`), add `-VerifyOnly` to check just the image size and SHA-256. This reads the
whole file, requires no keys and creates no build output. A normal run also
checks the extracted executable, checks the extended header on 3DS, then
generates and builds the local project under `__work__/<id>/gen/`. Keep the
original image available and choose that same file in the launcher.

### Fire & Ice Bot Racing test

This is an experimental two-process test for [#171](https://github.com/YuutaTsubasa/BoomRecompiled/issues/171). A Windows test with two US copies reached the results screen on both sides after one racer completed three laps of Boulder Speedway. The test used scripted input. Separate controller assignments are still pending.

Use two local instances of the same standalone FI build under the same OS account. Start from a disposable copy of your run directory with Thunder Island and a Bot Racer available. Append `--fi-host <guid>` to the game arguments for one instance and `--fi-guest <guid>` for the other. Use the same new GUID for both (PowerShell can generate one with `[guid]::NewGuid()`). Start the second process within one minute. Pass these arguments directly to the game runtime. The launcher has no pairing option yet.

The first instance uses the run directory's save. The second starts with a copy on first use and writes to `bot-p2/save`. Existing P2 progress persists across launches. In Thunder Island, enter Bot Racing on both sides. Pick **Host Race**, a track and a racer on one side. On the other, select **Join Race**, a racer and the host's name. The session uses a local named pipe. No Internet lobby is involved.

## Supported versions

Desktop builds from the current source recognize these decrypted 3DS images.

| Game | US trimmed image | US or European full card |
| --- | ---: | ---: |
| Shattered Crystal | 863,940,608 bytes | 1,073,741,824 bytes |
| Fire & Ice | 1,738,280,960 bytes | 2,147,483,648 bytes |

For a decrypted `.cia` on desktop, select the file directly in the launcher
or use the same `-Image` argument with `scripts/build-game.ps1`. The archive
must contain the complete base application at content index 0. Its NCCH
must already be decrypted and match one of the verified cards above,
including its header and RomFS. The launcher reads that application in
place. It ignores other content such as the manual. `-VerifyOnly` builds
the CLI and verifies the application SHA-256 before extraction.

Encrypted CIA content, encrypted NCCHs, Japanese releases and unverified
revisions are unsupported. Changing the filename extension will not change
the format or region. A CIA and its matching card use the same compiled
files and saves.

Use **Settings → Change ROM** to switch copies or retry a rejected image.
The launcher uses separate compiled files for each supported image. The
two US formats share saves. European saves are stored in a separate
`play-eu` directory. Switching back restores the original region's saves.
Rise of Lyric still requires a supported US copy.

[config/games.json](../config/games.json) records the game IDs, target
assembly names, image sizes and SHA-256 fingerprints. WUX and NCSD imports require the exact tested images. Another dump of the same title can differ in padding or
container layout. If verification fails, check the title, region and format.
The 3DS images must already be decrypted. The script stops before extraction
if the image does not match.

## Function discovery

For the two 3DS builds, `entryPoints` lists additional function addresses.
Each is an eight-digit hexadecimal guest address, including its Thumb bit.
The entries were checked against executable text bounds, instruction
alignment and the dispatch table from a local build. The lists contain no
instructions, game files or code excerpts.

The CLI embeds the profiles when built. `scan` checks SHA-256 for both
`code.bin` and `exheader.bin` before adding addresses. A matching scan reports
the profile and count. An unknown pair uses ordinary discovery without any
profile entries. The Wii U recompiler uses the RPX symbol table.

If the 3DS runtime reports **Dispatch to unknown address**, check the local
`__work__/<id>/play/missing.txt`. Add any verified extra entries to
`__work__/<id>/seeds.txt`, one hexadecimal address per line without a
`0x` prefix, and repeat the local build. Preserve Thumb bits. The CLI reads
this optional file in addition to the profile.

Keep all images, keys, extracted files, local traces, generated source and
compiled games on your machine. Never attach them to an issue or workflow.

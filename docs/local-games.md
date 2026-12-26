# Local game builds

## Portable desktop previews

Extract the complete ZIP to a writable folder and run `BoomRecompiled.exe`
on Windows or `./BoomRecompiled` on Linux and Mac.
Choose **No File** and select your US image. For Wii U, also supply your
two key files. Keep the launcher open while it verifies the image and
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

## Source builds and older previews

For older Windows previews containing `scripts/build.zip`, install PowerShell 7
and the .NET 11 SDK. For v0.1.1, follow the source build instructions below.

For source checkouts, build the [launcher and tools](building.md#build-the-tools) first. Run one
command below for a game you own. Use PowerShell 7 on Windows or follow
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

For Rise of Lyric, put the matching `.disckey` and `wiiu-common.key` beside
the image, or pass `-DiscKey` and `-CommonKey` with their file paths.
Use 16-byte binary files. Keep keys private.

Add `-VerifyOnly` to check just the image size and SHA-256. This reads the
whole file, requires no keys and creates no build output. A normal run also
checks the extracted executable, checks the extended header on 3DS, then
generates and builds the local project under `__work__/<id>/gen/`. Keep the
original image available and choose that same file in the launcher.

## Supported versions

[config/games.json](../config/games.json) records the US game IDs, target
assembly names, image sizes and SHA-256 fingerprints. The script accepts the
exact tested images. Another dump of the same title can differ in padding or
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

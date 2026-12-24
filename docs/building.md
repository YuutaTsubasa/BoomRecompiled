# Building Sonic Boom Recompiled on Windows

[English overview](../README.md) · [繁體中文](../README.zh-TW.md)

## Build the tools

Use Windows x64, PowerShell 7 and the .NET 11 SDK. Both graphics runtimes
request an OpenGL 4.5 core context. Run the commands from the repository root.

```powershell
dotnet build BoomRecompiled.slnx -c Release
$cli = ".\src\Boom.Cli\bin\Release\net11.0\Boom.Cli.exe"
```

This builds the launcher, command-line tools and runtimes. No game files
are needed for this step. A warning about static previews is expected when
building this repository by itself.

## Prepare a local game

Only follow the section for a title you own. The filenames below are examples.
Use the same US image for preparation and play. Keep your images and keys in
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

> [!WARNING]
> The tested 3DS builds used additional local function addresses. A fresh
> scan can miss indirect branches and stop at **Dispatch to unknown address**.
> Check `__work__/<id>/play/missing.txt`. Add confirmed missing entries to
> `__work__/<id>/seeds.txt`, one hexadecimal address per line without a
> `0x` prefix. Preserve the Thumb bit and existing entries. Repeat the scan
> and build for that game. Keep both files local.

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

### Optional startup cache

After building a game, run `./precompile.ps1 -Game sc` for Shattered Crystal
or `./precompile.ps1` for all three. The script may download Microsoft's .NET
11 Crossgen2 compiler from NuGet. It writes ReadyToRun images to
`__work__/<id>/ready/`. Allow about 600 MB for all three games.
Rerun after rebuilding. Use `-Force` to refresh unchanged assemblies.
The launcher falls back to the ordinary Release build if the cache is stale.

### Animated titles

[Remake.targets](../src/Boom.Launcher/Titles/Remake.targets) optionally links
the title readers and renderer from a sibling `BoomTriedRemake` checkout and
`FreeRidersRemake/FreeRiders.Core/IO/BitHelper.cs`. Neither checkout is
required at runtime. For Rise of Lyric, the build copies
`private/tools/release/boom-bink-video.exe` from the former checkout if
available. Build that helper there with `tools/setup-bink.ps1` and make FFmpeg
available on PATH for audio. The renderer reads the player's own images.

## Development checks

For the full local check, restore the solution, build the local Yts.Analyzers
project and provide the animated title dependencies. Run
`pwsh -File tools/check-yts.ps1 -Summary`. Omit `-Summary` for individual
diagnostics. Use `-AnalyzerRoot <directory>` if the analyzer is outside
`../Codex/Analyzers`. The check covers seven projects, counts shared sources
once and reports diagnostics from the two external projects separately.

The launcher includes a [Rubik font atlas](../src/Boom.Launcher/Fonts/OFL.txt).
To rebuild it on Windows, place `Rubik_600SemiBold.ttf`, `Rubik_800ExtraBold.ttf`
and `Rubik_900Black_Italic.ttf` from [Expo Google Fonts](https://github.com/expo/google-fonts/tree/main/font-packages/rubik)
and the [Rubik license](https://github.com/google/fonts/blob/main/ofl/rubik/OFL.txt)
in one directory. Run `./tools/import-launcher-font.ps1 -Source <directory>`.

Game builds and releases are restricted to the maintainer's own desktop.
Never use CI to build a game or publish a release. Never upload ROMs, keys,
extracted files, game-derived source, generated binaries, caches or saves.
Review the contents of every file before sharing it.

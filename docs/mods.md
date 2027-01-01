# Desktop mods

The launcher can replace existing game files when a game starts. Your source image, extracted game folder and local build stay unchanged. Mods can affect gameplay and saves, so use trusted files for your game version and back up your saves before experimenting.

## Try a mod

1. Return to the three-game picker. Choose the game, press **Tab**, then select **Mods**. You can also press **E** twice from Settings. The tab is hidden during play and on mobile.
2. Select **Install mod** and choose a ZIP or one of the *Rise of Lyric* formats below. To install a folder, use **Open mods folder**, copy the complete package folder there, then choose **Refresh list**.
3. Select the new entry and choose **Enable**. New installations start disabled. With the list focused, **Enter** toggles the selected mod. Left and right switch between the list and its actions.
4. Return to Games and start the game. To restore the original files, disable all mods for that game and start it again. Use **Refresh list** after editing files outside the launcher to discard preloaded game state.

For *Rise of Lyric*, the [Better Drawing Configuration](https://gamebanana.com/mods/54027) download containing only `first_load.wiiu.stream` works directly. You can also select that file on its own. The launcher maps it to `content/Sonic_Crytek/first_load.wiiu.stream`. These packages have no manifest, so look for **First Load** in the list. The mod is a separate download. Its effects on performance depend on your setup.

### Rise of Lyric model packs (experimental)

On desktop, use **Install mod** to select a [SynergyTools](https://github.com/Soreepeong/SynergyTools) model pack from `mod export`. Choose a standalone `.wiiu.stream` or a ZIP containing just that file. Enable the new entry and start the game. The launcher unpacks the assets into the mods folder and applies them as the game reads levels in `Sonic_Crytek/Levels/`. You can skip the separate `mod import` step. Leave your original game files unchanged.

Reserve the name `first_load.wiiu.stream` for the whole-file replacement above. Full level archives, GLB and VRM files are outside the model importer's scope. The importer checks the package structure and size. Use trusted assets with the correct rig and game version.

For individual replacements, supply a regular `rol` mod with the original binary formats, internal paths and signed skin numbers. A sample layout follows.

```text
mod.json
content/
  StreamOverrides/
    0/objects/sample/hero.chr
    0/animations/sample/hero.dba
    -1/objects/sample/hero.mtl
    -1/objects/sample/cloth.dds
```

- Supported assets are character models (`.chr`), geometry (`.cgf`), binary materials (`.mtl`), textures (`.dds`) and animation databases (`.dba`). Use **MaterialOverrides** below for XML edits.
- Flag `0` is shared. Flags `-1` through `-4` select the regular skins of Sonic, Tails, Amy and Knuckles respectively. Their alternate skins use `1` through `4`.
- The highest enabled provider wins per path and flag. The loader reads the selected whole level first. A matching binary material takes precedence over an XML edit. A new DDS can be added when a model or geometry from the same mod matches that level. Other missing entries are skipped.
- Limit each asset to 64 MiB. A model stream, its unpacked assets and the combined active stream overrides each have a 256 MiB limit. Reduce the number of enabled model packs if you exceed it.

### Rise of Lyric voice dubs

1. On the [Forced English Dub Mod page](https://gamebanana.com/mods/306189), use the author's MediaFire link. The small ZIP hosted on GameBanana contains download instructions only.
2. Choose **Rise of Lyric → Mods → Install mod** and select the full `sonic_boom_wiiu_forced_english_dub_mod.zip`. Allow about 3 GB of free space for installation. Enable **Voice Dub**.
3. In **Extras → Improvement → Game Language**, select **French** or **Spanish** and launch the game. The game keeps the selected text language and reads the mod’s English voices. English is the default and already uses English voices. This setting applies to the US game on the next launch and leaves the launcher language unchanged.
4. To compare, disable the mod and relaunch with the same language selected. You don't need to change your game image or install files into an update folder.

The importer accepts this ZIP layout without `mod.json`. Under `content/Sonic_Crytek/`, include at least one voice cue. Put `vo_*.acb` and `vo_*.awb` in the language folders (`French`, `German`, `Italian`, `Spanish`), character banks in their `exertions/` subfolders and optional `.bk2` cutscenes in `Movies/`. A root `Instructions.txt` up to 64 KiB is ignored. The game reads only matching paths. The US release uses English, French and Spanish even when a pack also includes German and Italian files. Movies are shared across languages. Other layouts require a regular mod package.

### Rise of Lyric title music

Select the original `.7z` from [Green Hill Remix](https://gamebanana.com/sounds/61126) in **Install mod** and enable **Title Music**. The picker reloads the title music when you change the active replacement. Disable the mod to restore the original. If you edit a mod outside the launcher, choose **Refresh list**.

The desktop importer accepts a 7z containing only `Music/music.acb` and `Music/music.awb` (up to 16 MiB each, 32 MiB archive). It installs both under `content/Sonic_Crytek/Sounds/`. Keep the pair together when changing priority. This replaces whole files and does not edit individual sounds or add loop points. The download is separate.

## Priority and removal

Two mods with the same name can coexist if their replacement files differ. For example, installing two different copies of `first_load.wiiu.stream` creates **First Load** and **First Load (2)**. Each starts disabled. Importing the same name with identical replacements again is rejected.

Select a mod marked **!** and choose **View conflicts**. Use up/down to browse shared paths and left/right to page through providers, or click the arrows. Press Back to return. The list includes disabled mods so you can check for overlaps before enabling anything.

For each path, **the highest enabled entry wins**. Use **Move up** and **Move down** to change priority. Other files still load from both mods. Two replacements for the same file are never merged. If no provider is enabled, the game keeps its original file. Counts refer to paths declared by packages. Only matching files take effect, with the exception of new textures in model packs.

**Remove** asks for confirmation and moves the package into the game's `.removed` folder. To recover it, move it back out under an unused name and refresh. Each game has its own order and enabled list. Keep the original ZIP if you want to reinstall later.

## Package layout

Use **Open mods folder** to find the active directory. The paths below are relative to the launcher's `__work__` directory.

| Game | Directory | Manifest game ID | Replacement root |
| --- | --- | --- | --- |
| Rise of Lyric | `Mods/RiseOfLyric` | `rol` | `content/` |
| Shattered Crystal | `Mods/ShatteredCrystal` | `sc` | `romfs/` |
| Fire & Ice | `Mods/FireAndIce` | `fi` | `romfs/` |

Here is a small original example for testing installation and priority without game data.

```text
Sample/
  mod.json
  content/
    demo/
      greeting.txt
```

Put the following in `mod.json` and write `Hello from Sample!` in `greeting.txt`.

```json
{
  "game": "rol",
  "name": "Sample",
  "version": "1.0",
  "author": "Example",
  "description": "A sample for testing the mod list."
}
```

Only `game` and `name` are required. Zip the folder or its contents. Make a second copy with a different name in its manifest, install both and enable them. Both entries should show one conflict. The fictional path leaves gameplay unchanged.

For an actual mod, mirror the target path under the replacement root and supply a compatible file you have permission to use. On 3DS the target is a file in the game's RomFS. Except for model packs, stream overrides and material overrides, changing an item inside a packed archive requires a complete replacement archive. The loader has no plug-in API, code patches, save overrides or automatic merging of settings inside files.

Keep ZIPs to the manifest and matching replacement tree. Use ordinary relative paths with no links or duplicate names, including case-only duplicates. ZIPs are limited to 4 GiB expanded and 16,385 entries including the manifest and directory entries. A mod can have up to 16,384 files and 32 directory levels including the replacement root. Keep game data, keys and installed mods out of source control.

## Rise of Lyric materials

The launcher’s **Luminous Suits DLC** setting links an official add-on. It does not apply a material preset. Existing custom material mods remain independent.

To edit a single material, add a UTF-8 XML file under `content/MaterialOverrides/` in a normal `rol` mod. Use the material's internal path, for example `content/MaterialOverrides/objects/sample/suit.mtl`. The loader searches matching paths in base content `.wiiu.stream` files when the game accesses them. You can leave the rest of the archive alone.

To change only the parts named `Cloth`, use this example as the entire file.

```xml
<MaterialPatch Name="Cloth" Emissive="0.1,0.4,0.8" GlowAmount="1.5" />
```

Paths ignore case. The `Name` value is case-sensitive and selects all matching `Material` nodes within the targeted entry. Missing names leave that entry unchanged. The patch accepts RGB triples for `Diffuse`, `Emissive` and `Specular`, and individual numbers for `Opacity`, `Shininess` and `GlowAmount`. The shader determines which parameters are visible. To replace the full definition, supply a complete XML document rooted at `<Material>` instead. Use plain XML without namespaces or DTDs. Each file and encoded result is limited to 1 MiB, with 16 MiB of material definitions per pack and across active winners.

Only standard entries (variant zero or negative) are eligible. Positive variants and add-on volumes stay untouched. If another mod supplies the entire stream, the loader applies material changes to that version. Only one mod wins for each internal path, even if two patches select different names. If a stream cannot be parsed or its replacements exceed 32 MiB, it loads unchanged. Disable the mod and restart the game to revert the appearance.

# Sonic Boom Recompiled (Unfinished)

[繁體中文](README.zh-TW.md) · [Build guide](docs/building.md) · [Controls](#controls)

Play the three *Sonic Boom* games in one Windows launcher. Pick a title, open
its original menu and return to the other games in the same window. On 3DS,
Single Screen mode brings the touch controls into the main view and widens
supported stages to 16:9.

This unofficial project uses static recompilation. It translates the Wii U's
PowerPC code and the 3DS's ARM and Thumb code into C# on your computer. Two
runtimes handle graphics, audio, input and system services using .NET 11,
SDL3 and OpenGL.

Windows x64 previews with a `Vulkan` folder include both native backends.
Choose **Settings → Renderer → Vulkan** for each game. If building from
source, [install the backends locally](docs/building.md#native-vulkan-in-the-launcher).
OpenGL remains the default. Both renderers support Two Windows and Dual
Fullscreen on desktop.

> [!IMPORTANT]
> You need a legally obtained copy of each game you want to play.
> No ROMs, keys, game assets or translated game code are included.
> Extract the complete v0.1.13 desktop ZIP to a writable local folder. Run
> `BoomRecompiled.exe` on Windows x64 or `./BoomRecompiled` on Linux x64
> and Apple Silicon. Each includes .NET, the compiler and SDL3.
> You can play without installing PowerShell, the .NET SDK or a separate runtime.
> Select your image and leave the launcher open during **Verifying** and
> **Building**. If the game is already linked, select **Prepare**.
> See [local preparation](docs/local-games.md) for older builds such as v0.1.1.

Starting with v0.1.4, the launcher checks GitHub for new releases, including pre-releases, once at startup. Choose **View release notes** to open the release page in your browser or **Later** to dismiss the notice for this session. Downloads and installation remain manual. You can still play offline.

## What works

See the [desktop launcher guide with screenshots](docs/launcher.md) for display settings, controls and update notifications.

On desktop, use **Mods → View conflicts** to see which mods replace the same file and which one wins. Different packages with the same name can be installed side by side. See [Installing and making file replacement mods](docs/mods.md) for ZIP support, load order and a sample package.

All three games reach their menus on Windows x64. You can resize the game
window and return to the launcher. Full playthroughs have not been verified.

[Linux x64 is experimental](docs/building.md#linux-x64-preview). The picker
hides when the game opens and reappears when you close the game window.

[Apple Silicon Macs](docs/building.md#macos-on-apple-silicon) have an
experimental portable build with bundled MoltenVK. The launcher and synthetic graphics
tests have run on M1. Gameplay on macOS is unverified.

Starting with v0.1.13, the mobile previews accept your own ROM via **No File** on Android
or the **Boom/ROMs** folders in Files on iOS. Android requires arm64, Android 13
and Vulkan 1.3. You still need to sign the iOS app locally. Physical iOS devices
remain unverified. For v0.1.12 use **Settings → Mobile Export** on desktop.
See the [mobile guide](docs/mobile-preview.md) for both workflows.
The [Android](docs/building.md#android-arm64) and
[iOS](docs/building.md#ios-arm64) developer builds are separate.

The v0.1.0 download only supports Windows.

| Game | Your copy | First menu |
| --- | --- | --- |
| **Rise of Lyric** · Wii U | Desktop: Loadiine folder, `.wua`, or `.wux` with both keys | Main menu on File 1, or File Select if File 2 or 3 exists |
| **Shattered Crystal** · 3DS | Decrypted `.cci`, `.3ds` or matching `.cia` | Load Game |
| **Fire & Ice** · 3DS | Decrypted `.cci`, `.3ds` or matching `.cia` | Load Game |

Desktop builds from this branch support the verified US trimmed images and
full US and European cards of both 3DS games. A **decrypted .cia** is
also accepted if its application matches one of these cards exactly.
Encrypted CIAs and Japanese builds are unsupported. European saves are separate.
See [supported versions](docs/local-games.md#supported-versions) for details.

For *Rise of Lyric* on desktop, select **Choose Folder**
for an already decrypted US game containing `code`, `content` and `meta`.
**Choose File** also accepts `code/WiiULauncher.rpx` inside that folder or a
Cemu `.wua` containing the base game. These sources need no key prompt.
[US v16 update support is experimental](docs/local-games.md#rise-of-lyric-sources).
Keep the original source available while playing.

For a WUX, including **Mobile Export**, provide both keys. For each missing key
(disc key, then Wii U common key), select a **16-byte binary file** or
copy your own **32 hexadecimal digits** and click **Paste Key** (Ctrl+V,
Cmd+V on Mac). Spaces, tabs and line breaks are accepted. This also works
in **Mobile Export**. The key dialog reads the clipboard only when you paste
and leaves it unchanged. It stores pasted keys for linked games as local
binary files under `__work__/launcher/keys/`. Keep this folder private.

On first use, *Rise of Lyric* creates File 1 if needed. The 3DS games leave
StreetPass off. Keep a backup of your saves while testing.

## Getting started from source

1. On Windows x64, install the .NET 11 SDK and use a graphics driver with
   OpenGL 4.5 support. [Build the launcher](docs/building.md#build-the-tools)
   and follow the [local build steps](docs/local-games.md) for Rise of Lyric.
   For either 3DS game, the desktop launcher can prepare the game directly.
2. Run `src/Boom.Launcher/bin/Release/net11.0/BoomRecompiled.exe`.
   Select a gray **No File** panel and choose your image. For Wii U, select
   your two key files if prompted. The launcher returns to the three panels.
3. For a previously linked 3DS image, select **Prepare** if prompted.
   Once ready, select the game again to expand its title screen. Press **Enter** or
   **Start** to open the game menu. The first launch can take a while.
4. Close the game window to return to the picker. During play, **Esc** sends
   the game's own Start or Plus button. During startup, **Esc** cancels the launch.
   In both 3DS games, press **Start** (default **Esc** or **Enter**) once during an opening or in-stage story video to skip it. Comic panels and dialogue keep their original controls.

The launcher includes the [Boom.Titles](src/Boom.Titles) animated title renderer. It reads your images and
plays music only for the highlighted game. The [Rise of Lyric title](docs/building.md#animated-titles)
uses the original decoders from your local game build. No extra media tools are required.
The launcher can prepare games in the background. Run it with `--no-preload`
to save memory.

To try Vulkan for the launcher, pass `--vulkan-launcher`. On Linux you can
also choose **Settings → Renderer → Vulkan (Zink)** separately for each
game. See [Vulkan setup and limitations](docs/building.md#trying-vulkan).

## Widescreen and frame interpolation

The desktop title updates once a second. With **Native** interpolation,
3DS games count changes to the upper LCD image. A still image can show
zero FPS even when the touch screen is active. Wii U games and 3DS games
with interpolation enabled show the main output rate, including generated
frames. The monitor may show fewer frames. Older Vulkan modules count
presentation attempts.

Choose these options in **Settings** for each game. Changes made from the
in-game menu take effect when you select **Resume**.

- **Aspect Ratio → 16:9** keeps the existing composition. **Widescreen**
  adapts the 3D camera to the window in supported gameplay scenes. The HUD
  follows the left, center and right anchors along the top and bottom.
  Try Single Screen for the largest play area. Movies, menus and the
  separate touch image keep their own proportions. Rise of Lyric also keeps
  the original Side by Side layout. Objects can pop in at the edges where
  the original game stops drawing them. Render Scale is independent.
- **Native 60 FPS (Experimental)** targets 60 game updates per second in
  single-player stages and hubs in the base version of *Rise of Lyric*.
  Find it under **Extras → Improvement → Graphics**. It defaults to **Off**.
  Choose **Resume** to apply a change made during play. While enabled, it
  suspends interpolation without erasing your preferred rate. Sonic’s
  final bounce into the tube in Lyric’s Tomb briefly uses the original
  30 FPS cap to keep the launch aligned. Performance
  depends on the scene and your hardware. If movement, collisions or audio
  timing feel wrong, turn it off to restore the original cap and interpolation
  setting.
- **Interpolation → Native** preserves normal presentation. **60 FPS** and
  **120 FPS** estimate motion between frames on the GPU. The game and
  audio clocks keep their original speed. Interpolation adds up to about
  one source frame of latency and can produce artifacts around fast
  motion or overlays. Choose Native for the lowest latency.
- The targets depend on GPU headroom and display refresh rate. Use a
  120 Hz or faster screen for 120 FPS. Update the launcher, game runtimes
  and native Vulkan modules together. Older Vulkan modules fall back to
  native presentation. OpenGL interpolates the main game image and keeps
  a separate touch window at its original rate.

### Rise of Lyric graphics quality

Desktop players can adjust two independent options in **Settings**. Both
default to **1× Native**. Restart the game to apply a change.

- **TV Resolution** at **2× Native** renders the main 1280 × 720 view at
  2560 × 1440. The GamePad keeps its original resolution.
- **Shadow Maps** at **2× Native** increases supported 256 × 256 shadow
  maps to 512 × 512. Try this on its own to improve shadow edges.

Higher settings use more GPU memory and can lower the frame rate. Original
textures, UI artwork and video retain their source detail.

## Playing on two displays

In **Settings → Screen Layout**, choose a layout for each game.
**Layout Preview** shows the GamePad startup image for Rise of Lyric or the
touch screen from the title sequence for Shattered Crystal and Fire & Ice.
On desktop, opening launcher settings during play can show a snapshot of
both screens. The snapshot stays in memory until you leave settings.

The launcher reads heading fonts from your own import. Rise of Lyric uses
its English subtitle font. Shattered Crystal and Fire & Ice use uppercase
letters from their US menu fonts. If a heading has unsupported characters or
a font is unavailable, the launcher uses its standard font. Option labels
and button prompts keep their usual appearance.

- **Two Windows** opens the 3DS touch screen or Wii U GamePad in a separate
  window. Drag and resize either window. Click or drag inside the second
  window to use the touch screen.
- **Dual Fullscreen** adds **Main Display** (3DS top screen or Wii U TV)
  and **Touch Display** (3DS bottom screen or GamePad). Pick a display by
  number and resolution or leave either on **Auto**. Auto prefers the
  current monitor for the main screen and picks a different one for touch.
  Selecting the other screen's assigned monitor exchanges the assignments.

Choose **Swap Screens** or press **F4** in Settings or during dual fullscreen
play. The touch area follows the image. The launcher remembers the resulting
display numbers separately for each game. Check the numbers after rearranging
monitors. Unavailable displays fall back to Auto. With one monitor, or if the
desktop blocks placement, both views stay windowed.

Close the second window to return to **Side by Side**. Close the main window
to return to the launcher. These desktop modes require the updated launcher
and game runtimes. Mobile builds use one window.

## Playing on one monitor

On desktop, press **F11** or change **Settings → Window Mode** to switch
between Windowed and Fullscreen. The launcher remembers this choice across
games and restarts. Single Screen, Picture in Picture and Side by Side keep
their layout. Two Windows and Dual Fullscreen manage their own windows.

Press **F12** during desktop gameplay to save a BMP screenshot. A custom
binding for F12 takes priority. The 3DS games save both screens in one image.
*Rise of Lyric* saves the TV and, when available, the GamePad separately.
Look under `BoomRecompiled/Screenshots` in your local app data folder
(`%LOCALAPPDATA%` on Windows, typically `~/.local/share` on Linux or
`~/Library/Application Support` on macOS).

**Rise of Lyric Photo Mode (desktop)**

Press **F8** during play or pick **Photo Mode** in the **F1** menu. If you
bound F8 to another action, use the menu. Left/right selects a tool and
up/down adjusts it. Zoom with the wheel and drag to reframe. Adjust roll,
exposure and color, or toggle the grid. The HUD starts hidden when a clean
TV frame is available. Otherwise, the HUD control shows N/A.

- **Enter**, **F12** or confirm saves a PNG in the same Screenshots folder.
  The grid and Photo Mode controls never appear in the file.
- **Tab** hides the controls, **R** resets the shot and **Esc** returns to
  the menu. Choose **Resume** to return to play.
- In supported solo scenes, **Q/E** or the shoulder buttons switch to
  **Free Camera**. WASD or the left stick also starts moving the camera.
  Drag to look around, use Space/Ctrl for height and scroll for field of view.
  On a controller, look with the right stick and change height with the triggers.
  Direct movement uses steps up to 0.125 m. Push the stick gently for finer
  control. The adjustment row uses 0.25 m steps, with a 30 m limit per axis.
  Turning keeps the horizon level. Move along the ground plane and adjust height
  separately. **Roll** in Free Camera banks the 3D view in one-degree steps.
  **2D Roll** in Photo Tools rotates and crops the finished frame. Choose **Hide**
  to remove a hero or the whole team from the shot. The game
  redraws for each step. Some effects may advance and objects outside
  the original view may be missing. Reset to recover the original frame.

Open **Settings** to choose **Single Screen**, **Picture in Picture** or
**Side by Side** for each game. In Single Screen mode, *Rise of Lyric* shows
the TV view. The 3DS games move touch buttons, maps and hints into the main
view when they recognize the scene. You can set the 3DS render scale from
1× to 4× (default 3×).

In Single Screen mode, recognized stage hints show a short preview beside
the speaker in the lower left. Click **+** to read the full hint and use
its touch buttons. Click **−** to collapse it. **F2** or **R3** enlarges
the touch screen, and **F3** switches layouts without leaving the game.
Some menus still show both screens, and transitions can switch layouts briefly.

At an Enerbeam slingshot in *Shattered Crystal*, Single Screen shows a
touch panel in the lower right. Drag the purple ring down and release it
to launch. With a controller, pull the right stick down and let it
spring back to center. This works automatically at the slingshot.
The panel disappears as you take off. In the enlarged touch view
(**F2** or **R3**), the right stick still moves the pointer.

## Recompiled Settings

On desktop, launch the game from **Boom Recompiled**. Press **F1** or click **L3 + R3**
together on the same controller to pause and open the launcher's **Settings**
tab for the current game. Use the D-pad, arrow keys or mouse. **B / Esc**,
**Resume** or the shortcut takes you back to the same session. Outside Settings,
**Esc** still sends Start or Plus. The standalone game executable has no picker.

Layout, monitor and control changes take effect when you resume. The launcher saves
your choices per game. Render scale and renderer changes apply on the next
launch. **Return to Games** asks for confirmation before closing the game.
Save your progress in the game first. On 3DS, a solo R3 toggles zoom on release.

## Local Nintendo 3DS Connect

Import both games and choose a connection mode in **Extras → Improvement → Local Link** on Windows. The same preference applies to both games. No second device or network is needed.

**Live** (Windows default when both games are ready) opens the other game alongside the one you are playing. Start from either menu, then use the same steps in the other game.

- **Rise of Lyric** on the left — load the file that should receive the reward and select **Nintendo 3DS Connect**. Confirm to start searching.
- **Shattered Crystal** on the right — load a save, then use **Start → Connect to Wii U → Start connection** on the world map. Both 3DS screens appear on the right.

Only the newly opened game receives gameplay input. Press **F1** or **L3 + R3** to cancel while waiting. Once both games acknowledge the transfer, the results remain visible for five seconds before the second game closes and the original layout returns.

**Quick** (also used on other desktop platforms) uses saved progress. Create a *Shattered Crystal* save. From the world map, press **Start → Connect to Wii U → Start connection** to choose the current slot. Return to the launcher, start *Rise of Lyric*, select the file to receive the rewards and open **Nintendo 3DS Connect**.

In Quick mode the launcher reads the selected slot when starting *Rise of Lyric*. Before choosing a slot it uses the highest valid progress in the currently imported region. An empty or unreadable selected slot cannot grant rewards. Select another slot in *Shattered Crystal* to switch. The first link increases ring capacity. Winning the Sticks race, winning the Metal Sonic race and defeating Lyric unlock further Money Bags upgrades.

## Desktop Extras

Open **Extras** from the launcher or its in-game settings. Use Left and Right to switch sections, Up and Down to pick a row, and Confirm to act. The **Control Guide** still lists your bindings.

- **Completion Tracker** in *Rise of Lyric* shows each slot's last saved percentage and seven contributing goals. Total Rings Collected counts toward 25,000 across stages. Story progress counts milestones, not levels.
- **Extras → Achievements** tracks 64 local achievements in *Rise of Lyric*, 50 in *Shattered Crystal* and 100 in *Fire & Ice*. Each game has five groups. Use Up and Down to browse, Confirm to jump to the next group, or click a group or ring.
- In *Fire & Ice*, earn #1–94 to unlock #95. The five Secrets are optional. For Stage Mastery, collect three Hammer Parts, three Junk Parts and the Challenge Room card for each main stage in one save slot. Rival Race tracks count when unlocked. US and European saves share the list. Live actions require the supported US game code and an up-to-date executable.
- In *Shattered Crystal*, earn #1–44 to unlock #45. The five Secrets are optional. Stage Mastery tracks six Blueprint Fragments and five Crystal Shards per adventure. The game checks each collection and milestone within a single save slot. US and European saves share the list. Hero actions and run-specific challenges require the supported US game code. Rebuild older standalone game executables to enable them.
- Existing saves unlock eligible goals automatically. Unlocks carry over across slots and new games. During play, each unlock appears briefly in the lower right with its badge, speaker, category and title. The cards use the game's colors and font, with the launcher font as a fallback. Each card plays a short sound from your game files through the game audio output. If the sound is unavailable or the game is muted, the card appears silently. **Clear achievements** resets only the selected game's list and counters after confirmation. Saves and backups stay intact, so qualifying saves unlock their goals again.
- In *Rise of Lyric*, earn #1–55 for the main set award. The eight Secrets are optional. Finish the story to unlock **Faster Hub Movement**. Complete all seven Completion Tracker goals in one slot to unlock **Faster Stage Movement**. A rounded 100% alone does not count. Both rewards carry over from older versions.
- Select **Prepare** once to update an older portable *Rise of Lyric* build. For source builds, run the [local build steps](docs/local-games.md) again. Hero actions and timed challenges require the supported US base game code. Updated versions still earn save-based goals and share the same achievement list.
- **Save Backups** keeps up to five distinct snapshots per game and save location, taken before and after play. Return to Games to restore one. The confirmation defaults to Cancel. Restoring replaces **all slots** in that save location and backs up current saves first. US and European 3DS saves have separate histories.
- In *Rise of Lyric*, open **Extras → Improvement → Gameplay** to set **Faster Hub Movement** and **Faster Stage Movement** separately. Press Confirm to cycle through **OFF**, **1.25×**, **1.5×**, **1.75×** and **2×**. Select **Resume** to apply both settings. Both default to OFF. Locked rows show the required achievement. Saved speeds only apply after unlocking the corresponding reward. The multipliers affect player-controlled running and sprinting. AI teammates, vertical speed and scripted chase movement stay unchanged. Higher speed can carry you farther when jumping or cause you to overshoot a turn.
- **Extras → Improvement → Gameplay → Knuckles Jump Fix** is off by default for the base version of *Rise of Lyric*. Enable it to resume Knuckles’ rising air attack after a pause, preventing repeated jumps before landing. Select **Resume** to apply changes during play. If the desktop launcher shows **Prepare** after you enable the fix, select it once to update the local build.
- In **Extras → Improvement → Gameplay → Luminous Suits DLC**, select your extracted US DLC folder containing `code`, `content` and `meta`. If prompted, choose the matching `title.tik` from your own DLC dump. The launcher saves only local paths. Relaunch, select a save, then set **Alternate Outfits** to **On** below **Nintendo 3DS Connect**. **Unlink** restores automatic detection of the game’s `dlc` folder or WUA. This replaces the fan-made glow setting.
- **Extras → Improvement → Gameplay → Accurate Completion** is optional for *Rise of Lyric*. File Select and Completion Tracker show two decimal places based on the seven saved goals, without the original bonus. Incomplete files stop at 99.99% even when rounding would show 100.00%. This leaves saves and unlocks unchanged. Turn it off to restore the original display.
- **Improvement** groups options in a scrolling list. Open it directly with **Settings → Advanced Options**. Back returns to that row when you use this shortcut. Use Up and Down, the mouse wheel, or the scroll bar. Press Confirm or click a row to change its value.
  - **Music → Lower music** is off by default. Choose **Dialogue**, **Background** (neither game window has focus), **Dialogue or background**, or **Always**. **Reduce by** sets a single reduction of 25%, 50%, 75% or 100%. Overlapping triggers use the same reduction. Dialogue and effects keep their own levels. The desktop launcher shares these settings across all games. Select **Resume** after changing them in play.
  - Dialogue follows the game's voice cues, including character exclamations on 3DS. Only separately identified music can be lowered. Audio mixed into a movie stays unchanged. Rise of Lyric requires the supported base game audio categories.
  - **Background** can mute or pause gameplay when neither game window has focus. Both options are off by default and apply to all three games.
  - **Graphics** shares the current game's aspect ratio, interpolation and resolution options with **Settings**, including shadow resolution for *Rise of Lyric*.

## Controls

In desktop **Controls** (F6), select **Prompts** with the mouse,
press **P**, or click the left stick to cycle Auto, Nintendo, Xbox and
PlayStation. Auto follows the last controller used. Unknown models use
Nintendo labels. Keyboard input restores keyboard hints.

Open **Extras → Control Guide** with a controller, including from the in-game pause menu,
to see which physical buttons match the game’s original controls. The guide
uses your current bindings. Original prompts baked into game artwork stay
unchanged.

On desktop, open the **Controls** tab next to **Settings**
or press **F6** in the launcher or pause menu. Each game and the launcher
have separate profiles. Keyboard and controller bindings are saved independently.

### Rise of Lyric local multiplayer (desktop)

Open **Controls** for Rise of Lyric and select **P1–P4** with the mouse,
**1–4**, or **C / R3**. Use **A / D**, the device arrows or the controller's
**Start** button to change the device for that player. Bindings and prompt
preferences are saved separately for each player. **Tab** switches to the
shared Launcher profile. Any device can still navigate the launcher and its
in-game overlay.

P1 starts on **Auto** and uses the keyboard and any unassigned controllers.
P2–P4 start **Disabled**. Each device can be assigned to one player at a time.
For example, leave P1 on Auto and give P2 the keyboard to play with one
controller and one keyboard. To move an assigned device, release it in the
current player's tab first. If identical controllers expose no unique serial
or device path, check their order after restarting the game.

- **Story Mode** supports two players. Press **Plus** on P2's device during
  gameplay to join. Use **Player 2 Dropout** in the game's pause menu to leave.
  On desktop, joining switches **Single Screen** to **Side by Side** and keeps
  other layouts unless you saved a separate 2P preference. Dropping out
  restores the exact view you had before P2 joined.
  **F3** and **Screen Layout (2P)** save your co-op layout separately.
  If you select **Single Screen**, P2 may lose sight of their view. Choose
  **Yes** for this session, **No** to keep the current view, or
  **Yes, Remember My Choice** to use Single Screen on future joins.
  Automatic switching has been verified with the US base game (v0).
  Unrecognized game builds keep manual layout controls.
- **Team Challenges** supports up to four players. At **Select Hero**, press
  the mapped **A** button on each extra device to join, then choose a hero.

### Rise of Lyric LAN Play (experimental)

Two desktops on the same trusted network can try the opening of Story Mode.
Each needs the same launcher build and US game revision. Each runs the game
locally with a temporary save. The games can fall out of sync.

Open **Extras → LAN Play → Host LAN Game**. After startup, the game copies
a single-use invitation to the clipboard. Send it privately to the other
player, who copies it and selects **Join LAN Game**. See the
[LAN Play guide](docs/lan-play.md) for controls and limitations.

### Mouse camera and combat

For **Rise of Lyric** on desktop, open **Controls**, select the player using
the keyboard and click **Mouse** or press **M**. Turn on **Mouse controls**.
If the switch reads **On (inactive)**, select the player who has the keyboard
or assign **Keyboard** under **Device**. P1 on **Auto** uses the keyboard
unless another player has it.

During play, **left-click the TV picture** to capture the mouse. The first
click only captures the pointer. GamePad clicks still work as touch input.
Press **F1** to open settings and release the pointer. After **Resume** or
switching back to the game, click the TV again. **F7** still toggles capture
without opening settings and closes the enlarged **F2** GamePad view on capture.

- Move the mouse to control the right stick. Adjust sensitivity and invert
  vertical movement on the Mouse page. Levels 6–10 reach full stick deflection
  with less travel. The game still limits maximum turn speed.
- Left click defaults to **Y** (attack). Use the arrows to assign any of
  the five buttons or leave them unbound. Mouse settings are saved per player.
- If F7 already has a keyboard binding, move it to another key first.
  To reset only the mouse settings, press **R** twice on the Mouse page.

### Editing bindings

PlayStation controllers default to **Cross (×)** to confirm and **Circle (○)**
to go back in the launcher. Saved button assignments take priority. To restore
automatic defaults, reset the Launcher profile. Gameplay bindings stay separate.

1. Press **Tab** or the top face button to switch profiles. Use **PgUp / PgDn**
   or the triggers to turn pages. **Q / E** and the shoulder buttons switch tabs.
2. Click a binding, or use the arrows or D-pad and press **Enter** or the confirm
   button (Cross on PlayStation, right face button otherwise). Press the new key, button or trigger. If another action uses it,
   press it again to confirm the swap or replacement.
3. Press **F6** or click to cancel capture. Press **R** twice to reset just the
   current profile. **Esc** returns to Settings.

The editor keeps its own fixed navigation. **F1**, **F6**, **F11** and the
**L3 + R3** pause shortcut stay reserved. In-game changes take effect when you
resume.

For **Shattered Crystal** and **Fire & Ice**, you can also tilt the left stick
to bind each direction. To move with the D-pad, select the controller cell
for **Move up**, press D-pad up twice to confirm the swap, and repeat for
down, left and right. The left stick now sends the game's D-pad inputs for
character selection. The default layout preserves analog movement. Stick
clicks, the right stick and launcher navigation are independent.

Old 3DS profiles that already use a matching D-pad direction for movement
get the corresponding stick direction in the empty D-pad slot. Existing
button assignments are kept. When a button handles movement and the matching
stick direction is unused, that direction still works for movement until
you assign it elsewhere. Each game has its own profile.

### Default controls

Use a gamepad, keyboard or mouse. In the launcher, use the D-pad or arrow
keys to move, **Enter** to confirm and **Esc** to go back.
**X / Tab** opens Settings. **LB / RB** or **Q / E** switches tabs.

| In game | 3DS keyboard | Wii U keyboard |
| --- | --- | --- |
| Circle Pad / left stick | Arrow keys | W A S D |
| D-pad | I J K L | Arrow keys |
| A / B / X / Y | X / Z / S / A | Z / X / C / V |
| L / R | Q / W | Q / E |
| ZL / ZR | — | 1 / 3 |
| Start / Plus | Enter or Esc | Enter or Esc |
| Select / Minus | Backspace | Tab |
| Enlarge touch screen / cycle layouts | F2 / F3 | F2 / F3 |
| Swap screens in Dual Fullscreen | F4 | F4 |

Click or drag on the visible touch screen. On 3DS, R3 toggles the enlarged
screen. Aim with the right stick and hold L3 to touch.

## Development

- [Build, local files and troubleshooting](docs/building.md)
- [Supported versions and local game builds](docs/local-games.md)
- [Synthetic regression tests](tests/README.md) · [File and distribution rules](LEGAL.md)
- [ARM and Thumb](src/Boom.Arm/README.md) · [PowerPC](src/Boom.Ppc/README.md) · [3DS runtime](src/Boom.Ctr.Runtime/README.md)
- [Architecture and open issues in Traditional Chinese](docs/PLAN.md)

When reporting a problem, include the game, what you did, the display layout
and your GPU. Remove personal paths from any log excerpts. Keep game files,
keys, saves and generated code out of issues, commits and build artifacts.

## Credits

Thank you to everyone who has opened an issue or submitted a pull request.

- [@CEOofBoomSonic](https://x.com/CEOofBoomSonic) shared the concept that inspired
  the game icons and logos in Settings. They also suggested easier Wii U key
  entry, game-specific heading fonts, a second screen in Layout Preview,
  mouse controls and adjustable graphics quality.
- [@arielxhxrdfg](https://github.com/arielxhxrdfg) reported a
  [crash](https://github.com/YuutaTsubasa/BoomRecompiled/issues/36) and
  [misaligned GamePad touch input](https://github.com/YuutaTsubasa/BoomRecompiled/issues/73)
  in *Rise of Lyric*. Their screenshots also helped us track down texture
  and visibility issues at Crater Lake and Slowpoke Isle, and a companion
  issue at Ocean Purification Plant. They also reported controller input
  issues in *Shattered Crystal* and *Fire & Ice* and documented the comic,
  submarine and race layouts in *Shattered Crystal*.
- [@AtlasRevv](https://github.com/AtlasRevv) reported a *Fire & Ice* HUD issue
  and a WUA import error. [@jaksonic06-rgb](https://github.com/jaksonic06-rgb)
  suggested support for importing custom models.
- [@marco14qm-byte](https://github.com/marco14qm-byte) asked for a way to
  import games on Android without a PC.
- Thanks to [@AtlasRevv](https://github.com/AtlasRevv) for reporting a crash
  when switching characters in *Fire & Ice* and to
  [@arielxhxrdfg](https://github.com/arielxhxrdfg) for documenting the tube
  launch in Lyric's Tomb and the map issue after pausing while digging in
  *Shattered Crystal*.

*Sonic Boom* and its characters belong to their respective owners. This is
an independent fan project with no affiliation with SEGA or Nintendo.
The launcher uses [Rubik](src/Boom.Launcher/Fonts/OFL.txt) under the SIL Open
Font License. The launcher and runtimes use SDL3 through `ppy.SDL3-CS`.

[Project license status](LICENSE) · [Third-party notices and shared sources](THIRD_PARTY.md)

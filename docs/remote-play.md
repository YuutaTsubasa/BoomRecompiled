# Remote play preview

This [#68](https://github.com/YuutaTsubasa/BoomRecompiled/issues/68) experiment lets friends play **Rise of Lyric** using one desktop game. The host runs P1 and shares a window. Each guest watches that window in a browser and sends one controller's input. The game, files and save stay on the host. Guest actions can affect that save.

## Start a session

Use a trusted LAN or private network that allows direct WebRTC connections. Start with Edge or Chrome on desktops. These PowerShell commands enable the preview for this launch from the folder containing the executable.

```powershell
$env:BOOM_REMOTE_PLAY = '7845'
try { .\BoomRecompiled.exe } finally { Remove-Item Env:BOOM_REMOTE_PLAY }
```

1. In **Controls**, leave each guest's **Device** set to **Disabled**. Keep local devices assigned as usual. Even a disconnected local assignment reserves its slot. Start **Rise of Lyric** and wait for the game menu.
2. On the **host computer**, open [the controller page](http://127.0.0.1:7845/). Choose **Share game window** and select only the game. Check the preview. The browser may offer audio. All guests see the same window including menus. Avoid sharing a whole desktop or system audio.
3. Click **Save guest page** and send the downloaded HTML file to each guest to open from disk. They can also open a matching copy of [remote-play.html](../tools/remote-play.html) directly. The loopback address is only for the host. Only open HTML from a trusted source.
4. Choose **Create invitation** for one player. Privately send the copied code to that friend. The guest pastes it into **Host invitation**, clicks **Create answer** and sends back their code. Paste it into that same player's **Guest answer** and click **Accept guest**. Repeat with a fresh invitation per guest. Codes contain network details. Exchange them directly and promptly.
5. Keep the host tab open and return to the game. Guests keep their page focused. Click **Enable audio** if audio is available. Use a standard gamepad or the keys shown on the page.

| Mode | Who joins | Joining and leaving |
| --- | --- | --- |
| Story Mode | P2 | During gameplay press **Plus** (Enter). Use **Side by Side** to see both views. Use **Player 2 Dropout** in the pause menu to leave. |
| Team Challenges | P2–P4 | At **Select Hero** press **A** (X key). Move with the arrow keys. Press **B** (Z key) to leave the selection. |

Use the game's leave action before **Disconnect** when possible. Disconnect clears all buttons and sticks and frees the connection. The virtual pad stays attached and idle until a local assignment takes over or the game closes. This avoids repeated pauses when a co-op controller vanishes. The game can keep the player's character. Reinvite the same slot to resume control. **End session** stops sharing and disconnects everyone. Closing the game stops its listener. Without the environment setting, local play runs with no listener.

If the host page will not open, look for `[remote]` in the game log. Choose a free port from 1024 through 65535 and change the URL to match. Use the exact loopback address. Do not expose or forward the port. If pairing times out, check both devices can communicate on the same network and create a new invitation. Guest Wi-Fi isolation, browser privacy settings and NAT can prevent a direct connection. There is no lobby, STUN or TURN service.

## What fits each title

| Title and mode | Existing port support | Remote input and streaming | Synchronized play |
| --- | --- | --- | --- |
| [Rise of Lyric](https://www.nintendo.com/en-gb/Games/Wii-U-games/Sonic-Boom-Rise-of-Lyric-854758.html) | [Desktop Story co-op and four-player Team Challenges](../README.md#rise-of-lyric-local-multiplayer-desktop) use one game with separate pads. | This preview feeds guest pads into the existing local slots. The host encodes video for each guest. Input and video transit add delay. | A native game on every device could render locally and exchange small inputs, if compatible builds can replay identically. |
| [Fire & Ice](https://www.nintendo.com/en-gb/News/2016/September/In-shops-and-on-Nintendo-eShop-now-Sonic-Boom-Fire-Ice-1143068.html) | Two-player Bot Racing has a [scripted two-process Windows test](local-games.md#fire--ice-bot-racing-test) using a local named pipe and separate saves. | Streaming the second instance would also require independent input routing. This preview cannot control it. | Prefer testing the game's wireless messages across two native instances, including latency and lost connections. Each device could keep its own save. |
| [Shattered Crystal](https://www.nintendolife.com/games/3ds/sonic_boom_shattered_crystal) | Single player. Quick and Live link progress to Rise of Lyric. | Sharing one controller would only allow taking turns. | No simultaneous multiplayer mode identified. |

[ChaotixRecompiled](https://github.com/YuutaTsubasa/ChaotixRecompiled/blob/3758e60/docs/NETPLAY.md) assigns separate players, verifies a common starting state and checks for divergence. Its rollback predicts remote input and replays from a snapshot when it guesses wrong. Boom has no equivalent frame-by-frame determinism test or portable snapshots covering the guest threads, memory, pending I/O and GPU work. First replay identical inputs on two builds and compare state hashes. Only consider rollback after proving repeatable restores and measuring replay cost.

The preview keeps a single game clock and save on a desktop. Guests need a WebRTC browser and a keyboard or standard controller. Mobile hosts and touch-only controls are unsupported. Linux and macOS hosts and mobile browsers remain unverified. Synchronized play would require a compatible native build and local game data on every device, including any future mobile participants.

## Connection and test notes

The browser handles direct WebRTC video, optional audio and a data channel for each guest. Only the host browser talks to the game's loopback WebSocket. The host selects the slot. P1 has no endpoint. The listener checks the origin, path and slot, and accepts one connection per available slot. Use a trusted host machine because other local programs can also make local requests.

Each 8-byte message contains a little-endian Wii U button mask and four signed stick axes. The guest samples every 20 ms. Invalid packet lengths or types close the game connection. The game releases held input after 300 ms of silence and times out the socket at 3 seconds. Opening the host overlay suppresses guest input. The guest cannot assign controllers or send launcher commands.

### Two-guest check on separate devices

1. Start Team Challenges → Arena → Village Square. Leave P1 on the first hero. Have P2 and P3 connect from separate guest devices and check moving video on both.
2. Press X on each guest keyboard in turn. Move P2 right and P3 left. Verify only the expected marker moves each time. Try assigning a local controller to the remaining slot.
3. Disconnect P2, move P3 right, then invite a replacement P2. Check P2 resumes the same marker. Press Z on each guest to leave the game, then **End session**. Verify P1 still works and local play works after relaunch without the setting.

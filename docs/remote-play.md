# Online Play

This [#68](https://github.com/YuutaTsubasa/BoomRecompiled/issues/68) preview lets friends play **Rise of Lyric** from one desktop. The host plays P1 and shares a game window. Each guest watches in a browser and controls one player. Game data and saves stay on the host. Guests can affect that save.

## Start a session

1. In **Controls**, set the **Device** for each guest to **Disabled**. A disconnected local assignment still reserves its slot. Prepare Rise of Lyric in **Games**.
2. In the desktop launcher, open **Extras → Online Play → Create Room**. Wait for the game menu. The browser opens on the host computer. Try Edge or Chrome. The launcher can cache the title art from your own game locally. The guest download and room service contain no game images.
3. Choose **Stream Settings** if needed, then **Share Game Window**. Select only the game and check the preview. Avoid sharing the desktop or unrelated audio.
4. Choose one pairing method below. Keep the host page open while playing. Guests should focus their browser tab. **How to Play** lists the keyboard controls. A standard gamepad and on-screen **Touch controls** are also available.

### Direct Invite

Use this on a trusted LAN without a room service. For other networks each player can first supply trusted STUN or TURN details under **Connection Settings**.

1. Guests choose **Extras → Online Play → Join Room → Use Invitation**. No local game is required. Alternatively the host can **Save Guest Page** and send that HTML file privately. Only open files from someone you trust.
2. The host chooses **Invite** beside a player and sends the code to that guest. The guest pastes it in **Host invitation**, chooses **Create answer** and sends the reply back.
3. Paste the reply into **Guest answer** for the same slot and choose **Accept guest**. Repeat for each player. Codes contain network information. Use a fresh invitation after a disconnect.

Keep both tabs open while exchanging codes. The guest page waits up to 90 seconds after generating an answer. A brief interruption during setup no longer clears the answer. The browser can still report a permanent failure earlier if it cannot reach the other player. If that happens across different networks, check **Connection Settings** on both sides and create a new invitation. Some networks require a TURN relay.

### Room Code

Use a [trusted room server](#run-a-room-server). The project does not provide a public server.

1. Select **Room Code**, enter the server origin, set an optional password and supply the host access key if required. Choose **Create Room**.
2. Send **Copy join link** privately. Alternatively guests choose **Join with Code** on their guest page and enter the same server and six-digit room number. Enter a player name and any room password.
3. Confirm the name with your friend, choose P2, P3 or P4 and **Admit**. Names are self-reported. **Decline** rejects a request. **Remove** disconnects a player. The browser retries an interrupted peer connection for up to 30 seconds while both tabs remain open. Closing a tab or losing the room may require a fresh invitation.

## Play and leave

| Mode | Who joins | Joining and leaving |
| --- | --- | --- |
| Story Mode | P2 | During gameplay press **Plus** (Enter). Use **Side by Side** to see both views. Use **Player 2 Dropout** in the pause menu to leave. |
| Team Challenges | P2–P4 | At **Select Hero** press **A** (X key). Move with the arrow keys. Press **B** (Z key) to leave the selection. |

In Story, select **Side by Side** in the game before switching **Settings → View** to **Story · P1 left / P2 right**. This crops the centered 16:9 capture into two views. P1 can expand the left preview and P2 receives the right view. Framing depends on the captured window. Switch back to **Shared game window** for menus and Team Challenges. This is a viewing aid. Anyone you invite may see the full window.

Auto quality adjusts each sender using network round-trip time and packet loss. Manual 720p and 1080p settings at 30 or 60 FPS are ceilings. Actual video depends on the capture, browser and connection. RTT excludes capture, encoding, display and game processing. For sound, request audio before sharing, include it in the browser picker if offered and choose **Enable audio** as a guest. Some capture sources provide no sound.

Use the game's leave action before disconnecting. The virtual pad stays attached and idle to avoid repeated pauses. Reinvite the same slot to resume control. **Close room** releases the guests. **End Session** also stops window sharing. Closing the game stops its local listener. **Local Play** starts without remote input.

## Run a room server

Run `python tools/remote-rooms.py` with Python 3.12 and the matching HTML file beside it. For a single-machine test use `http://127.0.0.1:7846` as the server. Other devices need a trusted HTTPS origin. Put the loopback service behind a reverse proxy with access restrictions, rate limits and timeouts. Forward GET `/join` and POST/OPTIONS `/v1`. Avoid logging request bodies. The service allows requests from local guest files and the host page. It sees pairing data and room passwords. Use a unique password.

- Set `BOOM_ROOM_KEY` on the server to restrict room creation. Share that key only with hosts.
- Optionally set `BOOM_STUN_URL`. If peers cannot connect directly, configure a separate TURN service. Set `BOOM_TURN_URL`, `BOOM_TURN_SECRET` (the coturn REST shared secret) and `BOOM_ROOM_KEY`. Only the server needs the shared secret. Hosts and admitted guests receive temporary credentials.
- The service keeps rooms in memory. Entries expire after 45 seconds without contact. Restarting the service clears the rooms. Video, sound and input use WebRTC directly or through TURN.

## Troubleshooting

Only the host opens [the local controller page](http://127.0.0.1:7845/). Do not forward this port. Check the game log for `[remote]` if the page fails to open. For standalone launches set `BOOM_REMOTE_PLAY` to an unused port from 1024 to 65535 and open that loopback address yourself. Browser privacy settings, Wi-Fi client isolation and NAT can prevent direct connections. Test local pairing before troubleshooting Internet access.

## What fits each title

| Title and mode | Existing port support | Remote input and streaming | Synchronized play |
| --- | --- | --- | --- |
| [Rise of Lyric](https://www.nintendo.com/en-gb/Games/Wii-U-games/Sonic-Boom-Rise-of-Lyric-854758.html) | [Desktop Story co-op and four-player Team Challenges](../README.md#rise-of-lyric-local-multiplayer-desktop) use one game with separate pads. | This preview feeds guest pads into the existing local slots. The host encodes video for each guest. Input and video transit add delay. | A native game on every device could render locally and exchange small inputs, if compatible builds can replay identically. |
| [Fire & Ice](https://www.nintendo.com/en-gb/News/2016/September/In-shops-and-on-Nintendo-eShop-now-Sonic-Boom-Fire-Ice-1143068.html) | Two-player Bot Racing has a [scripted two-process Windows test](local-games.md#fire--ice-bot-racing-test) using a local named pipe and separate saves. | Streaming the second instance would also require independent input routing. This preview cannot control it. | Try the [private LAN transport](bot-network.md) with a native game on each desktop and separate saves. A full cross-machine race still needs verification. |
| [Shattered Crystal](https://www.nintendolife.com/games/3ds/sonic_boom_shattered_crystal) | Single player. Quick and Live link progress to Rise of Lyric. | Sharing one controller would only allow taking turns. | No simultaneous multiplayer mode identified. |

[ChaotixRecompiled](https://github.com/YuutaTsubasa/ChaotixRecompiled/blob/3758e60/docs/NETPLAY.md) assigns separate players, verifies a common starting state and checks for divergence. Its rollback predicts remote input and replays from a snapshot when it guesses wrong. The [replay probe](netplay-replay.md) compares two scripted runs. On Windows, two isolated boots with 150 neutral steps had matching controller observations and draw counts across 151 common swaps. Register and stack digests differed at the first swap. That alone does not establish gameplay divergence. Repeatable state restoration remains unproven. This preview uses one game clock and does not enable rollback.

## Connection and test notes

The browser handles WebRTC video, optional audio and a data channel for each guest. Only the host browser talks to the game's loopback WebSocket. The host selects the slot. P1 has no endpoint. The listener checks the origin, path and slot, and accepts one connection per available slot. Use a trusted host machine because other local programs can also make local requests.

Each 8-byte message contains a little-endian Wii U button mask and four signed stick axes. The guest samples every 20 ms. Invalid packet lengths or types close the game connection. The game releases held input after 300 ms of silence and times out the socket at 3 seconds. Opening the host overlay suppresses guest input. The guest cannot assign controllers or send launcher commands.

### Two-guest check on separate devices

1. Start Team Challenges → Arena → Village Square. Leave P1 on the first hero. Have P2 and P3 connect from separate guest devices and check moving video on both.
2. Press X on each guest keyboard in turn. Move P2 right and P3 left. Verify only the expected marker moves each time. Try assigning a local controller to the remaining slot.
3. Disconnect P2, move P3 right, then invite a replacement P2. Check P2 resumes the same marker. Press Z on each guest to leave the game, then **End session**. Verify P1 still works and local play works after choosing **Local Play**.

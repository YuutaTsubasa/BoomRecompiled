# Rise of Lyric LAN Play (experimental)

This two-player test covers the opening of Story Mode on desktop. Each
computer runs the game and renders its own picture. The games exchange
controller inputs and timing information. No video or audio is streamed.
Both players start a new game. Progress is lost on exit, and the two
games can fall out of sync.

## Before you start

- Use two computers on the same trusted private network. Install the same
  desktop build and [prepare the same US revision](local-games.md#rise-of-lyric-sources)
  of the game on both. For the first test, use the US base game and leave
  mods off.
- On **each** computer, open **Controls** and check the keyboard or gamepad
  assigned to **P1**. Both players use their own P1 bindings.
- Save anything you need from the host clipboard. Starting a host session
  replaces its contents with an invitation.

## Connect and play

1. Both players select **Rise of Lyric → Extras → LAN Play**.
2. The host chooses **Host LAN Game**. At the main menu, the game copies
   a single-use invitation to the clipboard. Paste it into a private
   message to the other player. Keep it out of screenshots and issue reports.
3. The guest copies the entire invitation, then chooses **Join LAN Game**
   to read it from the clipboard. The host waits up to two minutes. If the
   connection fails or times out, host a new game for a fresh invitation.
4. The host (P1) starts Story Mode. Once the host can move, the guest
   presses **Plus** (default **Enter**) to join as P2. Keep the game window
   focused on each computer while playing.

Each game waits for the other, so a slow computer or network can slow
both players down. If the players see different events or positions, end
the session on both machines and start again. For two players sharing one
computer or for Team Challenges, use
[local multiplayer](../README.md#rise-of-lyric-local-multiplayer-desktop).

Developers can compare scripted runs with the [replay probe](netplay-replay.md).

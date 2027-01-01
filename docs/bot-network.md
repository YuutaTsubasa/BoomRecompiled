# Fire & Ice Bot Racing on two computers

This desktop experiment connects two standalone Fire & Ice runtimes over a private IPv4 network. Each player runs a matching build with their own game data, controls and save. Only the game's emulated local wireless messages travel between machines. Each player sees their own screens. For two instances on one machine, keep using the [local named-pipe test](local-games.md#fire--ice-bot-racing-test).

## Pair the two runtimes

Use two trusted computers on the same LAN or private network. Each should have Thunder Island and a Bot Racer unlocked. Keep a backup of each save. Open a terminal in each game's normal run directory. Append the options below to the **standalone game command** on that machine. The desktop launcher does not prompt for these arguments.

1. Start the **guest** with `--fi-connect`. It waits in the terminal for an invitation before launching the game.
2. Start the **host** with `--fi-listen 192.168.1.22:7846`. Replace the example address with the host's own private IPv4 address. Choose a free TCP port from 1024 to 65535. The host binds only that address. It accepts loopback for testing and the private ranges 10/8, 172.16/12 and 192.168/16. Do not forward the port to the Internet.
3. Privately send the entire line beginning with `boom-fi-v1~` to the guest. It includes a network address, a certificate fingerprint and a random access token. Keep it out of public logs, screenshots and streams. The guest pastes this line into the terminal and presses Enter within one minute. Both terminals may show the code.
4. In **Thunder Island → Bot Racing**, pick **Host Race**, a track and a racer on the host. Pick **Join Race**, a racer and the host's name on the guest.
5. Finish the race or leave the lobby. Players can join another race on the same connection. Closing either runtime ends the connection. Restart both to pair again.

If the invitation fails, check that both computers can reach each other on the private network and that the chosen port is available. The listener closes after one connection attempt, including an invalid one. Start a fresh pair after a timeout, disconnection or rejected code. Without any FI multiplayer arguments the game opens no listener.

## Verification and limits

The guest checks the host's TLS certificate against the fingerprint before sending the token. The host verifies the token before accepting game packets. Both use the same bounded packet queues as the local transport. The guest uses its own standard save directory. Only the same-machine `--fi-guest` mode uses a `bot-p2` copy.

The synthetic tests run both endpoints on loopback. They cover invalid invitations, two-way traffic, disconnect, lobby discovery, joining, exchanging game messages, leaving and rejoining. A separate M1 Mac host and Windows guest test ran the same transport over the LAN. Both ends verified 16 round trips of 2,048-byte synthetic messages, and the host detected the guest disconnect. A full two-computer race should additionally check separate input, matching race results, interrupted connections and independent saves. There is no relay, reconnect during a race or prediction of late packets.

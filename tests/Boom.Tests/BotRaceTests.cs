using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Net;
using System.Security.Cryptography;
using Boom.Ctr;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class BotRaceTests
{
    private const int WAIT_MS = 5000, FIRST = 0;

    private const uint LINK_LEVEL = Runtime.SHARED_PAGE + 0x66, FULL_SIGNAL = 3;
    private const uint IPC = 0x09500000, PAGE = 0x1000, NETWORK = IPC + 0x200, BUFFER = IPC + 0x400;
    private const uint ENTRIES = 8, MASK = 46, SLOT = IPC + 0x100, SIZE = IPC + 8, SOURCE = IPC + 12, RESULT = IPC + 4;
    private const uint INIT = 0x1B0302, CREATE = 0x1D0044, SEARCH = 0xF0404, CONNECT = 0x1E0084;
    private const uint BIND = 0x120100, SEND = 0x170182, RECEIVE = 0x1400C0, STATUS = 0xB0000, LEAVE = 0xA0000;
    private const uint CHANNEL = 0x5901, PEER = 0x2FFFF, BROADCAST = 0xFFFF, BINDING = 1, EMPTY = 0;
    private const uint STATIC = 0x100002, CAPACITY = 64, WORDS = 16, FRAME = 0x12345678, WORD = sizeof(uint);

    internal static void Saves()
    {
        const string save = "save", marker = "save.formatted", file = "game_save.dat";
        const string original = "original", changed = "player two";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var source = root.CreateSubdirectory(save).FullName;
            File.WriteAllText(Path.Combine(root.FullName, marker), original);
            File.WriteAllText(Path.Combine(source, file), original);
            var target = BotRaceService.GuestSave(source);
            Equal(original, File.ReadAllText(Path.Combine(target, file)));
            Equal(original, File.ReadAllText(Path.Combine(Path.GetDirectoryName(target)!, marker)));
            File.WriteAllText(Path.Combine(target, file), changed);
            Equal(target, BotRaceService.GuestSave(source));
            Equal(changed, File.ReadAllText(Path.Combine(target, file)));
            Equal(original, File.ReadAllText(Path.Combine(source, file)));
        }
        finally { root.Delete(true); }
    }

    internal static void Session()
    {
        M.Initialize();
        M.Map(IPC, PAGE);
        M.Map(Runtime.SHARED_PAGE, PAGE);
        var id = Guid.NewGuid();
        using var solo = new BotRaceService(null);
        _Call(solo, INIT);
        _Scan(solo);
        Equal(EMPTY, M.R32(BUFFER + ENTRIES));
        _Session(new BotWire(id, true), new BotWire(id, false));
        var server = _Host(out var code);
        _Session(server, new BotWire(BotNetwork.Read(code).Connect));
    }

    private static void _Session(BotWire server, BotWire client)
    {
        using var host = new BotRaceService(server);
        using var guest = new BotRaceService(client);
        _Call(host, INIT);
        _Call(guest, INIT);
        M.Span(NETWORK, BotLobby.NETWORK).Clear();
        _Call(host, CREATE, EMPTY, EMPTY, NETWORK);
        _Call(host, BIND, BINDING, CAPACITY, CHANNEL, PEER);
        _Join(guest);
        Equal(FULL_SIGNAL, M.R8(LINK_LEVEL));
        _Exchange(host, guest, BotLobby.HOST);
        _Exchange(guest, host, BotLobby.CLIENT);
        _Call(guest, LEAVE);
        Equal(true, SpinWait.SpinUntil(() =>
        {
            _Call(host, STATUS);
            return M.R8(SIZE + MASK) == BotLobby.SOLO;
        }, WAIT_MS));
        Equal(EMPTY, M.R8(LINK_LEVEL));
        _Join(guest);
        _Exchange(guest, host, BotLobby.CLIENT);
    }

    private static void _Scan(BotRaceService guest)
    {
        const int scanWords = 20, last = 19;
        const uint space = 2048;
        var scan = new uint[scanWords];
        scan[FIRST] = space;
        scan[last] = BUFFER;
        _Call(guest, SEARCH, scan);
    }

    private static void _Join(BotRaceService guest)
    {
        const int room = 1;
        Equal(true, SpinWait.SpinUntil(() =>
        {
            _Scan(guest);
            return M.R32(BUFFER + ENTRIES) == room;
        }, WAIT_MS));
        _Call(guest, CONNECT);
        _Call(guest, BIND, BINDING, CAPACITY, CHANNEL, PEER);
        Equal(true, SpinWait.SpinUntil(() =>
        {
            _Call(guest, STATUS);
            return M.R8(SIZE + MASK) == BotLobby.BOTH;
        }, WAIT_MS));
    }

    private static void _Exchange(BotRaceService sender, BotRaceService receiver, uint source)
    {
        M.W32(BUFFER, FRAME);
        _Call(sender, SEND, EMPTY, BROADCAST, CHANNEL, WORDS, WORD, EMPTY, EMPTY, BUFFER);
        M.W32(BUFFER, EMPTY);
        M.W32(SLOT, STATIC);
        M.W32(SLOT + WORD, BUFFER);
        Equal(true, SpinWait.SpinUntil(() =>
        {
            _Call(receiver, RECEIVE, BINDING, WORDS, CAPACITY);
            return M.R32(SIZE) == WORD;
        }, WAIT_MS));
        Equal(source, M.R32(SOURCE));
        Equal(FRAME, M.R32(BUFFER));
        _Call(receiver, RECEIVE, BINDING, WORDS, CAPACITY);
        Equal(EMPTY, M.R32(SIZE));
    }

    private static void _Call(BotRaceService service, uint header, params uint[] words)
    {
        M.Span(IPC, (int)(SLOT - IPC)).Clear();
        M.W32(IPC, header);
        var bytes = MemoryMarshal.AsBytes(words.AsSpan());
        bytes.CopyTo(M.Span(RESULT, bytes.Length));
        service.Handle(new IpcRequest(IPC));
        Equal(EMPTY, M.R32(RESULT));
    }

    internal static void Pair()
    {
        var session = Guid.NewGuid();
        using var host = new BotWire(session, true);
        _Pair(host, new BotWire(session, false));
    }

    internal static void PrivateRace()
    {
        const string privateHost = "192.168.0.22:7846", any = "0.0.0.0:7846", publicHost = "203.0.113.1:7846";
        const string invalid = "not an invitation";
        Equal(privateHost, BotNetwork.Parse(privateHost).ToString());
        Throws<ArgumentException>(() => BotNetwork.Parse(any));
        Throws<ArgumentException>(() => BotNetwork.Parse(publicHost));
        Throws<ArgumentException>(() => BotNetwork.Read(invalid));
        using var host = _Host(out var code);
        var guest = BotNetwork.Read(code);
        _Pair(host, new BotWire(guest.Connect));
        _Reject(true);
        _Reject(false);
    }

    private static BotWire _Host(out string code)
    {
        const int automatic = 0;
        var invitation = new TaskCompletionSource<string>();
        var local = new IPEndPoint(IPAddress.Loopback, automatic);
        var host = new BotWire(token => BotNetwork.Listen(local, invitation.SetResult, token));
        code = invitation.Task.WaitAsync(TimeSpan.FromMilliseconds(WAIT_MS)).GetAwaiter().GetResult();
        return host;
    }

    private static void _Reject(bool wrongPin)
    {
        const char separator = '~';
        const int secret = 3, fingerprint = 2, rest = 1;
        const char flip = 'A', other = 'B';
        using var host = _Host(out var code);
        var fields = code.Split(separator);
        int field = wrongPin ? fingerprint : secret;
        var value = fields[field];
        fields[field] = (value[FIRST] == flip ? other : flip) + value[rest..];
        var invitation = BotNetwork.Read(string.Join(separator, fields));
        using var guest = new BotWire(invitation.Connect);
        Equal(true, host.Completion.Wait(WAIT_MS));
        Equal(true, guest.Completion.Wait(WAIT_MS));
        Equal(false, host.Receive(out _));
        Equal(false, guest.Send([FIRST]));
    }

    private static void _Pair(BotWire host, BotWire peer)
    {
        using (var guest = peer)
        {
            const byte ready = 1, start = 2;
            Equal(false, host.Send([]));
            Equal(false, host.Send(new byte[BotWire.MAX_PACKET + 1]));
            Equal(true, host.Send([ready]));
            Equal(true, host.Send([start]));
            _Read(guest, [ready]);
            _Read(guest, [start]);
            var payload = new byte[BotWire.MAX_PACKET];
            Random.Shared.NextBytes(payload);
            Equal(true, guest.Send(payload));
            _Read(host, payload);
        }

        Equal(true, host.Completion.Wait(WAIT_MS));
        Equal(false, host.Send([FIRST]));
    }

    private static void _Read(BotWire wire, byte[] expected)
    {
        byte[]? result = null;
        Equal(true, SpinWait.SpinUntil(() => wire.Receive(out result), WAIT_MS));
        Equal(true, expected.AsSpan().SequenceEqual(result));
    }

    internal static void Discovery()
    {
        const int singleRoom = 1, capacity = 2048, header = 12, count = 8, length = 4, info = header + 28 + 12 + 2, checksum = 31;
        const int comm = 16, sub = 20, appLength = 3, metadata = 52;
        const uint game = 0x01020304, other = 0x01020305;
        const byte lobby = 17, marker = 42;
        var network = new byte[BotLobby.NETWORK];
        BinaryPrimitives.WriteUInt32BigEndian(network.AsSpan(comm), game);
        network[sub] = lobby;
        network[BotLobby.APP_SIZE] = appLength;
        network[BotLobby.APP] = marker;
        var room = new BotLobby();
        room.Create(network, new byte[BotLobby.NODE]);
        Equal(true, room.Matches(game, lobby));
        Equal(false, room.Matches(other, lobby));
        Equal(false, room.Matches(game, lobby + 1));
        Equal(header, BotLobby.Scan(capacity, null).Length);
        Equal(header, BotLobby.Scan(header, room).Length);
        Equal(FIRST, BotLobby.Scan(header - 1, room).Length);
        var scan = BotLobby.Scan(capacity, room);
        Equal(capacity, BinaryPrimitives.ReadInt32LittleEndian(scan));
        Equal(scan.Length, BinaryPrimitives.ReadInt32LittleEndian(scan.AsSpan(length)));
        Equal(singleRoom, BinaryPrimitives.ReadInt32LittleEndian(scan.AsSpan(count)));
        var data = scan.AsSpan(info, metadata + appLength);
        Equal(marker, data[metadata]);
        var digest = data.Slice(checksum, SHA1.HashSizeInBytes).ToArray();
        data.Slice(checksum, SHA1.HashSizeInBytes).Clear();
        Equal(true, SHA1.HashData(data).AsSpan().SequenceEqual(digest));
    }

    internal static void Players()
    {
        const int node = 8, changed = 10, first = 12, second = 14, count = 44, mask = 46;
        var status = BotLobby.Status(BotLobby.HOST, BotLobby.BOTH, BotLobby.CLIENT);
        var bytes = MemoryMarshal.AsBytes(status.AsSpan());
        Equal(BotLobby.HOST, bytes[node]);
        Equal(BotLobby.CLIENT, bytes[changed]);
        Equal(BotLobby.HOST, bytes[first]);
        Equal(BotLobby.CLIENT, bytes[second]);
        Equal(BotLobby.CLIENT, bytes[count]);
        Equal(BotLobby.BOTH, bytes[mask]);
    }
}

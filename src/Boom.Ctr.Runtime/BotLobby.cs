using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Boom.Ctr;

internal sealed class BotLobby
{
    internal const int NODE = 40, NETWORK = 264, APP_SIZE = 63, APP = 64, MAX_APP = NETWORK - APP, NODES = 16;
    internal const byte HOST = 1, CLIENT = 2, BOTH = 3, SOLO = 1;
    internal const int CHANNEL = 6, COUNT = 28, MAX = 29, ID = 24, NODE_ID = 32;
    private const int FIRST = 0, SINGLE = 1, TAG_LENGTH = 1, ROOM_BYTES = sizeof(uint), ID_BYTES = sizeof(ushort);
    private const int STATUS_IDLE = 3, STATUS_HOST = 6, STATUS_CLIENT = 9;
    private const int SELF = 8, CHANGED = 10, NODE_LIST = 12, TOTAL = 44, LIMIT = 45, MASK = 46, STATUS_BYTES = 48;
    private const int COMM = 16, SUB_ID = 20, OUI = 12, ADDRESS = 6, CHANNEL_NUMBER = 1;
    private const int HEADER = 12, LENGTH = 4, ENTRIES = 8, ENTRY = 28, ENTRY_CHANNEL = 5, ENTRY_ADDRESS = 8, FRAME_END = 20, OFFSET = 24;
    private const int CHECKSUM = NETWORK_TAG - 1 - SHA1.HashSizeInBytes;
    private const int FIXED = 12, PREFIX = 2, NETWORK_TAG = APP - OUI, NODE_TAG = 18, TYPE = 3;
    private const byte VENDOR = 0xDD, NODE_TYPE = 24, LOCAL_ADDRESS = 2;
    internal byte[] Network { get; } = new byte[NETWORK];
    internal byte[] Host { get; } = new byte[NODE];

    internal void Create(ReadOnlySpan<byte> network, ReadOnlySpan<byte> node)
    {
        network.CopyTo(Network);
        node.CopyTo(Host);
        Host[NODE_ID] = HOST;
        Network[0] = LOCAL_ADDRESS;
        Network[ADDRESS - 1] = HOST;
        if (Network[CHANNEL] == 0) Network[CHANNEL] = CHANNEL_NUMBER;
        Network[COUNT] = SOLO;
        Network[MAX] = CLIENT;
        Network[APP_SIZE] = Math.Min(Network[APP_SIZE], (byte)MAX_APP);
        Random.Shared.NextBytes(Network.AsSpan(ID, ROOM_BYTES));
    }

    internal bool Matches(uint comm, uint sub) =>
        BinaryPrimitives.ReadUInt32BigEndian(Network.AsSpan(COMM)) == comm && Network[SUB_ID] == sub;

    internal static uint[] Status(byte self, byte mask, byte changed)
    {
        Span<byte> bytes = stackalloc byte[STATUS_BYTES];
        bytes.Clear();
        bytes[0] = self switch { HOST => STATUS_HOST, CLIENT => STATUS_CLIENT, _ => STATUS_IDLE };
        bytes[SELF] = self;
        bytes[CHANGED] = changed;
        bytes[MASK] = mask;
        if (mask != 0)
        {
            bytes[NODE_LIST] = HOST;
            if (mask == BOTH) bytes[NODE_LIST + ID_BYTES] = CLIENT;
            bytes[TOTAL] = mask == BOTH ? CLIENT : SOLO;
            bytes[LIMIT] = CLIENT;
        }

        return MemoryMarshal.Cast<byte, uint>(bytes).ToArray();
    }

    internal static byte[] Scan(int capacity, BotLobby? room)
    {
        if (capacity < HEADER) return [];

        int tag = NETWORK_TAG + (room?.Network[APP_SIZE] ?? FIRST);
        int length = ENTRY + FIXED + PREFIX + tag + PREFIX + NODE_TAG;
        var found = room != null && tag <= NETWORK_TAG + MAX_APP && HEADER + length <= capacity;
        var result = new byte[found ? HEADER + length : HEADER];
        BinaryPrimitives.WriteInt32LittleEndian(result, capacity);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(LENGTH), result.Length);
        if (!found || room == null) return result;

        result[ENTRIES] = SINGLE;
        var entry = result.AsSpan(HEADER);
        BinaryPrimitives.WriteInt32LittleEndian(entry, length);
        entry[ENTRY_CHANNEL] = room.Network[CHANNEL];
        room.Network.AsSpan(FIRST, ADDRESS).CopyTo(entry[ENTRY_ADDRESS..]);
        BinaryPrimitives.WriteInt32LittleEndian(entry[FRAME_END..], length);
        entry[OFFSET] = ENTRY;
        var info = entry[(ENTRY + FIXED)..];
        info[0] = VENDOR;
        info[TAG_LENGTH] = (byte)tag;
        var metadata = info.Slice(PREFIX, tag);
        room.Network.AsSpan(OUI, tag).CopyTo(metadata);
        var checksum = metadata.Slice(CHECKSUM, SHA1.HashSizeInBytes);
        checksum.Clear();
        SHA1.HashData(metadata).CopyTo(checksum);
        var nodes = info[(PREFIX + tag)..];
        nodes[0] = VENDOR;
        nodes[TAG_LENGTH] = NODE_TAG;
        room.Network.AsSpan(OUI, TYPE).CopyTo(nodes[PREFIX..]);
        nodes[PREFIX + TYPE] = NODE_TYPE;
        return result;
    }
}

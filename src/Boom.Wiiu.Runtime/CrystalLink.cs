using System.Buffers.Binary;
using System.Globalization;

namespace Boom.Wiiu;

public static class CrystalLink
{
    private const int WORD = sizeof(uint), NODE_BYTES = sizeof(ushort);
    private const string OPTION = "--crystal-progress", LIBRARY = "nn_uds";
    private const int FIRST = 0, FINAL = 3, NEXT = 1, PACKET_BYTES = 8;
    private const uint SUCCESS = 0, UNAVAILABLE = 0x80000000, REPLY = 0xe7;
    private const ushort PEER = 2, LOCAL_NETWORK = 1;
    private const int POLL_MS = 8;
    private const uint EMPTY = 0;
    private static readonly int? PROGRESS = Parse(GameLaunch.Arguments);
    private static volatile bool _waiting;
    private const int BACK_TIMEOUT_MS = 2000;
    private static long _backAt;

    internal static bool CancelPressed()
    {
        if (!_waiting || !LiveLink.Back || Volatile.Read(ref _backAt) != EMPTY) return false;

        Volatile.Write(ref _backAt, Environment.TickCount64);
        return true;
    }

    private static bool _Cancelled()
    {
        var start = Volatile.Read(ref _backAt);
        return LiveLink.Aborted || start != EMPTY && Environment.TickCount64 - start >= BACK_TIMEOUT_MS;
    }

    public static void Append(ICollection<string> arguments, int? progress)
    {
        if (progress is not (>= FIRST and <= FINAL)) return;

        arguments.Add(OPTION);
        arguments.Add(progress.Value.ToString(CultureInfo.InvariantCulture));
    }

    public static int? Parse(string[] arguments)
    {
        int index = Array.IndexOf(arguments, OPTION);
        if (index < FIRST || index + NEXT >= arguments.Length) return null;

        return int.TryParse(arguments[index + NEXT], NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            && value is >= FIRST and <= FINAL ? value : null;
    }

    public static bool Reply(Span<byte> packet, int? progress)
    {
        if (packet.Length < PACKET_BYTES || progress is not (>= FIRST and <= FINAL)) return false;

        BinaryPrimitives.WriteUInt32LittleEndian(packet, REPLY);
        BinaryPrimitives.WriteInt32LittleEndian(packet[WORD..], progress.Value);
        return true;
    }

    [Export(LIBRARY, "Initialize__Q3_2nn3uds4CafeFPvUi")]
    private static void _Initialize(Cpu c)
    {
        Volatile.Write(ref _backAt, EMPTY);
        _waiting = LiveLink.Begin();
        c.r3 = _waiting || PROGRESS.HasValue ? SUCCESS : UNAVAILABLE;
    }

    [Export(LIBRARY, "CreateLocalCommunicationId__Q3_2nn3uds4CafeFUib")]
    private static void _LocalId(Cpu c) => c.r3 = LOCAL_NETWORK;

    [Export(LIBRARY, "CreateNetwork__Q3_2nn3uds4CafeFUcT1UiPCcT3")]
    [Export(LIBRARY, "CreateEndpoint__Q3_2nn3uds4CafeFPQ4_2nn3uds4Cafe18EndpointDescriptor")]
    [Export(LIBRARY, "Attach__Q3_2nn3uds4CafeFPQ4_2nn3uds4Cafe18EndpointDescriptorUsUcUi")]
    [Export(LIBRARY, "SendTo__Q3_2nn3uds4CafeFRCQ4_2nn3uds4Cafe18EndpointDescriptorPCvUiUsUcT5")]
    [Export(LIBRARY, "DestroyEndpoint__Q3_2nn3uds4CafeFPQ4_2nn3uds4Cafe18EndpointDescriptor")]
    private static void _Complete(Cpu c) => c.r3 = SUCCESS;

    [Export(LIBRARY, "Finalize__Q3_2nn3uds4CafeFv")]
    private static void _Close(Cpu c)
    {
        if (_waiting) LiveLink.End();
        _waiting = false;
        c.r3 = SUCCESS;
    }

    [Export(LIBRARY, "PollStateChange__Q3_2nn3uds4CafeFUc")]
    private static void _NoChange(Cpu c) => c.r3 = UNAVAILABLE;

    [Export(LIBRARY, "ReceiveFrom__Q3_2nn3uds4CafeFRCQ4_2nn3uds4Cafe18EndpointDescriptorPvPUiPUsUiUc")]
    private static void _Receive(Cpu c)
    {
        c.r3 = UNAVAILABLE;
        if (c.r7 < PACKET_BYTES || !M.IsMapped(c.r4, PACKET_BYTES)
            || !M.IsMapped(c.r5, WORD) || !M.IsMapped(c.r6, NODE_BYTES)) return;

        bool live = _waiting;
        if (live && _Cancelled()) return;

        int? progress = live ? LiveLink.Progress : PROGRESS;
        if (live && progress == null)
        {
            Threads.Sleep(TimeSpan.FromMilliseconds(POLL_MS));
            M.W32(c.r5, EMPTY);
            c.r3 = SUCCESS;
            return;
        }

        if (!Reply(M.Span(c.r4, PACKET_BYTES), progress)) return;

        M.W32(c.r5, PACKET_BYTES);
        M.W16(c.r6, PEER);
        c.r3 = SUCCESS;
        if (!live) return;

        _waiting = false;
        LiveLink.Accept();
    }
}

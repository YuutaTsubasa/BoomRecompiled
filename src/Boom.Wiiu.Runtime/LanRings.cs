using System.Buffers.Binary;
using System.Globalization;

namespace Boom.Wiiu;

internal sealed class LanRings
{
    private const int WORD = sizeof(uint);
    private const uint MISSING = uint.MaxValue;
    internal const uint LIMIT = 25000;
    private const string INVALID = "Invalid first-level LAN ring count.";
    private const string OBSERVED = "[rings-v1] tick={0} host={1} guest={2}";
    private const string APPLIED = "[rings-v1] tick={0} applied={1}";
    private const string UNAVAILABLE = "-";
    private (uint? Host, uint? Guest)? _previous;

    internal void Exchange(Stream stream, bool host, int tick, uint? local, Action<uint, uint>? apply, Action<string> log)
    {
        Span<byte> packet = stackalloc byte[WORD];
        BinaryPrimitives.WriteUInt32LittleEndian(packet, local ?? MISSING);
        stream.Write(packet);
        stream.ReadExactly(packet);
        var value = BinaryPrimitives.ReadUInt32LittleEndian(packet);
        uint? remote = value == MISSING ? null : value;
        var first = host ? local : remote;
        var second = host ? remote : local;
        if (first > LIMIT || second > LIMIT) throw new InvalidDataException(INVALID);

        if (_previous != (first, second))
        {
            _previous = (first, second);
            log(string.Format(CultureInfo.InvariantCulture, OBSERVED, tick, _Label(first), _Label(second)));
        }

        if (host || apply == null || first is not { } target || second is not { } current || target == current) return;

        apply(current, target);
        log(string.Format(CultureInfo.InvariantCulture, APPLIED, tick, target));
    }

    private static string _Label(uint? count) => count?.ToString(CultureInfo.InvariantCulture) ?? UNAVAILABLE;
}

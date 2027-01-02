using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Boom.Wiiu;

internal readonly record struct LanSample(long Draws, string Reads, string? Heroes, bool Coop = false);

internal readonly record struct LanFrame(int Number, LanSample Sample, RemotePad? Pad, bool Live = false)
{
    private const int FLAGS = sizeof(int), DRAW = FLAGS + sizeof(byte), READS = DRAW + sizeof(long);
    private const int HEROES = READS + SHA256.HashSizeInBytes, INPUT = HEROES + SHA256.HashSizeInBytes;
    internal const int SIZE = INPUT + RemotePad.BYTES;
    private const byte PLAY = 1, OBSERVED = 2, COOP = 4, LIVE = 8, NONE = 0;
    private const string BOTH = "both", NEITHER = "neither";
    private const string INVALID = "Invalid LAN frame or sequence.";

    internal static (RemotePad Host, RemotePad Guest) ExchangeLive(Stream stream, bool host, int number, RemotePad local)
    {
        const int offset = sizeof(int), size = offset + RemotePad.BYTES;
        Span<byte> packet = stackalloc byte[size];
        BinaryPrimitives.WriteInt32LittleEndian(packet, number);
        var input = packet[offset..];
        local.Encode(input);
        var own = RemotePad.Decode(input);
        stream.Write(packet);
        stream.ReadExactly(packet);
        if (BinaryPrimitives.ReadInt32LittleEndian(packet) != number) throw new InvalidDataException(INVALID);

        var peer = RemotePad.Decode(input);
        return host ? (own, peer) : (peer, own);
    }

    internal byte[] Encode()
    {
        var data = new byte[SIZE];
        BinaryPrimitives.WriteInt32LittleEndian(data, Number);
        data[FLAGS] = Pad.HasValue ? PLAY : NONE;
        if (Live) data[FLAGS] += LIVE;
        if (Sample.Coop) data[FLAGS] += COOP;
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(DRAW), Sample.Draws);
        Convert.FromHexString(Sample.Reads).CopyTo(data, READS);
        if (Sample.Heroes is { } heroes)
        {
            data[FLAGS] += OBSERVED;
            Convert.FromHexString(heroes).CopyTo(data, HEROES);
        }

        Pad?.Encode(data.AsSpan(INPUT));
        return data;
    }

    internal static LanFrame Decode(ReadOnlySpan<byte> data, int expected)
    {
        if (data.Length != SIZE || BinaryPrimitives.ReadInt32LittleEndian(data) != expected ||
            data[FLAGS] > PLAY + OBSERVED + COOP + LIVE ||
            BitHelper.HasAny(data[FLAGS], LIVE) && !BitHelper.HasAny(data[FLAGS], PLAY)) throw new InvalidDataException(INVALID);

        var draws = BinaryPrimitives.ReadInt64LittleEndian(data[DRAW..]);
        var reads = Convert.ToHexString(data[READS..HEROES]);
        var heroes = BitHelper.HasAny(data[FLAGS], OBSERVED) ? Convert.ToHexString(data[HEROES..INPUT]) : null;
        return new(expected, new(draws, reads, heroes, BitHelper.HasAny(data[FLAGS], COOP)),
            BitHelper.HasAny(data[FLAGS], PLAY) ? RemotePad.Decode(data[INPUT..]) : null, BitHelper.HasAny(data[FLAGS], LIVE));
    }

    internal static (RemotePad Host, RemotePad Guest)? Exchange(Stream stream, bool host, LanFrame local,
        Action<string>? log)
    {
        const string mismatch = "LAN routes ended on different frames.";
        const string mismatchLive = "LAN routes disagree on live input.";
        var outgoing = local.Encode();
        stream.Write(outgoing);
        var incoming = new byte[SIZE];
        stream.ReadExactly(incoming);
        var peer = Decode(incoming, local.Number);
        var own = Decode(outgoing, local.Number);
        if (own.Live != peer.Live) throw new InvalidDataException(mismatchLive);

        if (own.Pad.HasValue != peer.Pad.HasValue) throw new InvalidDataException(mismatch);

        return host ? _Compare(own, peer, outgoing, incoming, log) : _Compare(peer, own, incoming, outgoing, log);
    }

    private static (RemotePad Host, RemotePad Guest)? _Compare(LanFrame first, LanFrame second,
        byte[] hostBytes, byte[] guestBytes, Action<string>? log)
    {
        if (log != null) _Report(first, second, hostBytes, guestBytes, log);
        return first.Pad is { } p1 && second.Pad is { } p2 ? (p1, p2) : null;
    }

    private static void _Report(LanFrame first, LanFrame second, byte[] hostBytes, byte[] guestBytes, Action<string> log)
    {
        const string report = "[lan-v1] {0} reads={1} draws={2} heroes={3} coop={4} pair={5}";
        const string unknown = "unavailable", same = "match", different = "different", partial = "one-sided", stop = "stop";
        var pair = first.Pad.HasValue ? Convert.ToHexString(SHA256.HashData(
            [.. hostBytes.AsSpan(INPUT), .. guestBytes.AsSpan(INPUT)])) : stop;
        var a = first.Sample;
        var b = second.Sample;
        log(string.Format(System.Globalization.CultureInfo.InvariantCulture, report, first.Number,
            a.Reads == b.Reads ? same : different, a.Draws == b.Draws ? same : different,
            (a.Heroes, b.Heroes) switch
            {
                (null, null) => unknown,
                (null, _) or (_, null) => partial,
                _ => a.Heroes == b.Heroes ? same : different
            }, (a.Coop, b.Coop) switch
            {
                (true, true) => BOTH,
                (false, false) => NEITHER,
                _ => partial
            }, pair));
    }
}

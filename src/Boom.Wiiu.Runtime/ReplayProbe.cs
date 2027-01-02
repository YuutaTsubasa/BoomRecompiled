using System.Security.Cryptography;

namespace Boom.Wiiu;

internal sealed class ReplayProbe
{
    private const string OPTION = "--replay-probe", UNAVAILABLE = "-";
    private const string LINE = "[replay-v1] {0} {1} {2} {3} {4} {5} {6}";
    internal static readonly ReplayProbe? ACTIVE =
        LanSession.Requested || GameLaunch.Arguments.Contains(OPTION) && Display.STORY != null ? new() : null;

    private readonly Lock _gate = new();
    private readonly IncrementalHash _input = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly MemoryStream _header = new();
    private readonly BinaryWriter _writer;
    private int _reads;
    internal LanSample Sample { get; private set; }

    private ReplayProbe() => _writer = new(_header);

    internal void Read(bool extra, uint channel, int result, ReadOnlySpan<byte> status)
    {
        lock (_gate)
        {
            const int start = 0;
            _header.SetLength(start);
            _writer.Write(extra);
            _writer.Write(channel);
            _writer.Write(result);
            _writer.Write(status.Length);
            _input.AppendData(_header.GetBuffer(), start, (int)_header.Length);
            _input.AppendData(status);
            if (!LanSession.Requested) _reads++;
        }
    }

    internal void Swap(long frame, Cpu cpu, long draws)
    {
        const int stackSize = 128, empty = 0;
        lock (_gate)
        {
            var input = Convert.ToHexString(_input.GetHashAndReset());
            var heroes = Runtime.Coop?.ReplayHeroes();
            var digest = heroes == null ? null : _Words(heroes);
            var observed = heroes?.Any(word => word != uint.MaxValue) == true;
            Sample = new(draws, input, observed ? digest : null, Runtime.Coop?.Active == true);
            if (LanSession.Requested) return;

            var stack = M.IsMapped(cpu.r1, stackSize) ? _Digest(M.Span(cpu.r1, stackSize)) : UNAVAILABLE;
            Log.Write(string.Format(System.Globalization.CultureInfo.InvariantCulture, LINE,
                frame, _reads, input, _Cpu(cpu), stack, digest ?? UNAVAILABLE, draws));
            _reads = empty;
        }
    }

    private static string _Cpu(Cpu cpu)
    {
        const int first = 0, count = 32;
        return _Words([.. Enumerable.Range(first, count).Select(cpu.GetGpr), cpu.cr, cpu.lr, cpu.ctr]);
    }

    private static string _Words(uint[] words)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        Array.ForEach(words, writer.Write);
        return _Digest(bytes.ToArray());
    }

    private static string _Digest(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data));
}

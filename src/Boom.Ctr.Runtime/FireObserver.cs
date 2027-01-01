using System.Buffers.Binary;
using System.Security.Cryptography;
using Boom.Formats.Ctr;
using Boom.Launcher;

namespace Boom.Ctr;

internal sealed class FireObserver
{
    private const string USA = "261F6D82C1BF2C559D89264118D8D89375A23FB2FDC8BDCE887B791905EC4A8E";
    private const string LEVELS = "/Levels/", WORLD = LEVELS + "WorldMap/", BUNDLE = "/All_Combined.asan.cooked";
    private const string ZONE_A = "/ZoneA" + BUNDLE, ZONE_B = "/ZoneB" + BUNDLE;
    private const int EMPTY = 0, DATA_FIELD = 0x24, WORD = sizeof(uint);
    private const uint LIMIT = 0xC000000, PLAYER = 0x316694, UPDATE = 0x336200;
    private const uint ENTER = 0x2F72AC, AIR_MOVE = 0x2FA70C;
    private const uint HERO = 0xD8, CONTROL = 0xC0, MODE = 0x890, COMMANDS = 0x34, TOGGLE = 0x2800;
    private readonly FireActions _actions = new(HandheldEvents.Earn);
    private Dictionary<long, string> _bundles = [];
    private string? _stage;
    private uint _player;

    internal static FireObserver? Current { get; private set; }

    internal static void Configure(ulong id, byte[] code) =>
        Current = id == Guest.FIRE_ID && HandheldEvents.Enabled && Convert.ToHexString(SHA256.HashData(code)) == USA
            ? new FireObserver()
            : null;

    internal void Index(IReadOnlyList<RomFsFile> files, Stream stream)
    {
        var position = stream.Position;
        Span<byte> bytes = stackalloc byte[WORD];
        stream.Position = DATA_FIELD;
        stream.ReadExactly(bytes);
        stream.Position = position;
        var start = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        _bundles = files.Where(file => file.Size > EMPTY && file.Path.StartsWith(LEVELS, StringComparison.Ordinal)
            && (file.Path.EndsWith(ZONE_A, StringComparison.Ordinal) || file.Path.EndsWith(ZONE_B, StringComparison.Ordinal)
                || file.Path.StartsWith(WORLD, StringComparison.Ordinal) && file.Path.EndsWith(BUNDLE, StringComparison.Ordinal)))
            .ToDictionary(file => start + file.Offset, file => file.Path);
    }

    internal void Read(long offset, int read)
    {
        if (read <= EMPTY || !_bundles.TryGetValue(offset, out var path)) return;

        var stage = path.StartsWith(WORLD, StringComparison.Ordinal) ? null : path[..^ZONE_A.Length];
        if (stage == _stage && path.EndsWith(ZONE_B, StringComparison.Ordinal)) return;

        _stage = stage;
        _player = EMPTY;
        _actions.Reset();
    }

    private static bool _Valid(uint address, uint lastField)
    {
        if (address < Runtime.HEAP_BASE || address > LIMIT - lastField - WORD) return false;

        var region = M.Region(address);
        return address + lastField + WORD <= region.Start + region.Size;
    }

    internal void Observe(Cpu cpu, uint target)
    {
        if (_stage is null) return;

        if (cpu.R14 == UPDATE && target == PLAYER && _Valid(cpu.R0, MODE))
        {
            _player = cpu.R0;
            var input = M.R32(_player + CONTROL);
            bool toggle = _Valid(input, COMMANDS) && BitHelper.HasAny(M.R32(input + COMMANDS), TOGGLE);
            _actions.Update(M.R32(_player + HERO), M.R8(_player + MODE), toggle);
            return;
        }

        if (_player == EMPTY || cpu.R0 != _player || cpu.R14 is not (ENTER or AIR_MOVE)) return;

        _actions.Move(target);
    }
}

using System.Buffers.Binary;
using System.Security.Cryptography;
using Boom.Formats.Ctr;
using Boom.Launcher;

namespace Boom.Ctr;

internal sealed class CrystalObserver
{
    private const string USA = "3140D01286D0285B951359DFFBEEDF79F2AEEF3AFFBE85D6F0FF054D2A3EB240";
    private const string LEVELS = "/Levels/", BUNDLE = "/All_Combined.asan.cooked";
    private const string WORLD = LEVELS + "Islands/", SUB = LEVELS + "MiniSub/";
    private static readonly string[] STAGES = ["Coast/", "Ancient/", "Gollem/", "Shadow/", "Sky/", "Volcano/",
        "Airship/", "Raceways/"];
    private const int EMPTY = 0, DATA_FIELD = 0x24, WORD = sizeof(uint);
    private const uint MANAGER = 0x3A0A4C, SLOT = 0x108, PLAYER = 0x3FB4, TIME = 0x3FC0, RINGS = 0x3FC4;
    private const uint ENTITY = 8, HERO = 0x8C, LIMIT = 0xC000000;
    private const uint ENEMY_SETUP = 0x2EF1E8, ENEMY_EVENT = 0x2F03FC, DASH_DAMAGE = 4;
    private const uint ENTER = 0x2C166C, MOVE = 0x2C4994, DESTROY = 0x1E03C0;
    private const uint BOOMERANG_HIT = 0x2B32A0, BUTTON = 0x2C01F0, BOOMERANG_SWITCH = 0x2B33D0;
    private const uint SHIELD = 0x2EFE60, GRAPPLE = 0x2D8D74, RESULTS = 0x2F33F4;
    private const uint BOOMERANG = 0x2C346C, SEA_FOX = 0x2C3964;

    internal static CrystalObserver? Current { get; private set; }
    private readonly CrystalActions _actions = new(HandheldEvents.Earn, HandheldEvents.ClearedBeach);
    private readonly HashSet<uint> _enemies = [];
    private Dictionary<long, string> _bundles = [];
    private bool _playing;

    internal static void Configure(ulong id, byte[] code) =>
        Current = id == Guest.CRYSTAL_ID && HandheldEvents.Enabled && Convert.ToHexString(SHA256.HashData(code)) == USA
            ? new CrystalObserver()
            : null;

    internal void Index(IReadOnlyList<RomFsFile> files, Stream stream)
    {
        var position = stream.Position;
        Span<byte> bytes = stackalloc byte[WORD];
        stream.Position = DATA_FIELD;
        stream.ReadExactly(bytes);
        stream.Position = position;
        var start = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        _bundles = files.Where(file => file.Size > EMPTY && file.Path.EndsWith(BUNDLE, StringComparison.Ordinal)
            && (file.Path.StartsWith(WORLD, StringComparison.Ordinal) || file.Path.StartsWith(SUB, StringComparison.Ordinal)
                || STAGES.Any(stage => file.Path.StartsWith(LEVELS + stage, StringComparison.Ordinal))))
            .ToDictionary(file => start + file.Offset, file => file.Path);
    }

    internal void Read(long offset, int read)
    {
        if (read <= EMPTY || !_bundles.TryGetValue(offset, out var level)
            || level.StartsWith(SUB, StringComparison.Ordinal)) return;

        _playing = !level.StartsWith(WORLD, StringComparison.Ordinal);
        _enemies.Clear();
        _actions.Load(_playing ? level : null);
    }

    private static bool _Valid(uint address, uint lastField)
    {
        if (address < Runtime.HEAP_BASE || address > LIMIT - lastField - WORD) return false;

        var region = M.Region(address);
        return address + lastField + WORD <= region.Start + region.Size;
    }

    internal void Update()
    {
        if (!_playing) return;

        var manager = M.R32(MANAGER);
        if (!_Valid(manager, RINGS)) return;

        _actions.Update(BitConverter.UInt32BitsToSingle(M.R32(manager + TIME)), M.R32(manager + RINGS),
            (int)M.R32(manager + SLOT));
    }

    private void _Destroy(Cpu cpu)
    {
        if (!_Valid(cpu.R0, ENTITY)) return;

        var enemy = _enemies.Contains(M.R32(cpu.R0 + ENTITY));
        if (!enemy && (M.Region(cpu.R7).Size == EMPTY || M.R8(cpu.R7) != DASH_DAMAGE)) return;

        _actions.Destroy(enemy, cpu.OuterFrameExpects(BOOMERANG_HIT), cpu.OuterFrameExpects(ENEMY_EVENT));
    }

    private void _Player(Cpu cpu, uint target)
    {
        var manager = M.R32(MANAGER);
        if (!_Valid(manager, PLAYER) || !_Valid(cpu.R0, HERO)
            || M.R32(cpu.R0 + ENTITY) != M.R32(manager + PLAYER)) return;

        var hero = M.R32(cpu.R0 + HERO);
        if (cpu.R14 == ENTER) _actions.Enter(hero, target);
        else _actions.AirMove(hero, target);
    }

    internal void Observe(Cpu cpu, uint target)
    {
        if (!_playing) return;

        switch (cpu.R14)
        {
            case ENTER:
            case MOVE:
                _Player(cpu, target);
                break;
            case ENEMY_SETUP:
                if (_Valid(cpu.R0, ENTITY)) _enemies.Add(M.R32(cpu.R0 + ENTITY));
                break;
            case ENEMY_EVENT when !cpu.CallerExpects(ENEMY_EVENT):
                _actions.BeginEnemyEvent();
                break;
            case DESTROY:
                _Destroy(cpu);
                break;
            case BUTTON when cpu.OuterFrameExpects(BOOMERANG_SWITCH):
                _actions.Button();
                break;
            case SHIELD when cpu.OuterFrameExpects(GRAPPLE):
                _actions.Shield();
                break;
            default:
                if (target == RESULTS)
                {
                    _actions.Finish();
                    _playing = false;
                }
                else if (target == BOOMERANG) _actions.Ability();
                else if (target == SEA_FOX) _actions.SeaFox();
                break;
        }
    }
}

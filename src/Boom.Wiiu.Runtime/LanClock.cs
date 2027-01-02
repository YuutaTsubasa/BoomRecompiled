using System.Globalization;
using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class LanClock(bool fixedStep = false, Action<string>? trace = null, bool syncPause = false, bool diagnostics = true)
{
    internal readonly record struct Step(uint Address) : IDisposable
    {
        public void Dispose()
        {
            if (!M.IsMapped(Address, WORD) || M.R32(Address) != FIXED_BITS) return;

            M.W32(Address, NONE);
        }
    }

    internal const uint ADVANCE_UI = 0x02405014, UPDATE_UI = 0x02719380, ADVANCE_RETURN = UPDATE_UI + 0x44;
    private const uint ADVANCE_SIZE = 0x1E4, UPDATE_SIZE = 0x50;
    private const string ADVANCE_NAME = "Advance__12CFlashPlayerFf", UPDATE_NAME = "Update__15CFlashUIElementFf";
    private const uint FRAME_SIZE = 0x278;
    private const string UPDATE_TIMER = "UpdateOnFrameStart__6CTimerFv";
    private const uint FRAME_START = 0x02C959FC, FIXED = 0x204;
    internal const float HZ = 30f;
    private const float SECONDS = 1f;
    private const uint TIMER = 0x02C95D4C, SYSTEM = 0x02C77F68, GAME = 0x030CEB78, PRE_UPDATE = 0x028BEF7C;
    private const uint WORLD = 0x02BC8584, MAGNET = 0x0349C324, MAGNET_THUNK = 0x0349C8D8;
    private const uint HERO = 0x032135C8, BEFORE_PHYSICS = 0x0320B1B0;
    private const uint NONE = 0, UI_TIME = 8, DELTA = 0x50, REAL = 0x54, ENABLED = 0x60, PAUSED = 0x228;
    private const uint UNIT = 0x101E4980, WORD = sizeof(uint), TIMER_BYTES = PAUSED + sizeof(byte);
    private const string SONIC = "[sonic-v1] {0} {1} {2}";
    private const string TAILS = "[tails-v1] {0} {1} {2}";
    private const string START = "system", BEFORE = "pre", UPDATE = "state", STEP = "world";
    private const string LINE = "[clock-v1] {0} {1} {2} {3} {4} {5} {6} {7} {8} {9}";
    private const string PHYSICS = "w{0}={1:R}", ATTRACTION = "m={0:R}", STATE = "s={0:R}";
    private const string MISSING = "-", SEPARATOR = ",";
    private static readonly uint FIXED_BITS = BitConverter.SingleToUInt32Bits(SECONDS / HZ);
    private static readonly CultureInfo CULTURE = CultureInfo.InvariantCulture;
    private static readonly (uint Address, string Name)[] REQUIRED =
    [
        (TIMER, "GetFrameTime__6CTimerCFQ2_6ITimer6ETimer"),
        (SYSTEM, "Update__7CSystemFiT1"),
        (GAME, "Update__5CGameFbUi"),
        (PRE_UPDATE, "PreUpdate__10CCryActionFbUi"),
        (WORLD, "TimeStep__14CPhysicalWorldFfi"),
        (MAGNET, "Update__25BRBMagneticObject_ManagerFf"),
        (MAGNET_THUNK, "__ghs_thunk__0xfffffffc__Update__25BRBMagneticObject_ManagerFf"),
        (HERO, "StateUpdate__15CBrbAICompanionFf"),
        (BEFORE_PHYSICS, "OnPrePhysicsUpdate__15CBrbAICompanionFv")
    ];

    private readonly Lock _gate = new();
    private readonly List<string> _steps = [];
    private readonly List<(string Format, string Phase, string Pose)> _poses = [];
    private uint _timer;
    private bool _active;
    private bool? _pausedAtStart;
    private int _system, _game, _pre, _heroPhysics, _advancing;

    internal int Advancing
    {
        get
        {
            lock (_gate) return _advancing;
        }
    }

    private void _World(uint flags, double delta)
    {
        if (diagnostics) _steps.Add(string.Format(CULTURE, PHYSICS, flags, delta));
        if (!double.IsFinite(delta) || delta <= NONE) return;

        _advancing++;
    }

    internal static bool SupportsPause(IReadOnlyList<RplSymbol> symbols) =>
        symbols.Any(s => s.Name == ADVANCE_NAME && s.Value == ADVANCE_UI && s.Size == ADVANCE_SIZE) &&
        symbols.Any(s => s.Name == UPDATE_NAME && s.Value == UPDATE_UI && s.Size == UPDATE_SIZE);

    internal double MenuDelta(uint caller, double delta) =>
        syncPause && fixedStep && caller == ADVANCE_RETURN && delta > NONE && double.IsFinite(delta) && Paused == true
            ? SECONDS / HZ : delta;

    internal static bool Supported(IReadOnlyList<RplSymbol> symbols) =>
        symbols.Any(s => s.Value == FRAME_START && s.Size == FRAME_SIZE && s.Name == UPDATE_TIMER) &&
        REQUIRED.All(entry => symbols.Any(s => s.Value == entry.Address && s.Name == entry.Name));

    internal bool? Paused
    {
        get
        {
            lock (_gate)
            {
                return _pausedAtStart;
            }
        }
    }

    private void _SystemStart()
    {
        _system++;
        var timer = Volatile.Read(ref _timer);
        _pausedAtStart = timer != NONE && M.IsMapped(timer, TIMER_BYTES) && M.R8(timer + ENABLED) != NONE
            ? M.R8(timer + PAUSED) != NONE : null;
    }

    internal Step? Begin(uint target)
    {
        if (!fixedStep || target != SYSTEM) return null;

        lock (_gate)
        {
            var timer = Volatile.Read(ref _timer);
            if (!_active || timer == NONE || !M.IsMapped(timer, TIMER_BYTES)) return null;

            var address = timer + FIXED;
            if (M.R32(address) != NONE) return null;

            M.W32(address, FIXED_BITS);
            return new(address);
        }
    }

    internal void Observe(uint target, uint instance, uint flags, double delta)
    {
        if (target == TIMER)
        {
            if (instance != Volatile.Read(ref _timer) && instance >= Runtime.DEFAULT_HEAP_START &&
                instance <= Runtime.DEFAULT_HEAP_END - TIMER_BYTES && M.IsMapped(instance, TIMER_BYTES))
                Volatile.Write(ref _timer, instance);
            return;
        }

        if (target is not (SYSTEM or GAME or PRE_UPDATE or WORLD or MAGNET or MAGNET_THUNK or HERO or BEFORE_PHYSICS))
            return;

        lock (_gate)
        {
            if (!_active) return;

            if (!diagnostics && target is not (SYSTEM or WORLD)) return;

            if (trace != null) _Trace(target, instance);
            switch (target)
            {
                case SYSTEM: _SystemStart(); break;
                case GAME: _game++; break;
                case PRE_UPDATE: _pre++; break;
                case WORLD: _World(flags, delta); break;
                case MAGNET or MAGNET_THUNK: _steps.Add(string.Format(CULTURE, ATTRACTION, delta)); break;
                case HERO when _Matches(instance, StoryCoop.ROSTER): _steps.Add(string.Format(CULTURE, STATE, delta)); break;
                case BEFORE_PHYSICS when _Matches(instance, StoryCoop.ROSTER): _heroPhysics++; break;
            }
        }
    }

    private void _Trace(uint target, uint actor)
    {
        if (target is SYSTEM or WORLD)
        {
            var phase = target == SYSTEM ? START : STEP;
            _poses.Add((SONIC, phase, LanPickups.Companion(StoryCoop.ROSTER)));
            _poses.Add((TAILS, phase, LanPickups.Companion(StoryCoop.TAILS)));
            return;
        }

        if (target is not (HERO or BEFORE_PHYSICS)) return;

        var action = target == HERO ? UPDATE : BEFORE;
        if (_Matches(actor, StoryCoop.ROSTER))
            _poses.Add((SONIC, action, LanPickups.Companion(StoryCoop.ROSTER)));
        else if (_Matches(actor, StoryCoop.TAILS))
            _poses.Add((TAILS, action, LanPickups.Companion(StoryCoop.TAILS)));
    }

    private static bool _Matches(uint actor, uint slot) =>
        actor != NONE && M.IsMapped(slot, WORD) && actor == M.R32(slot);

    internal string? Sample(int tick)
    {
        lock (_gate)
        {
            var timer = Volatile.Read(ref _timer);
            var ready = tick > NONE && timer != NONE && M.IsMapped(timer, TIMER_BYTES) && M.IsMapped(UNIT, WORD);
            var line = diagnostics && ready && _active ? _Format(tick, timer) : null;
            _active = ready;
            if (!ready) _pausedAtStart = null;
            if (line != null && trace != null)
                _poses.ForEach(sample => trace(string.Format(CULTURE, sample.Format, tick, sample.Phase, sample.Pose)));

            _poses.Clear();
            _steps.Clear();
            _system = _game = _pre = _heroPhysics = _advancing = (int)NONE;
            return line;
        }
    }

    private string _Format(int tick, uint timer)
    {
        var scale = M.RF32(UNIT);
        var running = M.R8(timer + ENABLED) != NONE && M.R8(timer + PAUSED) == NONE;
        var gameDelta = running ? M.RF32(timer + DELTA) : NONE;
        return string.Format(CULTURE, LINE, tick, (long)M.R64(timer) * scale, (long)M.R64(timer + UI_TIME) * scale,
            gameDelta, M.RF32(timer + REAL), _system, _game, _pre, _heroPhysics,
            _steps.Count == NONE ? MISSING : string.Join(SEPARATOR, _steps));
    }
}

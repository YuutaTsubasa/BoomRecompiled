using System.Numerics;
using Boom.Formats.Wiiu;
using Boom.Launcher;

namespace Boom.Wiiu;

internal static class PhotoCamera
{
    private readonly record struct Basis(Vector3 Right, Vector3 Forward, Vector3 Up, Vector3 Position)
    {
        private static bool _Unit(Vector3 v) => Math.Abs(v.LengthSquared() - UNIT) < EPSILON;
        internal bool Valid => _Unit(Right) && _Unit(Forward) && _Unit(Up) && float.IsFinite(Position.LengthSquared());

        internal static Basis Read(uint address)
        {
            Vector3 Column(uint offset) => new((float)M.RF32(address + offset), (float)M.RF32(address + ROW + offset),
                (float)M.RF32(address + LAST + offset));
            return new(Column(NONE), Column(WORD), Column(WORD + WORD), Column(OFFSET));
        }

        internal void Apply(uint address, CameraPose pose)
        {
            void Column(uint offset, Vector3 value)
            {
                M.WF32(address + offset, value.X);
                M.WF32(address + ROW + offset, value.Y);
                M.WF32(address + LAST + offset, value.Z);
            }

            var yaw = Quaternion.CreateFromAxisAngle(Up, float.DegreesToRadians(-pose.Yaw));
            var pitch = Quaternion.CreateFromAxisAngle(Right, float.DegreesToRadians(pose.Pitch));
            var rotation = yaw * pitch;
            Column(NONE, Vector3.Transform(Right, rotation));
            Column(WORD, Vector3.Transform(Forward, rotation));
            Column(WORD + WORD, Vector3.Transform(Up, rotation));
            Column(OFFSET, Position + (Right * pose.X + Forward * pose.Y + Up * pose.Z) * CameraPose.DISTANCE);
        }
    }

    private const string PROXY_NAME = "Render__12CRenderProxyFRC11SRendParams";
    private const string THUNK_NAME = "__ghs_thunk__0xfffffffc__" + PROXY_NAME;
    private const uint PROXY = 0x02173A40, THUNK = 0x02173DD0, ENTITY = 44;
    private const float LENS_MIN = .35f, LENS_MAX = 2.2f;
    private const string RENDER_NAME = "Render__7CSystemFi", TIME_NAME = "GetFrameTime__6CTimerCFQ2_6ITimer6ETimer";
    private const string PAUSE_NAME = "PauseTimer__6CTimerFQ2_6ITimer6ETimerb", UPDATE_NAME = "PreUpdate__10CCryActionFbUi";
    private const string FRUSTUM_NAME = "UpdateFrustum__7CCameraFv", VIEW_NAME = "GetViewCamera__7CSystemFi";
    private const uint RENDER = 0x02C8FC0C, TIMER = 0x02C95D4C, PAUSE = 0x02C96038, UPDATE = 0x028BEF7C, FRUSTUM = 0x02186F20;
    private const uint SYSTEM_VIEW = 584, TIMER_FLAG = 552, FOV = 48, WORD = 4, ROW = 16, LAST = 32, OFFSET = 12;
    private const uint FLAG_BYTES = sizeof(byte), PRIMARY = 0, GAME_CLOCK = 0, STOP = 1, RUN = 0, NONE = 0;
    private const int VIEW_SIZE = 560, GETTER_SIZE = 16, RENDER_SIZE = 1060, TIMER_SIZE = 188;
    private const int INITIAL = 0, FLIGHT_RENDERS = 1, SETTLE = 3;
    private const float MIN_FOV = .1f, MAX_FOV = 3, UNIT = 1, EPSILON = .025f;
    private static bool _supported;
    private static volatile uint _timer;
    private static volatile bool _ready, _enabled;
    private static volatile int _renders, _requiredRenders;
    private static uint _held;
    private static CameraPose _pose;
    private static Basis? _origin;

    internal static bool Available => _supported && _ready && _ValidTimer(_timer) && Runtime.Coop is { SoloScene: true };
    internal static bool Settled => !_enabled || _renders >= _requiredRenders;

    internal static void Configure(IReadOnlyList<RplSymbol> symbols)
    {
        bool Matches(string name, uint address) => Guest.HasFunction(address) &&
            symbols.Any(s => s.Name == name && s.Value == address);
        _supported = Matches(RENDER_NAME, RENDER) && Matches(TIME_NAME, TIMER) && Matches(PAUSE_NAME, PAUSE) &&
            Matches(PROXY_NAME, PROXY) && Matches(THUNK_NAME, THUNK) &&
            Matches(UPDATE_NAME, UPDATE) && Matches(FRUSTUM_NAME, FRUSTUM) &&
            symbols.Any(s => s.Name == VIEW_NAME && s.Size == GETTER_SIZE) &&
            symbols.Any(s => s.Value == RENDER && s.Size == RENDER_SIZE) &&
            symbols.Any(s => s.Value == PAUSE && s.Size == TIMER_SIZE);
        _ready = _enabled = false;
        _held = _timer = NONE;
        _origin = null;
        _pose = default;
    }

    private static bool _ValidTimer(uint timer) => timer >= Runtime.DEFAULT_HEAP_START &&
        timer < Runtime.DEFAULT_HEAP_END - TIMER_FLAG && M.IsMapped(timer + TIMER_FLAG, FLAG_BYTES);

    internal static void Finish()
    {
        if (!_enabled) return;

        _enabled = false;
        _pose = default;
        _origin = null;
    }

    internal static bool Move(CameraMove move, CameraDelta delta = default)
    {
        if (!Available || (_held == NONE && M.R8(_timer + TIMER_FLAG) != RUN)) return false;

        _pose = _pose.Apply(move, delta);
        _requiredRenders = move == CameraMove.Fly ? FLIGHT_RENDERS : SETTLE;
        _renders = INITIAL;
        _enabled = true;
        return true;
    }

    internal static bool Intercept(Cpu cpu, uint target, int index)
    {
        if (!_supported) return false;

        switch (target)
        {
            case PROXY or THUNK when _enabled && _pose.Hidden != HiddenHero.None && _held != NONE:
                return _Hidden(cpu.r3, target);
            case TIMER:
                if (_timer != cpu.r3 && _ValidTimer(cpu.r3)) _timer = cpu.r3;
                break;
            case UPDATE:
                if (_enabled || _held != NONE) _SyncTimer(cpu);
                break;
            case RENDER when cpu.r4 == PRIMARY:
                return _Render(cpu, index);
        }

        return false;
    }

    private static bool _Hidden(uint proxy, uint target)
    {
        if (proxy == NONE || proxy > uint.MaxValue - ENTITY) return false;

        var address = proxy + (target == THUNK ? ENTITY - WORD : ENTITY);
        if (!M.IsMapped(address, WORD)) return false;

        var entity = M.R32(address);
        return entity != NONE && StoryCoop.HiddenInPhoto(entity, _pose.Hidden);
    }

    private static Cpu _Context(Cpu cpu) => new() { r1 = cpu.r1, r2 = cpu.r2, r13 = cpu.r13, Thread = cpu.Thread };

    private static void _SyncTimer(Cpu cpu)
    {
        var timer = _timer;
        if (_enabled && _held == NONE && _ValidTimer(timer) && M.R8(timer + TIMER_FLAG) == RUN)
        {
            Guest.Call(_Context(cpu), PAUSE, timer, GAME_CLOCK, STOP);
            if (M.R8(timer + TIMER_FLAG) == STOP) _held = timer;
            return;
        }

        if (_enabled || _held == NONE) return;

        var held = _held;
        _held = NONE;
        if (!_ValidTimer(held) || timer != held || M.R8(held + TIMER_FLAG) != STOP) return;

        Guest.Call(_Context(cpu), PAUSE, held, GAME_CLOCK, RUN);
    }

    private static bool _Render(Cpu cpu, int index)
    {
        var address = cpu.r3 + SYSTEM_VIEW;
        _ready = M.IsMapped(address, VIEW_SIZE) && M.RF32(address + FOV) is > MIN_FOV and < MAX_FOV;
        if (!_enabled || !_ready || _held == NONE || !Available) return false;

        var basis = _origin ??= Basis.Read(address);
        if (!basis.Valid) return false;

        var saved = M.Span(address, VIEW_SIZE).ToArray();
        try
        {
            basis.Apply(address, _pose);
            if (_pose.Lens != INITIAL)
            {
                var offset = float.DegreesToRadians(_pose.Lens * CameraPose.DEGREES);
                M.WF32(address + FOV, Math.Clamp((float)M.RF32(address + FOV) + offset, LENS_MIN, LENS_MAX));
            }

            Guest.Call(_Context(cpu), FRUSTUM, address);
            Guest.InvokeCompiled(cpu, index);
            _renders++;
        }
        finally { saved.CopyTo(M.Span(address, VIEW_SIZE)); }

        return true;
    }
}

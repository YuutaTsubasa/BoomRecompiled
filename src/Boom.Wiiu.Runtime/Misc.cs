using static BitHelper;
namespace Boom.Wiiu;

internal static class Misc
{
    private const string VPAD_LOG = "[vpad] read #{0} chan {1} count {2} buttons 0x{3:X} (lr 0x{4:X8})";
    private const string CONFIG_LOG = "[uc] {0} ({1} bytes) = {2}";

    private const int SUCCESS = 0, IN_FOREGROUND = 0, NOT_SHUTTING_DOWN = 0, NO_SAMPLES = 0;
    private const int STATUS_SIZE = 0xAC, FIRST_READ = 1, HELD = 0x00, TRIGGERED = 0x04, RELEASED = 0x08;
    private const int LEFT_Y = 0x10, LEFT_X = 0x0C, RIGHT_Y = 0x18, RIGHT_X = 0x14;
    private const int TOUCH_X = 0x52, TOUCH_Y = 0x54, AVAILABLE = 1, PRESSED = 0x56;
    private const int DEVICE_STATUS = 0xC0, HEADPHONES = 0xA0, SAMPLE_COUNT = 1, TOUCH_BYTES = 8;
    private const int WORD_BYTES = 4, HANDLE = 1, SETTING_BYTES = 0x54;
    private const int KEY_LENGTH = 64, SETTING_SIZE = 0x4C, SETTING_DATA = 0x50;
    private const int US_REGION = 49, SETUP_DONE = 2, UNSET = 0, SHORT_BYTES = 2, BYTE_SIZE = 1;
    private const int SETTING_ERROR = 0x48, LOG_LIMIT = 30, PRODUCT_SIZE = 0x46, USA = 2;
    private const int PRODUCT_AREA = 0x00, GAME_REGION = 0x08, VIDEO_FORMAT = 0x10, LOCAL_SLOT = 1;
    private const char PATH_SEPARATOR = '/';
    private const string SAVE_ROOT = "/vol/save/", LANGUAGE = "cafe.language", REGION = "cafe.cntry_reg";
    private const string INITIAL_LAUNCH = "cafe.initial_launch", NTSC = "NTSC", COUNTRY_CODE = "US";

    [Export("proc_ui", "ProcUIInitEx")]
    [Export("proc_ui", "ProcUIRegisterCallback")]
    [Export("proc_ui", "ProcUIDrawDoneRelease")]
    public static void ProcUiNothing(Cpu c) => c.r3 = SUCCESS;

    [Export("proc_ui", "ProcUIProcessMessages")]
    public static void ProcUiProcessMessages(Cpu c) => c.r3 = IN_FOREGROUND;

    private const int DUAL_CORE = 2;
    private static readonly bool PACE_SUBCORE = OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid()
        && Environment.ProcessorCount <= DUAL_CORE;
    [ThreadStatic] private static SubcorePolls _polls;

    [Export("proc_ui", "ProcUISubProcessMessages")]
    public static void ProcUiSubProcessMessages(Cpu c)
    {
        if (PACE_SUBCORE) _polls.Observe(c.r3 != 0, System.Diagnostics.Stopwatch.GetTimestamp, Thread.Sleep);
        c.r3 = IN_FOREGROUND;
    }

    [Export("proc_ui", "ProcUIInShutdown")]
    public static void ProcUiInShutdown(Cpu c) => c.r3 = NOT_SHUTTING_DOWN;

    public static volatile uint HostButtons, ScriptButtons;
    public static volatile int Touch;
    private static VpadTouch _touchState;
    private static readonly Kpad EXTRA_PADS = new();
    internal static readonly MouseInput MOUSE = new();
    private static uint GamePadButtons => Combine(HostButtons, ScriptButtons);
    private static uint _previous;
    private static float _lx, _ly, _rx, _ry;
    private static int _reads;

    public static void SetSticks(float lx, float ly, float rx, float ry)
    {
        _lx = lx; _ly = ly; _rx = rx; _ry = ry;
    }

    [Export("vpad", "VPADRead")]
    public static void VpadRead(Cpu c)
    {

        var status = c.r4;
        if (c.r5 == 0 || status == 0)
        {
            ReplayProbe.ACTIVE?.Read(false, c.r3, NO_SAMPLES, []);
            c.r3 = NO_SAMPLES;
            return;
        }

        M.Span(status, STATUS_SIZE).Clear();
        Runtime.Occlusion?.OnInput();
        Runtime.Split?.OnInput();
        Runtime.Coop?.OnInput();
        const int firstPlayer = 0;
        var (rx, ry) = (_rx, _ry);
        const uint back = 0x4000;
        var hold = CrystalLink.CancelPressed() ? back : GamePadButtons;
        if (MOUSE.Active)
            hold = Combine(hold, MOUSE.Sample(firstPlayer, System.Diagnostics.Stopwatch.GetTimestamp(), ref rx, ref ry));
        if (Interlocked.Increment(ref _reads) == FIRST_READ || (hold != 0 && hold != _previous)) Log.Write(string.Format(VPAD_LOG, _reads, c.r3, c.r5, hold, c.lr));
        M.W32(status + HELD, hold);
        M.W32(status + TRIGGERED, Without(hold, _previous));
        M.W32(status + RELEASED, Without(_previous, hold));
        _previous = hold;
        M.WF32(status + LEFT_X, _lx); M.WF32(status + LEFT_Y, _ly);
        M.WF32(status + RIGHT_X, rx); M.WF32(status + RIGHT_Y, ry);

        var touch = _touchState.Read(Touch);
        M.W16(status + TOUCH_X, touch.X);
        M.W16(status + TOUCH_Y, touch.Y);
        if (touch.Pressed) M.W16(status + PRESSED, AVAILABLE);

        M.W8(status + HEADPHONES, DEVICE_STATUS);
        ReplayProbe.ACTIVE?.Read(false, c.r3, SAMPLE_COUNT, M.Span(status, STATUS_SIZE));
        if (c.r6 != 0) M.W32(c.r6, SUCCESS);
        c.r3 = SAMPLE_COUNT;
    }

    [Export("vpad", "VPADGetTPCalibratedPoint")]
    public static void VpadCalibrate(Cpu c)
    {

        M.Span(c.r5, TOUCH_BYTES).CopyTo(M.Span(c.r4, TOUCH_BYTES));
    }

    [Export("vpad", "VPADShutdown")]
    [Export("vpad", "VPADControlMotor")]
    [Export("vpad", "VPADStopMotor")]
    [Export("vpad", "VPADSetAccParam")]
    [Export("vpad", "VPADSetBtnRepeat")]
    [Export("vpad", "VPADEnableGyroDirRevise")]
    [Export("vpad", "VPADSetGyroAngle")]
    [Export("padscore", "KPADInit")]
    [Export("padscore", "KPADShutdown")]
    [Export("padscore", "KPADReset")]
    [Export("padscore", "KPADSetPosParam")]
    [Export("padscore", "KPADSetHoriParam")]
    [Export("padscore", "KPADSetDistParam")]
    [Export("padscore", "KPADSetAccParam")]
    [Export("padscore", "KPADSetBtnRepeat")]
    [Export("padscore", "WPADEnableURCC")]
    [Export("padscore", "WPADControlMotor")]
    public static void InputNothing(Cpu c) => c.r3 = SUCCESS;

    public static void SetExtraPad(int channel, bool connected, uint buttons, float lx, float ly, float rx, float ry) =>
        EXTRA_PADS.Set(channel, connected, buttons, lx, ly, rx, ry);

    [Export("padscore", "KPADReadEx")]
    public static void KpadReadEx(Cpu c)
    {
        var valid = c.r5 != 0 && c.r4 != 0 && M.IsMapped(c.r4, Kpad.STATUS_SIZE);
        var result = EXTRA_PADS.Read(c.r3, valid ? M.Span(c.r4, Kpad.STATUS_SIZE) : Span<byte>.Empty, MOUSE);
        ReplayProbe.ACTIVE?.Read(true, c.r3, result, result == SUCCESS ? M.Span(c.r4, Kpad.STATUS_SIZE) : []);
        if (c.r6 != 0) M.W32(c.r6, unchecked((uint)result));
        c.r3 = result == SUCCESS ? (uint)SAMPLE_COUNT : NO_SAMPLES;
    }

    [Export("nn_save", "SAVEInit")]
    [Export("nn_save", "SAVEShutdown")]
    [Export("nn_save", "SAVEInitSaveDir")]
    [Export("nn_save", "SAVEFlushQuota")]
    [Export("nn_save", "SAVERollbackQuota")]
    public static void SaveNothing(Cpu c) => c.r3 = SUCCESS;

    private static uint _SavePath(uint pathAddress)
    {
        var path = SAVE_ROOT + M.ReadCString(pathAddress).TrimStart(PATH_SEPARATOR);
        var buf = SystemHeap.Alloc((uint)path.Length + 1, WORD_BYTES);
        M.WriteCString(buf, path);
        return buf;
    }

    [Export("nn_save", "SAVEOpenFile")]
    public static void SaveOpenFile(Cpu c)
    {

        c.r5 = _SavePath(c.r6);
        c.r6 = c.r7;
        c.r7 = c.r8;
        c.r8 = c.r9;
        Fs.FsOpenFile(c);
    }

    [Export("nn_save", "SAVEOpenDir")]
    public static void SaveOpenDir(Cpu c)
    {

        c.r5 = _SavePath(c.r6);
        c.r6 = c.r7;
        c.r7 = c.r8;
        Fs.FsOpenDir(c);
    }

    [Export("nn_save", "SAVERemove")]
    public static void SaveRemove(Cpu c)
    {
        c.r5 = _SavePath(c.r6);
        c.r6 = c.r7;
        Fs.FsRemove(c);
    }

    [Export("coreinit", "UCOpen")]
    [Export("coreinit", "MCP_Open")]
    public static void SysOpen(Cpu c) => c.r3 = HANDLE;

    [Export("coreinit", "UCClose")]
    [Export("coreinit", "MCP_Close")]
    [Export("coreinit", "UCWriteSysConfig")]
    [Export("coreinit", "UCDeleteSysConfig")]
    public static void SysOk(Cpu c) => c.r3 = SUCCESS;

    [Export("coreinit", "UCReadSysConfig")]
    public static void UcReadSysConfig(Cpu c)
    {
        Enumerable.Range(0, (int)c.r4).ToList().ForEach(index =>
        {
            var e = c.r5 + (uint)index * SETTING_BYTES;
            var name = M.ReadCString(e, KEY_LENGTH);
            var size = M.R32(e + SETTING_SIZE);
            var data = M.R32(e + SETTING_DATA);
            uint value = name switch
            {
                LANGUAGE => (uint)LyricLanguages.FromArguments(GameLaunch.Arguments),
                REGION => US_REGION,
                INITIAL_LAUNCH => SETUP_DONE,
                _ => UNSET,
            };
            if (data != 0)
            {
                M.Span(data, (int)size).Clear();
                if (size == WORD_BYTES) M.W32(data, value);
                else if (size == SHORT_BYTES) M.W16(data, (ushort)value);
                else if (size == BYTE_SIZE) M.W8(data, (byte)value);
            }

            M.W32(e + SETTING_ERROR, SUCCESS);
            if (_ucLogs++ < LOG_LIMIT) Log.Write(string.Format(CONFIG_LOG, name, size, value));
        });

        c.r3 = SUCCESS;
    }

    private static int _ucLogs;

    [Export("coreinit", "MCP_GetSysProdSettings")]
    public static void McpGetSysProdSettings(Cpu c)
    {
        M.Span(c.r4, PRODUCT_SIZE).Clear();
        M.W32(c.r4 + PRODUCT_AREA, USA);
        M.W32(c.r4 + GAME_REGION, USA);
        M.WriteCString(c.r4 + VIDEO_FORMAT, NTSC);
        c.r3 = SUCCESS;
    }

    [Export("nn_act", "Initialize__Q2_2nn3actFv")]
    [Export("nn_act", "Finalize__Q2_2nn3actFv")]
    [Export("nn_act", "IsNetworkAccount__Q2_2nn3actFv")]
    public static void ActOk(Cpu c) => c.r3 = SUCCESS;

    [Export("nn_act", "GetSlotNo__Q2_2nn3actFv")]
    public static void ActSlotNo(Cpu c) => c.r3 = LOCAL_SLOT;

    [Export("nn_act", "GetCountry__Q2_2nn3actFPc")]
    public static void ActCountry(Cpu c)
    {
        if (c.r3 != 0) M.WriteCString(c.r3, COUNTRY_CODE);
        c.r3 = SUCCESS;
    }

    [Export("nn_act", "GetParentalControlSlotNoEx__Q2_2nn3actFPUcUc")]
    public static void ActParentalSlot(Cpu c)
    {
        if (c.r3 != 0) M.W8(c.r3, AVAILABLE);
        c.r3 = SUCCESS;
    }
}

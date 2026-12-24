using static BitHelper;
using Boom.Ctr.Gpu;
using Boom.Formats.Ctr;

namespace Boom.Ctr;

public static class Hle
{
    private const string SAVE_DIRECTORY = "save";
    private const string IMAGE_OPTION = "--cci";
    private const string APT_USER = "APT:U";
    private const string APT_APPLET = "APT:A";
    private const string APT_SYSTEM = "APT:S";
    private const string GPU = "gsp::Gpu";
    private const string HID_USER = "hid:USER";
    private const string HID_SUPERVISOR = "hid:SPVR";
    private const string CFG_USER = "cfg:u";
    private const string CFG_SYSTEM = "cfg:s";
    private const string CFG_INTERNAL = "cfg:i";
    private const string PTM_USER = "ptm:u";
    private const string PTM_SYSTEM = "ptm:sysm";
    private const string SOUND = "dsp::DSP";
    private const string FILES = "fs:USER";
    private const string STREET_PASS = "cecd:u";
    private const string CONVERTER = "y2r:u";
    public static string? CciPath;
    public static string SaveDir = SAVE_DIRECTORY;

    public static void RegisterAll()
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, IMAGE_OPTION);
        if (i >= 0) CciPath = args[i + 1];

        Array.ForEach(new[] { APT_USER, APT_APPLET, APT_SYSTEM }, n => Services.Register(n, () => Apt.INSTANCE));
        Services.Register(GPU, () => Gsp.INSTANCE);
        Array.ForEach(new[] { HID_USER, HID_SUPERVISOR }, n => Services.Register(n, () => Hid.INSTANCE));
        Array.ForEach(new[] { CFG_USER, CFG_SYSTEM, CFG_INTERNAL }, n => Services.Register(n, () => new Cfg(n)));
        Array.ForEach(new[] { PTM_USER, PTM_SYSTEM }, n => Services.Register(n, () => new Ptm(n)));
        Services.Register(SOUND, () => new Dsp());
        Services.Register(FILES, () => Fs.INSTANCE);
        Services.Register(STREET_PASS, () => new Cecd());
        Services.Register(CONVERTER, () => new Y2r());
    }
}

public sealed class Apt() : Service(PORT)
{
    private const string PORT = "APT";
    private const string LOCK_NAME = "APT lock";
    private const int ACTIVE = 1;
    private const string NOTIFICATION = "APT notification";
    private const string RESUME_EVENT = "APT resume";
    private const int GET_LOCK_HANDLE = 0x0001;
    private const int EMPTY = 0;
    private const int INITIALIZE = 0x0002;
    private const int ENABLE = 0x0003;
    private const int GET_APPLET_INFO = 0x0006;
    private const int IS_REGISTERED = 0x0009;
    private const int INQUIRE_NOTIFICATION = 0x000B;
    private const int SEND_PARAMETER = 0x000C;
    private const int RECEIVE_PARAMETER = 0x000D;
    private const int GLANCE_PARAMETER = 0x000E;
    private const uint NO_MESSAGE = 0u;
    private const uint WAKE_UP = 1u;
    private const int COMMAND_SHIFT = 16, SIZE_OFFSET = 16, TRANSLATE_WORDS = 4;
    private const int CHECK_NEW_MODEL_APP = 0x0101;
    private const uint NORMAL_WORDS = 4u;
    private const int NORMAL_SHIFT = 6;
    private const int RESULT_OFFSET = 4;
    private const int SENDER_OFFSET = 8;
    private const int APPLICATION_ID = 0x0101;
    private const int COMMAND_OFFSET = 12;
    private const int HANDLE_OFFSET = 20;
    private const int SHARED_HANDLE = 0x10;
    private const int HANDLE_VALUE_OFFSET = 24;
    private const int DESCRIPTOR_OFFSET = 28;
    private const int DESCRIPTOR_WORDS = 2;
    private const int BUFFER_OFFSET = 32;
    private const int STATIC_BUFFER = 0x184;
    private const int GET_NOTIFICATION_WAIT = 0x0043;
    private const int GET_SHARED_FONT = 0x0044;
    private const int FONT_BYTES = 0x1000;
    private const string FONT_NAME = "APT shared font";
    private const int APPLET_UTILITY = 0x004B;
    private const int SET_CPU_LIMIT = 0x004F;
    private const int GET_CPU_LIMIT = 0x0050;
    private const int CPU_PERCENT = 80;
    private const int SET_CAPTURE_PERMISSION = 0x0055;
    private const int CHECK_NEW_MODEL = 0x0102;
    public static readonly Apt INSTANCE = new();
    private readonly KMutex _lock = new() { Name = LOCK_NAME };
    private readonly KEvent _notification = new(ACTIVE) { Name = NOTIFICATION };
    private readonly KEvent _resume = new(ACTIVE) { Name = RESUME_EVENT };
    private bool _wokeUp;
    private KSharedMemory? _shared;

    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case GET_LOCK_HANDLE: r.Reply(EMPTY, [EMPTY, EMPTY], [Kernel.Add(_lock)]); break;
            case INITIALIZE:
                _resume.Signal();
                r.Reply(EMPTY, null, [Kernel.Add(_notification), Kernel.Add(_resume)]);
                break;
            case ENABLE: r.Ok(); break;
            case GET_APPLET_INFO: r.Ok(EMPTY, EMPTY, EMPTY, EMPTY, EMPTY); break;
            case IS_REGISTERED: r.Ok(ACTIVE); break;
            case INQUIRE_NOTIFICATION: r.Ok(EMPTY); break;
            case SEND_PARAMETER: r.Ok(); break;
            case RECEIVE_PARAMETER or GLANCE_PARAMETER:
                {
                    var command = _wokeUp ? NO_MESSAGE : WAKE_UP;
                    if (r.Command == RECEIVE_PARAMETER) _wokeUp = true;
                    M.W32(r.Buffer, Combine(Combine(ShiftLeft(r.Command, COMMAND_SHIFT), ShiftLeft(NORMAL_WORDS, NORMAL_SHIFT)), TRANSLATE_WORDS));
                    M.W32(r.Buffer + RESULT_OFFSET, EMPTY);
                    M.W32(r.Buffer + SENDER_OFFSET, APPLICATION_ID);
                    M.W32(r.Buffer + COMMAND_OFFSET, command);
                    M.W32(r.Buffer + SIZE_OFFSET, EMPTY);
                    M.W32(r.Buffer + HANDLE_OFFSET, SHARED_HANDLE);
                    M.W32(r.Buffer + HANDLE_VALUE_OFFSET, EMPTY);
                    M.W32(r.Buffer + DESCRIPTOR_OFFSET, DESCRIPTOR_WORDS);
                    M.W32(r.Buffer + BUFFER_OFFSET, M.R32(Kernel.Current.Cpu.Tls + STATIC_BUFFER));
                    break;
                }
            case GET_NOTIFICATION_WAIT: r.Ok(); break;
            case GET_SHARED_FONT: r.Reply(EMPTY, null, [Kernel.Add(_shared ??= new KSharedMemory { Size = FONT_BYTES, Name = FONT_NAME })]); break;
            case APPLET_UTILITY: r.Ok(EMPTY); break;
            case SET_CPU_LIMIT: r.Ok(); break;
            case GET_CPU_LIMIT: r.Ok(CPU_PERCENT); break;
            case SET_CAPTURE_PERMISSION: r.Ok(); break;
            case CHECK_NEW_MODEL_APP or CHECK_NEW_MODEL: r.Ok(EMPTY); break;
            default: Unknown(r); break;
        }
    }
}

using static BitHelper;
namespace Boom.Ctr;

public readonly struct IpcRequest(uint buffer)
{
    internal const int PARAM_1 = 1, PARAM_2 = 2, PARAM_3 = 3, PARAM_4 = 4, PARAM_5 = 5, PARAM_6 = 6, PARAM_7 = 7, PARAM_8 = 8, PARAM_9 = 9, PARAM_10 = 10, PARAM_11 = 11, PARAM_12 = 12;
    private const int COMMAND_SHIFT = 16;
    private const int NORMAL_SHIFT = 6;
    private const int COUNT_MASK = 0x3F;
    private const int WORD_BYTES = 4;
    private const int DESCRIPTOR_WORDS = 1;
    private const int EMPTY = 0;
    private const int NORMALS_OFFSET = 8;
    private const int HANDLE_SHIFT = 26;
    private const int STATIC_BASE = 0x100;
    private const int SIZE_SHIFT = 14;
    private const int DESCRIPTOR_WORD_COUNT = 2;
    private const int ID_SHIFT = 10;
    public readonly uint Buffer = buffer;
    public uint Header => M.R32(Buffer);
    public uint Command => ShiftRight(Header, COMMAND_SHIFT);
    public int NormalCount => (int)Extract(Header, NORMAL_SHIFT, COUNT_MASK);
    public int TranslateCount => (int)Mask(Header, COUNT_MASK);
    public uint this[int i] => M.R32(Buffer + (uint)i * WORD_BYTES);

    public void Reply(uint result, uint[]? normals = null, uint[]? handles = null)
    {
        normals ??= [];
        var translate = handles is { Length: > 0 } ? DESCRIPTOR_WORDS + handles.Length : EMPTY;
        M.W32(Buffer, Combine(Combine(ShiftLeft(Command, COMMAND_SHIFT), ShiftLeft((uint)(normals.Length + 1), NORMAL_SHIFT)), (uint)translate));
        M.W32(Buffer + WORD_BYTES, result);
        _WriteWords(Buffer + NORMALS_OFFSET, normals);
        if (handles is not { Length: > 0 }) return;

        var at = Buffer + NORMALS_OFFSET + (uint)normals.Length * WORD_BYTES;
        M.W32(at, ShiftLeft((uint)(handles.Length - 1), HANDLE_SHIFT));
        _WriteWords(at + WORD_BYTES, handles);
    }

    private static void _WriteWords(uint address, ReadOnlySpan<uint> words)
    {
        if (words.IsEmpty) return;

        var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(words);
        bytes.CopyTo(M.Span(address, bytes.Length));
    }

    public void Ok(params uint[] normals) => Reply(EMPTY, normals);

    public void ReplyStatic(uint[] normals, ReadOnlySpan<byte> data, int id = 0)
    {
        var target = M.R32(Buffer + STATIC_BASE + (uint)id * NORMALS_OFFSET + WORD_BYTES);
        var room = (int)ShiftRight(M.R32(Buffer + STATIC_BASE + (uint)id * NORMALS_OFFSET), SIZE_SHIFT);
        var n = Math.Min(data.Length, room);
        if (target != 0 && n > 0) data[..n].CopyTo(M.Span(target, n));
        M.W32(Buffer, Combine(Combine(ShiftLeft(Command, COMMAND_SHIFT), ShiftLeft((uint)(normals.Length + 1), NORMAL_SHIFT)), DESCRIPTOR_WORD_COUNT));
        M.W32(Buffer + WORD_BYTES, EMPTY);
        _WriteWords(Buffer + NORMALS_OFFSET, normals);
        var at = Buffer + NORMALS_OFFSET + (uint)normals.Length * WORD_BYTES;
        M.W32(at, Combine(Combine(ShiftLeft((uint)n, SIZE_SHIFT), ShiftLeft((uint)id, ID_SHIFT)), DESCRIPTOR_WORD_COUNT));
        M.W32(at + WORD_BYTES, target);
    }
}

public abstract class Service(string name)
{
    private const string UNKNOWN_COMMAND = "[{0}] command 0x{1:X4} (header 0x{2:X8}) not implemented; replying success";
    public string Name { get; } = name;
    private readonly HashSet<uint> _warned = new();

    public abstract void Handle(IpcRequest r);

    protected void Unknown(IpcRequest r)
    {
        lock (_warned)
            if (_warned.Add(r.Command))
                Runtime.Log(string.Format(UNKNOWN_COMMAND, Name, r.Command, r.Header));
        r.Ok();
    }
}

public sealed class UnknownService(string name) : Service(name)
{
    public override void Handle(IpcRequest r) => Unknown(r);
}

public sealed class SrvService() : Service(PORT)
{
    private const string PORT = "srv:";
    private const int REGISTER_CLIENT = 0x0001;
    private const int ENABLE_NOTIFICATION = 0x0002;
    private const int EMPTY = 0;
    private const int QUEUE_SIZE = 64;
    private const string NOTIFICATION = "srv notification";
    private const int GET_SERVICE_HANDLE = 0x0005;
    private const int WORD_BYTES = 4;
    private const int NAME_BYTES = 8;
    private const string UNKNOWN = " (unknown)";
    private const string HANDLE_TRACE = "[srv] GetServiceHandle({0}){1}";
    private const int SUBSCRIBE = 0x0009;
    private const int UNSUBSCRIBE = 0x000A;
    private const int RECEIVE_NOTIFICATION = 0x000B;
    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case REGISTER_CLIENT: r.Ok(); break;
            case ENABLE_NOTIFICATION: r.Reply(EMPTY, null, [Kernel.Add(new KSemaphore(EMPTY, QUEUE_SIZE) { Name = NOTIFICATION })]); break;
            case GET_SERVICE_HANDLE:
                {
                    var name = M.ReadCString(r.Buffer + WORD_BYTES, Math.Min(NAME_BYTES, (int)r[IpcRequest.PARAM_3]));
                    var service = Services.Get(name);
                    Runtime.Log(string.Format(HANDLE_TRACE, name, (service is UnknownService ? UNKNOWN : string.Empty)));
                    r.Reply(EMPTY, null, [Kernel.Add(new KSession(service))]);
                    break;
                }
            case SUBSCRIBE or UNSUBSCRIBE: r.Ok(); break;
            case RECEIVE_NOTIFICATION: r.Ok(EMPTY); break;
            default: Unknown(r); break;
        }
    }
}

public static class Services
{
    public static readonly SrvService SRV = new();
    private static readonly Dictionary<string, Service> BY_NAME = new();
    private static readonly Dictionary<string, Func<Service>> FACTORIES = new();

    public static void Register(string name, Func<Service> factory) => FACTORIES[name] = factory;

    public static Service Get(string name)
    {
        lock (BY_NAME)
        {
            if (!BY_NAME.TryGetValue(name, out var s))
                BY_NAME[name] = s = FACTORIES.TryGetValue(name, out var f) ? f() : new UnknownService(name);
            return s;
        }
    }

    public static event Action<KSharedMemory>? Mapped;
    public static void OnMapped(KSharedMemory block) { Gsp.OnMapped(block); Mapped?.Invoke(block); }
}

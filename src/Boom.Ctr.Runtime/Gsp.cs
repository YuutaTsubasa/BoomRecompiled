using static BitHelper;
using Boom.Ctr.Gpu;
using Boom.Formats.Ctr;

namespace Boom.Ctr;

public sealed class Gsp() : Service(PORT)
{
    private const string PORT = "gsp::Gpu";
    private const int SHARED_BYTES = 0x1000;
    private const string SHARED_NAME = "GSP shared";
    private const int SCREEN_COUNT = 2;
    private const int FRAMEBUFFER_BASE = 0x200;
    private const int SCREEN_STRIDE = 0x40;
    private const int ENABLED = 1;
    private const int WORD_BYTES = 4;
    private const int RECORD_BYTES = 0x1C;
    private const int EMPTY = 0;
    private const int STRIDE_OFFSET = 12;
    private const int FORMAT_OFFSET = 16;
    private const int LAST_INTERRUPT = 255;
    private const int ENTRY_HEADER = 0xC;
    private const int WRITE_REGS = 0x0001;
    private const int WRITE_REGS_MASKED = 0x0002;
    private const int READ_REGS = 0x0004;
    private const int SET_BUFFER_SWAP = 0x0005;
    private const int FLUSH_CACHE = 0x0008;
    private const int INVALIDATE_CACHE = 0x0009;
    private const int FORCE_BLACK = 0x000B;
    private const int SET_QOS = 0x001E;
    private const int SET_PRIORITY = 0x001F;
    private const int TRIGGER_QUEUE = 0x000C;
    private const int REGISTER_RELAY = 0x0013;
    private const int FIRST_REGISTRATION = 0x2A07;
    private const int UNREGISTER_RELAY = 0x0014;
    private const int ACQUIRE_RIGHT = 0x0016;
    private const int RELEASE_RIGHT = 0x0017;
    private const int IMPORT_CAPTURE = 0x0018;
    private const double MILLIS_PER_SECOND = 1000.0;
    private const double REFRESH_HZ = 59.83;
    private const string VBLANK_NAME = "VBlank";
    private const int COMMAND_BASE = 0x800;
    private const int COMMAND_STRIDE = 0x20;
    private const int QUEUE_CAPACITY = 15;
    private const int COMMAND_MASK = 0xFF;
    private const int REQUEST_DMA = 0x00;
    private const int MAX_COPY = 0x2000000;
    private const int PROCESS_LIST = 0x01;
    private const int MEMORY_FILL = 0x02;
    private const int FILL_MASK = 0xFFFF;
    private const int DISPLAY_TRANSFER = 0x03;
    private const int TEXTURE_COPY = 0x04;
    private const int FLUSH_REGIONS = 0x05;
    private const string COMMAND_TRACE = "[gsp] GX command 0x{0:X2}";
    public static readonly Gsp INSTANCE = new();
    public readonly KSharedMemory Shared = new() { Size = SHARED_BYTES, Name = SHARED_NAME };
    private KEvent? _event;
    private Thread? _vblank;
    public readonly (uint Left, uint Right, uint Stride, uint Format)[] Framebuffers = new (uint, uint, uint, uint)[SCREEN_COUNT];
    public static event Action? VBlank;
    public static Action<uint, uint>? ProcessCommandList;

    public const int PSC0 = 0, PSC1 = 1, V_BLANK0 = 2, V_BLANK1 = 3, PPF = 4, P3D = 5, DMA = 6;

    public (uint Address, uint Stride, uint Format) CurrentFramebuffer(int screen)
    {
        if (Shared.Address != 0)
        {
            var u = Shared.Address + FRAMEBUFFER_BASE + (uint)screen * SCREEN_STRIDE;
            var index = Mask(M.R8(u), ENABLED);
            var info = u + WORD_BYTES + index * RECORD_BYTES;
            if (M.R8(u + 1) != 0) M.W8(u + 1, EMPTY);
            var left = M.R32(info + WORD_BYTES);
            if (left != 0) return (left, M.R32(info + STRIDE_OFFSET), M.R32(info + FORMAT_OFFSET));
        }

        var f = Framebuffers[screen];
        return (f.Left, f.Stride, f.Format);
    }

    public unsafe void Interrupt(int id)
    {
        if (Shared.Address == 0 || _event is null) return;

        lock (this)
        {
            var queue = Shared.Address;
            if (!_TryInterrupt(queue, id))
                EventPump.RunUntil(() => _TryInterrupt(queue, id));
        }

        _event.Signal();
    }

    private static unsafe bool _TryInterrupt(uint queue, int id)
    {
        const int maxRetraces = 0x30, entries = 0x34, countShift = 8, increment = 0x100;
        const int overflowOffset = 2, overflow = 1;
        ref uint header = ref *M.Pointer32(queue);
        var old = Volatile.Read(ref header);
        var offset = Mask(old, LAST_INTERRUPT);
        var count = Extract(old, countShift, LAST_INTERRUPT);
        if (count >= maxRetraces && id is V_BLANK0 or V_BLANK1) return true;

        if (count >= entries)
        {
            M.W8(queue + overflowOffset, overflow);
            return true;
        }

        M.W8(queue + ENTRY_HEADER + (uint)((offset + count) % entries), (byte)id);
        return Interlocked.CompareExchange(ref header, old + increment, old) == old;
    }

    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case WRITE_REGS or WRITE_REGS_MASKED: r.Ok(); break;
            case READ_REGS:
                {
                    const int descriptorWords = 2;
                    var dst = r[r.NormalCount + descriptorWords];
                    var size = r[IpcRequest.PARAM_2];
                    if (size != 0) M.Span(dst, checked((int)((size + WORD_BYTES - 1) / WORD_BYTES * WORD_BYTES))).Clear();
                    r.Ok();
                    break;
                }
            case SET_BUFFER_SWAP:
                {
                    var screen = r[IpcRequest.PARAM_1];
                    if (screen < SCREEN_COUNT) Framebuffers[screen] = (r[IpcRequest.PARAM_3], r[IpcRequest.PARAM_4], r[IpcRequest.PARAM_5], r[IpcRequest.PARAM_6]);
                    r.Ok();
                    break;
                }
            case FLUSH_CACHE or INVALIDATE_CACHE or FORCE_BLACK or SET_QOS or SET_PRIORITY: r.Ok(); break;
            case TRIGGER_QUEUE: _ProcessQueue(); r.Ok(); break;
            case REGISTER_RELAY:
                {
                    _event = Kernel.Get<KEvent>(r[IpcRequest.PARAM_3]);
                    r.Reply(FIRST_REGISTRATION, [EMPTY], [Kernel.Add(Shared)]);
                    _StartVBlank();
                    break;
                }
            case UNREGISTER_RELAY or ACQUIRE_RIGHT or RELEASE_RIGHT: r.Ok(); break;
            case IMPORT_CAPTURE: r.Ok(); break;
            default: Unknown(r); break;
        }
    }

    private void _StartVBlank()
    {
        if (_vblank is not null) return;

        _vblank = new Thread(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double due = EMPTY;
            EventPump.RunUntil(() =>
            {
                if (Runtime.Exiting) return true;

                var now = clock.Elapsed.TotalMilliseconds;
                due = Math.Max(due + MILLIS_PER_SECOND / REFRESH_HZ / MenuStartup.Speed, now);
                var wait = due - now;
                if (wait > 0) Thread.Sleep(TimeSpan.FromMilliseconds(wait));
                MenuStartup.WaitIfParked();
                Hid.INSTANCE.Update();
                Display.OnVBlank();
                VBlank?.Invoke();
                Interrupt(V_BLANK0);
                Interrupt(V_BLANK1);
                return false;
            });
        })
        { Name = VBLANK_NAME, IsBackground = true };
        _vblank.Start();
    }

    private void _ProcessQueue()
    {
        var q = Shared.Address + COMMAND_BASE;
        EventPump.RunUntil(() => _DrainCommand(q));
    }

    private bool _DrainCommand(uint q)
    {
        var index = M.R8(q);
        var total = M.R8(q + 1);
        if (total == 0) return true;

        _Execute(q + COMMAND_STRIDE + (uint)index * COMMAND_STRIDE);
        M.W8(q, (byte)((index + 1) % QUEUE_CAPACITY));
        M.W8(q + 1, (byte)(total - 1));
        return false;
    }

    public static readonly long[] GX_COUNTS = new long[6];

    private void _Execute(uint cmd)
    {
        var id = Mask(M.R32(cmd), COMMAND_MASK);
        const int source = 0, destination = 1, size = 2, output = 3, flags = 4;
        const int firstStart = 0, firstValue = 1, firstEnd = 2;
        const int secondStart = 3, secondValue = 4, secondEnd = 5, control = 6, controlShift = 16;
        uint P(int i) => M.R32(cmd + WORD_BYTES + (uint)i * WORD_BYTES);
        if (id < GX_COUNTS.Length) Interlocked.Increment(ref GX_COUNTS[id]);
        switch (id)
        {
            case REQUEST_DMA:
                if (P(size) is > 0 and < MAX_COPY && M.Region(P(source)).Size != 0 && M.Region(P(destination)).Size != 0)
                {
                    Pica.FlushRange(P(source), P(size));
                    M.Span(P(source), (int)P(size)).CopyTo(M.Span(P(destination), (int)P(size)));
                    Pica.InvalidateRange(P(destination), P(size));
                }

                Interrupt(DMA);
                break;
            case PROCESS_LIST:
                const int listLength = 1;
                Pica.ProcessCommandList(P(source), P(listLength));
                Interrupt(P3D);
                break;
            case MEMORY_FILL:
                _Fill(P(firstStart), P(firstValue), P(firstEnd), Mask(P(control), FILL_MASK));
                if (P(firstStart) != 0) { Pica.InvalidateRange(P(firstStart), P(firstEnd) - P(firstStart)); Interrupt(PSC0); }

                _Fill(P(secondStart), P(secondValue), P(secondEnd), ShiftRight(P(control), controlShift));
                if (P(secondStart) != 0) Pica.InvalidateRange(P(secondStart), P(secondEnd) - P(secondStart));
                if (P(secondStart) != 0) Interrupt(PSC1);
                break;
            case DISPLAY_TRANSFER:
                Pica.DisplayTransfer(P(source), P(destination), P(size), P(output), P(flags));
                Interrupt(PPF);
                break;
            case TEXTURE_COPY:
                Pica.TextureCopy(P(source), P(destination), P(size), P(output), P(flags));
                Interrupt(PPF);
                break;
            case FLUSH_REGIONS: break;
            default: Runtime.Log(string.Format(COMMAND_TRACE, id)); break;
        }
    }

    private static void _Fill(uint start, uint value, uint end, uint control)
    {
        if (start == 0 || end <= start || end - start > MAX_COPY) return;

        const int widthShift = 8, widthMask = 3, rgb = 1;
        const uint halfBytes = 2, rgbBytes = 3;
        var width = Extract(control, widthShift, widthMask);
        uint bytes = width switch { 0 => halfBytes, rgb => rgbBytes, _ => WORD_BYTES };
        var count = (end - start + bytes - 1) / bytes;
        var data = M.Span(start, (int)(count * bytes));
        if (width == 0)
        {
            System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(data).Fill((ushort)value);
            return;
        }

        if (width == rgb)
        {
            _FillRgb(data, value);
            return;
        }

        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(data).Fill(value);
    }

    private static void _FillRgb(Span<byte> data, uint value)
    {
        const int pixelBytes = 3, middleChannel = 1, highChannel = 2, middleShift = 8, highShift = 16;
        data[0] = (byte)value;
        data[middleChannel] = (byte)ShiftRight(value, middleShift);
        data[highChannel] = (byte)ShiftRight(value, highShift);
        _RepeatRgb(data, pixelBytes);
    }

    private static void _RepeatRgb(Span<byte> data, int filled)
    {
        if (filled >= data.Length) return;

        var count = Math.Min(filled, data.Length - filled);
        data[..count].CopyTo(data[filled..]);
        _RepeatRgb(data, filled + count);
    }

    public static Action<uint, uint, uint, uint, uint>? DisplayTransferHook;

    public static void OnMapped(KSharedMemory block)
    {
        if (block != INSTANCE.Shared) return;

        M.Span(block.Address, (int)block.Size).Clear();
    }
}

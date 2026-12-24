using static BitHelper;
using Boom.Ctr.Gpu;
using Boom.Formats.Ctr;

namespace Boom.Ctr;

public sealed class Dsp() : Service(PORT)
{
    private const string PORT = "dsp::DSP";
    private const int ACTIVE = 1;
    private const string SEMAPHORE_NAME = "DSP semaphore";
    private const int EMPTY = 0;
    private const int STATE_BYTES = 2;
    private const string PIPE_TRACE = "[dsp] audio pipe state {0}";
    private const int PIPE_BYTES = 8;
    private const int RECEIVE = 0x0001;
    private const int READY = 0x0002;
    private const int CONVERT_ADDRESS = 0x000C;
    private const int DSP_BASE = 0x1FF40000;
    private const int WRITE_PIPE = 0x000D;
    private const int READ_PIPE = 0x000E;
    private const int SAMPLE_MASK = 0xFFFF;
    private const int READABLE_SIZE = 0x000F;
    private const int READ_AVAILABLE = 0x0010;
    private const int LOAD_COMPONENT = 0x0011;
    private const int REGISTER_INTERRUPT = 0x0015;
    private const uint NO_HANDLE = 0u;
    private const int SET_SEMAPHORE = 0x0007;
    private const int UNLOAD_COMPONENT = 0x0012;
    private const int GET_SEMAPHORE = 0x0013;
    private const int GET_FLAGS = 0x0014;
    private const int SET_MASK = 0x0017;
    private const int GET_MASK = 0x0018;
    private const int GET_SEMAPHORE_EVENT = 0x0016;
    private const int HEADPHONE_STATUS = 0x001F;
    private readonly KEvent _semaphoreEvent = new(ACTIVE) { Name = SEMAPHORE_NAME };
    private readonly Dictionary<(uint Interrupt, uint Channel), KEvent> _events = new();
    private readonly Dictionary<uint, Queue<byte>> _pipes = new();

    private const uint PIPE_INTERRUPT = 2, AUDIO_PIPE = 2;
    private static readonly ushort[] STRUCTURES =
    [0xBFFF, 0x9E92, 0x8680, 0xA792, 0x9430, 0x8400, 0x8540, 0x9492, 0x8710, 0x8410, 0xA912, 0xAA12, 0xAAD2, 0xAC52, 0xAC5C];

    private void _Raise(uint interrupt, uint channel)
    {
        KEvent? e;
        lock (_events) _events.TryGetValue((interrupt, interrupt == PIPE_INTERRUPT ? channel : EMPTY), out e);
        e?.Signal();
    }

    private Queue<byte> _Pipe(uint channel)
    {
        lock (_pipes) return _pipes.TryGetValue(channel, out var q) ? q : _pipes[channel] = new Queue<byte>();
    }

    private void _WritePipe(uint channel, uint address, uint size)
    {
        if (channel != AUDIO_PIPE || size < STATE_BYTES) return;

        var state = M.R16(address);
        Runtime.Log(string.Format(PIPE_TRACE, state));
        if (state is 0 or STATE_BYTES)
        {
            var q = _Pipe(AUDIO_PIPE);
            lock (q)
            {
                q.Enqueue((byte)STRUCTURES.Length); q.Enqueue(EMPTY);
                Array.ForEach(STRUCTURES, address => { q.Enqueue((byte)address); q.Enqueue((byte)ShiftRight(address, PIPE_BYTES)); });
            }

            _Raise(PIPE_INTERRUPT, AUDIO_PIPE);
            DspMixer.Start(() => _Raise(PIPE_INTERRUPT, AUDIO_PIPE));
        }
        else DspMixer.Stop();
    }

    private byte[] _ReadPipe(uint channel, uint size)
    {
        var q = _Pipe(channel);
        lock (q)
        {
            var n = (int)Math.Min(size, (uint)q.Count);
            var data = new byte[n];
            IndexRange.Apply(n, i => data[i] = q.Dequeue());
            return data;
        }
    }

    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case RECEIVE: r.Ok(ACTIVE); break;
            case READY: r.Ok(ACTIVE); break;
            case CONVERT_ADDRESS: r.Ok(DSP_BASE + ShiftLeft(r[IpcRequest.PARAM_1], ACTIVE)); break;
            case WRITE_PIPE: _WritePipe(r[IpcRequest.PARAM_1], r[IpcRequest.PARAM_4], r[IpcRequest.PARAM_2]); r.Ok(); break;
            case READ_PIPE: r.ReplyStatic([], _ReadPipe(r[IpcRequest.PARAM_1], Mask(r[IpcRequest.PARAM_3], SAMPLE_MASK))); break;
            case READABLE_SIZE: { var q = _Pipe(r[IpcRequest.PARAM_1]); lock (q) r.Ok((uint)q.Count); break; }
            case READ_AVAILABLE: { var d = _ReadPipe(r[IpcRequest.PARAM_1], Mask(r[IpcRequest.PARAM_3], SAMPLE_MASK)); r.ReplyStatic([(uint)d.Length], d); break; }
            case LOAD_COMPONENT: r.Ok(ACTIVE); break;
            case REGISTER_INTERRUPT:
                {
                    var key = (r[IpcRequest.PARAM_1], r[IpcRequest.PARAM_1] == PIPE_INTERRUPT ? r[IpcRequest.PARAM_2] : NO_HANDLE);
                    lock (_events)
                    {
                        if (r[IpcRequest.PARAM_4] != 0 && Kernel.Get<KEvent>(r[IpcRequest.PARAM_4]) is { } e) _events[key] = e;
                        else _events.Remove(key);
                    }

                    r.Ok();
                    break;
                }
            case SET_SEMAPHORE or UNLOAD_COMPONENT or GET_SEMAPHORE or GET_FLAGS or SET_MASK or GET_MASK: r.Ok(); break;
            case GET_SEMAPHORE_EVENT: r.Reply(EMPTY, null, [Kernel.Add(_semaphoreEvent)]); break;
            case HEADPHONE_STATUS: r.Ok(EMPTY); break;
            default: Unknown(r); break;
        }
    }
}

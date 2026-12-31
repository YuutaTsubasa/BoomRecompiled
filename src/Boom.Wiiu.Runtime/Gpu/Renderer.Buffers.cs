using static BitHelper;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Renderer
{
    [ThreadStatic] private static byte[]? _staging;

    private static byte[] _Staging(int size)
    {
        if (_staging is null || _staging.Length < size) _staging = new byte[Math.Max(size, SignedFlag(MIB_SHIFT))];
        return _staging;
    }

    private const int EMPTY_UNIFORM_BYTES = 4 * sizeof(float);

    private static void _BindUniforms(uint binding, uint addr, uint size, bool projection = false)
    {
        if (addr == 0 || size == 0) { size = EMPTY_UNIFORM_BYTES; addr = EMPTY; }

        if (addr != 0) size = Math.Max(size, MIN_UNIFORM_BYTES);
        size = Math.Min(size, MAX_UNIFORM_BYTES);
        var data = _Staging((int)size);
        fixed (byte* d = data)
        {
            if (addr != 0)
            {
                var src = (uint*)(M.Base + addr);
                var dst = (uint*)d;
                var words = (int)(size / WORD_BYTES);
                new ReadOnlySpan<uint>(src, words).CopyTo(new Span<uint>(dst, words));
                if (projection) _WidenCamera((float*)dst);
            }
            else new Span<byte>(d, EMPTY_UNIFORM_BYTES).Clear();
            var (buf, off) = Stream.Push(d, (int)size);
            Gl.BindBufferRange(Gl.SHADER_STORAGE_BUFFER, binding, buf, off, (nint)size);
        }
    }

    private static void _BindRegs(uint binding, uint[] regs)
    {
        fixed (uint* r = regs)
        {
            var (buf, off) = Stream.Push(r, regs.Length * WORD_BYTES);
            Gl.BindBufferRange(Gl.SHADER_STORAGE_BUFFER, binding, buf, off, regs.Length * WORD_BYTES);
        }
    }

    private static int _BindVertexBuffer(uint binding, uint addr, uint size, uint lo, uint hi)
    {
        if (addr == 0 || size == 0)
        {
            if (Vulkan.Requested) Gl.BindBufferBase(Gl.SHADER_STORAGE_BUFFER, binding, EMPTY);
            return EMPTY;
        }

        hi = Math.Min(hi, size);
        if (lo >= hi) lo = EMPTY;
        var length = hi - lo;
        if (length <= VERTEX_BLOCK_BYTES)
        {
            var (buf, off) = Stream.Push(M.Base + addr + lo, (int)length + WORD_BYTES);
            Gl.BindBufferRange(Gl.SHADER_STORAGE_BUFFER, binding, buf, off, (nint)length + WORD_BYTES);
            return (int)lo;
        }

        if (!VERTEX_BUFFERS.TryGetValue((addr, size), out var vb))
        {
            uint b;
            Gl.CreateBuffers(ENABLED, &b);
            vb = new VertexBuffer { Buf = b };
            VERTEX_BUFFERS[(addr, size)] = vb;
        }

        if (vb.Dirty)
        {
            Gl.NamedBufferData(vb.Buf, (nint)size + COLOR_SLOTS, null, Gl.STATIC_DRAW);
            Gl.NamedBufferSubData(vb.Buf, EMPTY, (nint)size, M.Base + addr);
            vb.Dirty = false;
            Stats.BufferUploads++;
        }

        Gl.BindBufferBase(Gl.SHADER_STORAGE_BUFFER, binding, vb.Buf);
        return EMPTY;
    }

    public static void InvalidateBuffers(uint addr, uint size)
    {
        VERTEX_BUFFERS.Where(pair => addr < pair.Key.Addr + pair.Key.Size && addr + size > pair.Key.Addr)
            .Select(pair => pair.Value).ToList().ForEach(buffer => buffer.Dirty = true);
    }
}

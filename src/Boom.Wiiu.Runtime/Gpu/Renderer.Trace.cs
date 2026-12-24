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
    private static TexKind[] _Kinds(uint[] texStructs)
    {
        var k = new TexKind[TEXTURE_SLOTS];
        IndexRange.Apply(TEXTURE_SLOTS, i => k[i] = texStructs[i] == 0 ? TexKind.Tex2D : Surfaces.Kind(M.R32(texStructs[i])));
        return k;
    }

    public static readonly long[] PHASE_TICKS = new long[4];
    private static long _phaseT;
    private static void _Phase(int i) { var t = System.Diagnostics.Stopwatch.GetTimestamp(); PHASE_TICKS[i] += t - _phaseT; _phaseT = t; }

    public static readonly HashSet<long> TRACE_FRAMES = _TraceArg();
    private static HashSet<long> _TraceArg() { var a = Environment.GetCommandLineArgs(); var i = Array.IndexOf(a, TRACE_OPTION); return i >= 0 ? a[i + 1].Split(SURFACE_DELIMITER).Select(long.Parse).ToHashSet() : new(); }
    private static bool Tracing => TRACE_FRAMES.Contains(Surfaces.Frame + 1);

    private static int _dumps, _tracePass;
    private static readonly HashSet<uint> DUMPED_TEX = new();
    private static GlSurface? _traceRt, _traceRt1, _pendingRt1;
    private static int _rt1Dumps;

    public static void DumpSurface(GlSurface s, string name)
    {
        if (s.IsDepth || s.Fmt.Integer) return;

        var w = (int)s.Width; var h = (int)s.Height * Math.Max(ENABLED, (int)s.Layers);
        var px = new uint[w * h];
        fixed (uint* p = px) Gl.GetTextureImage(s.Tex, EMPTY, Gl.BGRA, Gl.UNSIGNED_BYTE, px.Length * WORD_BYTES, p);
        var path = string.Format(BITMAP_PATH, _dumps++, name, s.Address);
        using var f = File.Create(path);
        using var bw = new BinaryWriter(f);
        bw.Write((ushort)BITMAP_SIGNATURE); bw.Write(PIXEL_OFFSET + w * h * WORD_BYTES); bw.Write(EMPTY); bw.Write(PIXEL_OFFSET);
        bw.Write(INFO_SIZE); bw.Write(w); bw.Write(-h); bw.Write((ushort)ENABLED); bw.Write((ushort)ATTRIBUTE_LIMIT);
        bw.Write(EMPTY); bw.Write(w * h * WORD_BYTES); bw.Write(PIXELS_PER_METER); bw.Write(PIXELS_PER_METER); bw.Write(EMPTY); bw.Write(EMPTY);
        var alphaView = s.Layers > ENABLED;
        IndexRange.Apply(w * h, i => { var a = ShiftRight(px[i], HIGH_BYTE); bw.Write(alphaView ? Combine(Combine(Combine(OPAQUE, a), ShiftLeft(a, COLOR_SLOTS)), ShiftLeft(a, VERTEX_SLOTS)) : Combine(px[i], OPAQUE)); });

        Log.Write(string.Format(DUMP_TRACE, path));
    }

    private static void _TraceDraw(GpuState s, GlProgram prog, uint mode, uint count, bool indexed, uint minIndex, uint maxIndex)
    {
        var sb = new StringBuilder();
        sb.Append(string.Format(DRAW_DESCRIPTION, prog.Name, mode, count, (indexed ? string.Format(INDEX_DESCRIPTION, minIndex, maxIndex) : string.Empty), s.VertexShader, s.PixelShader));
        IndexRange.Apply(COLOR_SLOTS, i => { if (s.Color[i] is { } c) sb.Append(string.Format(TARGET_DESCRIPTION, i, c.Surface.Image, c.Surface.Width, c.Surface.Height, c.Surface.Format)); });
        if (s.Depth is { } d) sb.Append(string.Format(DEPTH_DESCRIPTION, d.Surface.Image, d.Surface.Width, d.Surface.Height));
        sb.Append(string.Format(VIEW_DESCRIPTION, s.VpX, s.VpY, s.VpW, s.VpH, s.ScX, s.ScY, s.ScW, s.ScH));
        sb.Append(string.Format(STATE_DESCRIPTION, s.BlendEnableMask, s.Blend[0].Control, s.ChannelMasks, s.ColorWriteEnable, (s.DepthTest ? ENABLED : EMPTY), (s.DepthWrite ? ENABLED : EMPTY), s.DepthFunc, Mask(s.PolygonControl, WRAP_MASK), (s.AlphaTest ? ENABLED : EMPTY), s.AlphaFunc, (s.StencilTest ? ENABLED : EMPTY), (s.BackStencil ? ENABLED : EMPTY), s.FrontFunc, s.FrontRef, s.FrontPreMask, s.FrontWriteMask, s.FrontFail, s.FrontZFail, s.FrontZPass, (s.Depth is { } dd ? dd.Surface.Format : EMPTY)));
        _TraceTextures(s, prog, sb);
        Log.Write(sb.ToString());
        if (!prog.Name.EndsWith(TRACE_SUFFIX) || _uniformTraces++ >= ENABLED) return;

        _TraceUniforms(s, prog, minIndex);
    }

    private static void _TraceTextures(GpuState s, GlProgram prog, StringBuilder sb)
    {
        Array.ForEach(prog.Ps.Textures, texture => { var u = texture.Unit; if (s.PsTex[u] is var tx and not 0 && prog.Name.EndsWith(TRACE_SUFFIX) && DUMPED_TEX.Add(M.R32(tx + IMAGE_OFFSET)) && Surfaces.Texture(tx, out _) is { } ts) DumpSurface(ts, string.Format(TEXTURE_NAME, u)); });
        Array.ForEach(prog.Ps.Textures, texture => { var u = texture.Unit; if (s.PsTex[u] is var t and not 0) sb.Append(string.Format(TEXTURE_DESCRIPTION, u, M.R32(t + IMAGE_OFFSET), M.R32(t + WORD_BYTES), M.R32(t + COLOR_SLOTS), M.R32(t + FORMAT_OFFSET), M.R32(t + TILE_MODE_OFFSET), M.R32(t), M.R32(t + ATTRIBUTE_COUNT), M.R32(t + COMPONENT_OFFSET), s.PsSampler[u][0], s.PsSampler[u][ENABLED], s.PsSampler[u][HALF_BYTES], M.R32(t + VIEW_START), M.R32(t + VIEW_COUNT))); });
    }

    private static void _TraceUniforms(GpuState s, GlProgram prog, uint minIndex)
    {
        Array.ForEach(prog.Vs.UniformBanks, b => Log.Write(string.Format(VS_UNIFORMS, b, s.VsUbAddr[b], s.VsUbSize[b], _Floats(s.VsUbAddr[b], HIGH_BYTE))));
        Array.ForEach(prog.Ps.UniformBanks, b => Log.Write(string.Format(PS_UNIFORMS, b, s.PsUbAddr[b], s.PsUbSize[b], _Floats(s.PsUbAddr[b], ATTRIBUTE_LIMIT))));
        Array.ForEach(prog.Vs.VertexBuffers, b => Log.Write(string.Format(VERTEX_DATA, b, s.VbAddr[b], s.VbSize[b], s.VbStride[b], _Hex(s.VbAddr[b] + minIndex * s.VbStride[b], TRACE_BYTES))));
        Array.ForEach(Gx2State.Attribs(s.FetchShader), a => Log.Write(string.Format(ATTRIBUTE_DATA, a.Location, a.Buffer, a.Offset, a.Format, a.Type, a.Mask, a.Endian)));
    }

    private static int _uniformTraces;
    private static string _Floats(uint addr, int n) => addr == 0 ? UNBOUND : string.Join(SEPARATOR, Enumerable.Range(0, n).Select(i => BitConverter.UInt32BitsToSingle(*(uint*)(M.Base + addr + (uint)i * WORD_BYTES)).ToString(FLOAT_FORMAT)));
    private static string _Hex(uint addr, int n) => string.Join(SEPARATOR, Enumerable.Range(0, n / WORD_BYTES).Select(i => M.R32(addr + (uint)i * WORD_BYTES).ToString(HEX_FORMAT)));
}

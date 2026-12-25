using static BitHelper;
namespace Boom.Ctr;

public sealed class Y2r() : Service(PORT)
{
    private const string PORT = "y2r:u";
    private const int EMPTY = 0;
    private const string EVENT_NAME = "Y2R transfer end";
    private const int BYTE_MASK = 0xFF;
    private const int BYTE_BITS = 8;
    private const int SET_INPUT = 0x0001;
    private const int ENABLED = 1;
    private const int GET_INPUT = 0x0002;
    private const int SET_OUTPUT = 0x0003;
    private const int GET_OUTPUT = 0x0004;
    private const int SET_ROTATION = 0x0005;
    private const int GET_ROTATION = 0x0006;
    private const int SET_ALIGNMENT = 0x0007;
    private const int GET_ALIGNMENT = 0x0008;
    private const int SET_SPATIAL_DITHER = 0x0009;
    private const int SET_TEMPORAL_DITHER = 0x000B;
    private const int SET_INTERRUPT = 0x000D;
    private const int SET_DITHER_WEIGHTS = 0x0024;
    private const int GET_SPATIAL_DITHER = 0x000A;
    private const int GET_TEMPORAL_DITHER = 0x000C;
    private const int GET_INTERRUPT = 0x000E;
    private const int GET_EVENT = 0x000F;
    private const int SEND_Y = 0x0010;
    private const int SEND_U = 0x0011;
    private const int SEND_V = 0x0012;
    private const int SEND_PACKED = 0x0013;
    private const int FINISHED_Y = 0x0014;
    private const int FINISHED_PACKED = 0x0017;
    private const int RECEIVE = 0x0018;
    private const int FINISHED_RECEIVING = 0x0019;
    private const int SET_WIDTH = 0x001A;
    private const int GET_WIDTH = 0x001B;
    private const int SET_LINES = 0x001C;
    private const int GET_LINES = 0x001D;
    private const int SET_COEFFICIENT = 0x001E;
    private const int HALF_WORDS = 2;
    private const int HALF_BITS = 16;
    private const int GET_COEFFICIENT = 0x001F;
    private const int SET_STANDARD = 0x0020;
    private const int STANDARD_COUNT = 4;
    private const int GET_STANDARD = 0x0021;
    private const uint LAST_STANDARD = 3u;
    private const int SET_ALPHA = 0x0022;
    private const int GET_ALPHA = 0x0023;
    private const int GET_DITHER_WEIGHTS = 0x0025;
    private const int START = 0x0026;
    private const int STOP = 0x0027;
    private const int IS_BUSY = 0x0028;
    private const int SET_PACKAGE = 0x0029;
    private const int ALPHA_SHIFT = 24;
    private const int HALF_MASK = 0xFFFF;
    private const int PLANE_INDEX = 3;
    private const int PING = 0x002A;
    private const int INITIALIZE = 0x002B;
    private const int FINALIZE = 0x002C;
    private const int TRACE_LIMIT = 100;
    private const string TRANSFER_TRACE = "[y2r] {0}x{1} in {2} out {3} rot {4} align {5} y {6:X8}/{7}/{8}/{9} out {10:X8}/{11}/{12}/{13}";
    private const string LUMA_FILE = "y2r_{0}_y.pgm";
    private const string MONO_HEADER = "P5 {0} {1} 255\n";
    private const string CHROMA_FILE = "y2r_{0}_u.pgm";
    private const int RED_BITS = 5;
    private const int GREEN_BITS = 6;
    private const int CHANNEL_MAX = 255;
    private const int TILE_PIXELS = 64;
    private const int RED_SHIFT = 11;
    private const string RGB_FILE = "y2r_{0}_rgb.ppm";
    private const string COLOR_HEADER = "P6 {0} {1} 255\n";
    private readonly KEvent _end = new(EMPTY) { Name = EVENT_NAME };
    private uint _inputFormat, _outputFormat, _rotation, _blockAlignment, _width, _lines, _alpha = BYTE_MASK;
    private readonly short[] _coefficients = new short[BYTE_BITS];
    private (uint Address, uint Size, uint Unit, uint Gap) _y, _u, _v, _yuyv, _out;
    private static readonly bool TRACE = Environment.GetEnvironmentVariable("BOOM_Y2R_LOG") == "1";
    private int _traced;

    private static readonly short[][] STANDARD =
    [
        [0x100, 0x166, 0xB6, 0x58, 0x1C5, -0x166F, 0x10EE, -0x1C5B],
        [0x100, 0x193, 0x77, 0x2F, 0x1DB, -0x1933, 0xA7C, -0x1D51],
        [0x12A, 0x198, 0xD0, 0x64, 0x204, -0x1BDE, 0x10F2, -0x229B],
        [0x12A, 0x1CA, 0x88, 0x36, 0x21C, -0x1F04, 0x99C, -0x2421],
    ];

    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case SET_INPUT: _inputFormat = r[IpcRequest.PARAM_1]; r.Ok(); break;
            case GET_INPUT: r.Ok(_inputFormat); break;
            case SET_OUTPUT: _outputFormat = r[IpcRequest.PARAM_1]; r.Ok(); break;
            case GET_OUTPUT: r.Ok(_outputFormat); break;
            case SET_ROTATION: _rotation = r[IpcRequest.PARAM_1]; r.Ok(); break;
            case GET_ROTATION: r.Ok(_rotation); break;
            case SET_ALIGNMENT: _blockAlignment = r[IpcRequest.PARAM_1]; r.Ok(); break;
            case GET_ALIGNMENT: r.Ok(_blockAlignment); break;
            case SET_SPATIAL_DITHER or SET_TEMPORAL_DITHER or SET_INTERRUPT or SET_DITHER_WEIGHTS: r.Ok(); break;
            case GET_SPATIAL_DITHER or GET_TEMPORAL_DITHER or GET_INTERRUPT: r.Ok(EMPTY); break;
            case GET_EVENT: r.Reply(EMPTY, null, [Kernel.Add(_end)]); break;
            case SEND_Y: _y = _Transfer(r); r.Ok(); break;
            case SEND_U: _u = _Transfer(r); r.Ok(); break;
            case SEND_V: _v = _Transfer(r); r.Ok(); break;
            case SEND_PACKED: _yuyv = _Transfer(r); r.Ok(); break;
            case >= FINISHED_Y and <= FINISHED_PACKED: r.Ok(ENABLED); break;
            case RECEIVE: _out = _Transfer(r); r.Ok(); break;
            case FINISHED_RECEIVING: r.Ok(ENABLED); break;
            case SET_WIDTH: _width = r[IpcRequest.PARAM_1]; r.Ok(); break;
            case GET_WIDTH: r.Ok(_width); break;
            case SET_LINES: _lines = r[IpcRequest.PARAM_1]; r.Ok(); break;
            case GET_LINES: r.Ok(_lines); break;
            case SET_COEFFICIENT:
                IndexRange.Apply(_coefficients.Length, i =>
                    _coefficients[i] = (short)ShiftRight(r[IpcRequest.PARAM_1 + i / HALF_WORDS], HALF_BITS * Mask(i, ENABLED)));
                r.Ok();
                break;
            case GET_COEFFICIENT: r.Ok(_Pack(_coefficients)); break;
            case SET_STANDARD: if (r[IpcRequest.PARAM_1] < STANDARD_COUNT) STANDARD[r[IpcRequest.PARAM_1]].CopyTo(_coefficients, EMPTY); r.Ok(); break;
            case GET_STANDARD: r.Ok(_Pack(STANDARD[Math.Min(r[IpcRequest.PARAM_1], LAST_STANDARD)])); break;
            case SET_ALPHA: _alpha = r[IpcRequest.PARAM_1]; r.Ok(); break;
            case GET_ALPHA: r.Ok(_alpha); break;
            case GET_DITHER_WEIGHTS: r.Ok(new uint[BYTE_BITS]); break;
            case START: _Convert(); _end.Signal(); r.Ok(); break;
            case STOP: r.Ok(); break;
            case IS_BUSY: r.Ok(EMPTY); break;
            case SET_PACKAGE:
                _inputFormat = Mask(r[IpcRequest.PARAM_1], BYTE_MASK); _outputFormat = Extract(r[IpcRequest.PARAM_1], BYTE_BITS, BYTE_MASK); _rotation = Extract(r[IpcRequest.PARAM_1], HALF_BITS, BYTE_MASK); _blockAlignment = ShiftRight(r[IpcRequest.PARAM_1], ALPHA_SHIFT);
                _width = Mask(r[IpcRequest.PARAM_2], HALF_MASK); _lines = ShiftRight(r[IpcRequest.PARAM_2], HALF_BITS);
                if (Mask(r[IpcRequest.PARAM_3], BYTE_MASK) < STANDARD_COUNT) STANDARD[Mask(r[IpcRequest.PARAM_3], BYTE_MASK)].CopyTo(_coefficients, EMPTY);
                _alpha = Extract(r[IpcRequest.PARAM_3], HALF_BITS, HALF_MASK);
                r.Ok();
                break;
            case PING or INITIALIZE or FINALIZE: r.Ok(); break;
            default: Unknown(r); break;
        }
    }

    private static (uint, uint, uint, uint) _Transfer(IpcRequest r) => (r[IpcRequest.PARAM_1], r[IpcRequest.PARAM_2], Mask(r[IpcRequest.PARAM_3], HALF_MASK), Mask(r[IpcRequest.PARAM_4], HALF_MASK));

    private static uint[] _Pack(short[] c) => [.. Enumerable.Range(0, STANDARD_COUNT).Select(i => Combine((ushort)c[HALF_WORDS * i], ShiftLeft((uint)(ushort)c[HALF_WORDS * i + 1], HALF_BITS)))];

    private static byte[] _Gather((uint Address, uint Size, uint Unit, uint Gap) t)
    {
        var data = new byte[t.Size];
        _TransferBlocks(t.Address, t.Unit, t.Gap, data.Length,
            (address, offset, count) => M.Span(address, count).CopyTo(data.AsSpan(offset)));
        return data;
    }

    private static void _Scatter((uint Address, uint Size, uint Unit, uint Gap) t, byte[] data)
    {
        var size = (int)Math.Min(t.Size, (uint)data.Length);
        _TransferBlocks(t.Address, t.Unit, t.Gap, size,
            (address, offset, count) => data.AsSpan(offset, count).CopyTo(M.Span(address, count)));
    }

    private static void _TransferBlocks(uint address, uint unit, uint gap, int size, Action<uint, int, int> copy)
    {
        if (size == 0) return;

        var step = unit == 0 ? size : (int)unit;
        IndexRange.Apply((size - 1) / step + 1, block =>
        {
            var offset = block * step;
            copy(address + (uint)block * ((uint)step + gap), offset, Math.Min(step, size - offset));
        });
    }

    private const int YUYV = 4, TILED = 1, RGB_BYTES = 3, RGBA_BYTES = 4, TILE_EDGE = 8;
    private const int FIRST_CAPTURE = 20, SECOND_CAPTURE = 60;

    private static int _Morton(int x, int y)
    {
        const int low = 1, middle = 2, high = 4, finalShift = 3;
        var xBits = Combine(Combine(Mask(x, low), ShiftLeft(Mask(x, middle), low)), ShiftLeft(Mask(x, high), middle));
        var yBits = Combine(Combine(ShiftLeft(Mask(y, low), low), ShiftLeft(Mask(y, middle), middle)), ShiftLeft(Mask(y, high), finalShift));
        return Combine(xBits, yBits);
    }

    private void _Convert()
    {
        int w = (int)_width, h = (int)_lines;
        if (w <= 0 || h <= 0 || _out.Size == 0) return;

        ScreenComposition.MovieFrame(Gpu.Pica.Frame);
        if (TRACE && _traced++ % TRACE_LIMIT == 0)
            Runtime.Log(string.Format(TRANSFER_TRACE, w, h, _inputFormat, _outputFormat, _rotation, _blockAlignment, _y.Address, _y.Size, _y.Unit, _y.Gap, _out.Address, _out.Size, _out.Unit, _out.Gap));
        byte[] ys, us = [], vs = [];
        var wide = _inputFormat is HALF_WORDS or PLANE_INDEX;
        if (_inputFormat == YUYV) ys = _Gather(_yuyv);
        else { ys = _Gather(_y); us = _Gather(_u); vs = _Gather(_v); }

        var half420 = _inputFormat is ENABLED or PLANE_INDEX;
        if (TRACE && _traced is FIRST_CAPTURE or SECOND_CAPTURE && _inputFormat != YUYV)
        {
            File.WriteAllBytes(string.Format(LUMA_FILE, _traced), [.. System.Text.Encoding.ASCII.GetBytes(string.Format(MONO_HEADER, w, h)), .. ys.AsSpan(EMPTY, Math.Min(ys.Length, w * h))]);
            var cw = w / HALF_WORDS; var ch = half420 ? h / HALF_WORDS : h;
            File.WriteAllBytes(string.Format(CHROMA_FILE, _traced), [.. System.Text.Encoding.ASCII.GetBytes(string.Format(MONO_HEADER, cw, ch)), .. us.AsSpan(EMPTY, Math.Min(us.Length, cw * ch))]);
        }

        var bpp = _outputFormat switch { 0 => STANDARD_COUNT, ENABLED => PLANE_INDEX, _ => HALF_WORDS };
        var output = new byte[(long)w * h * bpp];
        _ConvertPixels(w, h, bpp, wide, half420, output, ys, us, vs);
        _TraceOutput(output, w, h);
        _Scatter(_out, output);
    }

    private void _Color(byte[] output, int offset, int y, int u, int v)
    {
        const int rv = 1, gv = 2, gu = 3, bu = 4, redBias = 5, greenBias = 6, blueBias = 7;
        const int scale = 3, rounding = 0x18, fractionalBits = 5;
        static byte Channel(int value) => (byte)Math.Clamp(ShiftRight(value, fractionalBits), EMPTY, CHANNEL_MAX);
        var c = _coefficients;
        var cy = c[0] * y;
        var red = Channel(ShiftRight(cy + c[rv] * v, scale) + c[redBias] + rounding);
        var green = Channel(ShiftRight(cy - c[gv] * v - c[gu] * u, scale) + c[greenBias] + rounding);
        var blue = Channel(ShiftRight(cy + c[bu] * u, scale) + c[blueBias] - rounding);
        _WritePixel(output.AsSpan(offset), red, green, blue);
    }

    private void _WritePixel(Span<byte> pixel, byte red, byte green, byte blue)
    {
        const int rgba = 0, rgb = 1, rgba5551 = 2, second = 1, third = 2, fourth = 3;
        const int discard = 3, discardGreen = 2, alphaBits = 1;
        if (_outputFormat == rgba)
        {
            pixel[0] = (byte)_alpha;
            pixel[second] = blue;
            pixel[third] = green;
            pixel[fourth] = red;
            return;
        }

        if (_outputFormat == rgb)
        {
            pixel[0] = blue;
            pixel[second] = green;
            pixel[third] = red;
            return;
        }

        var r = ShiftLeft(ShiftRight(red, discard), RED_SHIFT);
        var b = ShiftRight(blue, discard);
        var packed = _outputFormat == rgba5551
            ? Combine(Combine(r, ShiftLeft(ShiftRight(green, discard), GREEN_BITS)), Combine(ShiftLeft(b, alphaBits), _alpha != 0 ? ENABLED : EMPTY))
            : Combine(Combine(r, ShiftLeft(ShiftRight(green, discardGreen), RED_BITS)), b);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(pixel, (ushort)packed);
    }

    private void _TraceOutput(byte[] output, int w, int h)
    {
        if (!TRACE || _traced is not (FIRST_CAPTURE or SECOND_CAPTURE) || _blockAlignment != TILED || _outputFormat != ENABLED) return;

        var rgba = new byte[w * h * STANDARD_COUNT];
        Gpu.PicaTexture.Decode(output, ENABLED, w, h, rgba);
        var ppm = new byte[w * h * PLANE_INDEX];
        IndexRange.Apply(w * h, i =>
        {
            var gl = (h - 1 - i / w) * w + i % w;
            rgba.AsSpan(gl * RGBA_BYTES, RGB_BYTES).CopyTo(ppm.AsSpan(i * RGB_BYTES));
        });

        File.WriteAllBytes(string.Format(RGB_FILE, _traced), [.. System.Text.Encoding.ASCII.GetBytes(string.Format(COLOR_HEADER, w, h)), .. ppm]);
    }

    private void _ConvertPixels(int w, int h, int bpp, bool wide, bool half420,
        byte[] output, byte[] ys, byte[] us, byte[] vs)
    {
        static int Sample(byte[] plane, int offset) => offset < plane.Length ? plane[offset] : EMPTY;
        int Offset(int index) => wide ? index * HALF_WORDS + 1 : index;

        void ConvertPixel(int index)
        {
            int x = index % w, y = index / w;
            int Y, U, V;
            if (_inputFormat == YUYV)
            {
                var p = (y * w + Without(x, ENABLED)) * HALF_WORDS;
                Y = Sample(ys, p + Mask(x, ENABLED) * HALF_WORDS);
                U = Sample(ys, p + 1);
                V = Sample(ys, p + PLANE_INDEX);
            }
            else
            {
                Y = Sample(ys, Offset(index));
                var ci = (half420 ? y / HALF_WORDS : y) * (w / HALF_WORDS) + x / HALF_WORDS;
                U = Sample(us, Offset(ci));
                V = Sample(vs, Offset(ci));
            }

            var pixel = _blockAlignment == TILED
                ? y / TILE_EDGE * w * TILE_EDGE + x / TILE_EDGE * TILE_PIXELS + _Morton(x, y)
                : index;
            _Color(output, pixel * bpp, Y, U, V);
        }

        IndexRange.Apply(w * h, ConvertPixel);
    }
}

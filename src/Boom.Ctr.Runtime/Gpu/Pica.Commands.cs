using static BitHelper;
using System.Runtime.InteropServices;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private struct CommandBuffers(uint address, uint words) : IWork
    {
        private int _jumps;

        public bool Step()
        {
            var packets = new Packets(address, words);
            WorkBatch.Run(ref packets, words);
            if (_jumpChannel < 0) return false;

            var channel = _jumpChannel;
            _jumpChannel = NO_JUMP;
            var pa = ShiftLeft(REGS[COMMAND_ADDRESS + channel], ADDRESS_SHIFT);
            var bytes = ShiftLeft(REGS[COMMAND_SIZE + channel], ADDRESS_SHIFT);
            var va = ToVirtual(pa);
            if (M.Region(va).Size == 0 || bytes == 0 || ++_jumps > JUMP_LIMIT)
            {
                Warn(string.Format(JUMP_ERROR, pa, bytes));
                return false;
            }

            address = va;
            words = bytes / WORD_BYTES;
            return true;
        }
    }

    private struct Packets(uint address, uint words) : IWork
    {
        private uint _cursor;

        public bool Step()
        {
            if (_cursor + 1 >= words) return false;

            var i = _cursor;
            var value = M.R32(address + i * WORD_BYTES);
            var header = M.R32(address + i * WORD_BYTES + WORD_BYTES);
            i += PACKET_HEADER;
            var id = Mask(header, REGISTER_MASK);
            var mask = Extract(header, BYTE_MASK_SHIFT, NIBBLE);
            var extra = Extract(header, EXTRA_SHIFT, BYTE_MASK);
            var consecutive = ShiftRight(header, HIGH_BIT) != 0;
            _Write(id, value, mask);
            var values = new Parameters(address, i, id, mask, consecutive);
            WorkBatch.Run(ref values, Math.Min(extra, words - i));
            _cursor = values.Cursor;
            if (HasAny(_cursor, ALIGNMENT)) _cursor++;
            return _jumpChannel < 0;
        }
    }

    private struct Parameters(uint address, uint start, uint id, uint mask, bool consecutive) : IWork
    {
        public uint Cursor = start;

        public bool Step()
        {
            if (_jumpChannel >= 0) return false;

            if (consecutive) id++;
            _Write(Mask(id, REGISTER_MASK), M.R32(address + Cursor * WORD_BYTES), mask);
            Cursor++;
            return true;
        }
    }

    private interface IWork
    {
        bool Step();
    }

    private static class WorkBatch
    {
        private const int PARTS = 2, LEAF = 1;

        internal static bool Run<T>(ref T work, uint limit) where T : struct, IWork
        {
            if (limit == 0) return true;

            if (limit == LEAF) return work.Step();

            var left = limit / PARTS;
            return Run(ref work, left) && Run(ref work, limit - left);
        }
    }

    private const int COMMAND_ADDRESS = 0x23A, COMMAND_SIZE = 0x238, ADDRESS_SHIFT = 3, PACKET_HEADER = 2;
    private const int BYTE_MASK_SHIFT = 16, EXTRA_SHIFT = 20, ALIGNMENT = 1, REGISTER_MASK = 0x3FF;
    private const int MAX_DUMPS = 6;
    private const uint MAX_DUMP_WORDS = 20000u;
    private const int NO_JUMP = -1, MASK_LOW = 1;
    private const uint LOW_BYTE = 0xFFu;
    private const int MASK_MID_LOW = 2;
    private const uint MID_LOW_BYTE = 0xFF00u;
    private const int MASK_MID_HIGH = 4;
    private const uint MID_HIGH_BYTE = 0xFF0000u;
    private const int MASK_HIGH = 8;
    private const uint HIGH_BYTE = 0xFF000000u;
    private const int JUMP_B = 0x23D, JUMP_A = 0x23C, DRAW_ARRAYS = 0x22E, DRAW_ELEMENTS = 0x22F;
    private const int DEFAULT_INDEX = 0x232, DEFAULT_W = 0x233, DEFAULT_Z = 0x234, DEFAULT_Y = 0x235;
    private const int UNIFORM_START = 0x2C1, UNIFORM_END = 0x2C8, LIGHTING_START = 0x1C8;
    private const int LIGHTING_END = 0x1CF, CODE_START = 0x2CC, CODE_END = 0x2D3, CODE_SELECTOR = 0x2CB;
    private const uint CODE_MASK = 0xFFFu;
    private const int SWIZZLE_START = 0x2D6, SWIZZLE_END = 0x2DD, SWIZZLE_SELECTOR = 0x2D5;
    private const uint SWIZZLE_MASK = 0x7Fu;
    private const int IMMEDIATE_INDEX = 0xF, NIBBLE = 0xF, W = 3, HALF_BITS = 16, Y = 1, HALF_MASK = 0xFFFF;
    private const int BYTE_BITS = 8, PACKED_BITS = 24, Z = 2, PACKED_MASK = 0xFFFFFF, MAX_SELECT_LOGS = 40;
    private const int HIGH_BIT = 31, MAX_DATA_LOGS = 120, CLEAR = 0, VEC_SIZE = 4, UNIFORM_SELECT = 0x2C0;
    private const uint UNIFORM_MASK = 0xFFu;
    private const int BYTE_MASK = 0xFF;

    private const string JUMP_ERROR = "command buffer jump to 0x{0:X8}+0x{1:X} not followed";
    private const string DUMP_FILE = "cmdlist_{0}_{1}.txt";
    private const string DUMP_HEADER = "0x{0:X8} {1} words\n";
    private const string LINE_BREAK = "\n";
    private const string HEX_WORD = "X8";
    private const string IMMEDIATE_ERROR = "immediate-mode vertices are not supported";
    private const string UNIFORM_LOG = "[pica] uniform select 0x{0:X8} mask {1:X}";
    private const string DATA_LOG = "[pica]   uniform data reg 0x{0:X3} 0x{1:X8}";

    private const int JUMP_LIMIT = 100000;

    private static void _Run(uint address, uint words)
    {
        if (DUMP_FROM > 0 && Frame >= DUMP_FROM && _dumped < MAX_DUMPS)
        {
            _dumped++;
            File.WriteAllText(string.Format(DUMP_FILE, Frame, _dumped), string.Format(DUMP_HEADER, address, words) + string.Join(LINE_BREAK, Enumerable.Range(0, (int)Math.Min(words, MAX_DUMP_WORDS)).Select(k => M.R32(address + (uint)k * WORD_BYTES).ToString(HEX_WORD))));
        }

        var batch = new CommandBuffers(address, words);
        WorkBatch.Run(ref batch, JUMP_LIMIT + 1);
    }

    private static int _jumpChannel = NO_JUMP;

    private static void _Write(uint id, uint value, uint mask)
    {
        var m = Combine(Combine(Combine(HasAny(mask, MASK_LOW) ? LOW_BYTE : CLEAR, HasAny(mask, MASK_MID_LOW) ? MID_LOW_BYTE : CLEAR), HasAny(mask, MASK_MID_HIGH) ? MID_HIGH_BYTE : CLEAR), HasAny(mask, MASK_HIGH) ? HIGH_BYTE : CLEAR);
        REGS[id] = Combine(Without(REGS[id], m), Mask(value, m));
        switch (id)
        {
            case JUMP_A or JUMP_B: _jumpChannel = (int)(id - JUMP_A); break;
            case DRAW_ARRAYS: _Draw(false); break;
            case DRAW_ELEMENTS: _Draw(true); break;
            case DEFAULT_INDEX: _defaultIndex = (int)Mask(value, NIBBLE); _defaultCounter = CLEAR; break;
            case DEFAULT_W or DEFAULT_Z or DEFAULT_Y:
                _DefaultParameter(value);
                break;
            case UNIFORM_SELECT:
                _SelectUniform(value, mask);
                break;
            case >= UNIFORM_START and <= UNIFORM_END:
                _Uniform(id, value);
                break;
            case >= LIGHTING_START and <= LIGHTING_END: PicaLighting.WriteLut(REGS, value); break;
            case >= CODE_START and <= CODE_END:
                _WriteProgram(CODE, CODE_SELECTOR, CODE_MASK, value);
                break;
            case >= SWIZZLE_START and <= SWIZZLE_END:
                _WriteProgram(SWIZZLE, SWIZZLE_SELECTOR, SWIZZLE_MASK, value);
                break;
        }
    }

    private static void _WriteProgram(uint[] data, int selector, uint mask, uint value)
    {
        var index = Mask(REGS[selector], mask);
        if (data[index] != value)
        {
            data[index] = value;
            _codeDirty = true;
        }

        REGS[selector] = Combine(Without(REGS[selector], mask), Mask(index + 1, mask));
    }

    private static void _DefaultParameter(uint value)
    {
        DEFAULT_BUFFER[_defaultCounter++] = value;
        if (_defaultCounter != DEFAULT_BUFFER.Length) return;

        _defaultCounter = CLEAR;
        if (_defaultIndex == IMMEDIATE_INDEX) { Warn(IMMEDIATE_ERROR); return; }

        _UnpackFloat24(DEFAULT_BUFFER, DEFAULTS[_defaultIndex]);
        _defaultIndex = Mask(_defaultIndex + 1, NIBBLE);
    }

    private static void _UnpackFloat24(uint[] words, Span<float> d)
    {
        d[W] = PicaShader.Float24(ShiftRight(words[0], BYTE_BITS));
        d[Z] = PicaShader.Float24(Combine(ShiftLeft(Mask(words[0], BYTE_MASK), HALF_BITS), ShiftRight(words[Y], HALF_BITS)));
        d[Y] = PicaShader.Float24(Combine(ShiftLeft(Mask(words[Y], HALF_MASK), BYTE_BITS), ShiftRight(words[Z], PACKED_BITS)));
        d[0] = PicaShader.Float24(Mask(words[Z], PACKED_MASK));
    }

    private static void _SelectUniform(uint value, uint mask)
    {
        _uniformCounter = CLEAR;
        if (TRACE_FRAME <= 0 || Frame < TRACE_FRAME || _uniLog >= MAX_SELECT_LOGS) return;

        _uniLog++;
        Runtime.Log(string.Format(UNIFORM_LOG, value, mask));
    }

    private static void _Uniform(uint id, uint value)
    {
        var f32 = ShiftRight(REGS[UNIFORM_SELECT], HIGH_BIT) != 0;
        UNIFORM_BUFFER[_uniformCounter++] = value;
        if (TRACE_FRAME > 0 && Frame >= TRACE_FRAME && _uniLog < MAX_DATA_LOGS) { _uniLog++; Runtime.Log(string.Format(DATA_LOG, id, value)); }

        if (_uniformCounter != (f32 ? UNIFORM_BUFFER.Length : DEFAULT_BUFFER.Length)) return;

        _uniformCounter = CLEAR;
        var index = (int)Mask(REGS[UNIFORM_SELECT], BYTE_MASK);
        if (index < FLOAT_VECTORS)
        {
            var u = FLOAT_UNIFORMS.AsSpan(index * VEC_SIZE, VEC_SIZE);
            if (f32)
            {
                UNIFORM_BUFFER.AsSpan().CopyTo(MemoryMarshal.Cast<float, uint>(u));
                u.Reverse();
            }
            else _UnpackFloat24(UNIFORM_BUFFER, u);
        }

        REGS[UNIFORM_SELECT] = Combine(Without(REGS[UNIFORM_SELECT], UNIFORM_MASK), (uint)Mask(index + 1, BYTE_MASK));
    }
}

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Boom.Wiiu.Gpu;

internal static partial class GfdVariants
{
    private ref struct Search(ReadOnlySpan<byte> archive, int origin, ReadOnlySpan<byte> registers, ReadOnlySpan<byte> active) : IPixelVisitor
    {
        private readonly ReadOnlySpan<byte> _archive = archive, _registers = registers, _active = active;
        private int _nearest = int.MaxValue, _offset;
        public ReadOnlySpan<byte> Result;

        public void Visit(int index)
        {
            if (_offset >= _archive.Length || _offset - origin >= _nearest) return;

            var next = _archive[_offset..].IndexOf(FILE_TAG);
            if (next < 0)
            {
                _offset = _archive.Length;
                return;
            }

            var position = _offset + next;
            _offset = position + WORD;
            int distance = Math.Abs(position - origin);
            if (distance >= _nearest) return;

            var candidate = _Code(_archive[position..], _registers, _active);
            if (candidate.IsEmpty) return;

            _nearest = distance;
            Result = candidate;
        }
    }

    private const int HEADER = 32, TYPE = 16, SIZE = 20, REGISTERS = 0xA4, WORD = sizeof(uint);
    private const int FILE_HEADER = 7, PIXEL_HEADER = 6, PIXEL_CODE = 7, SLOT = 8, TOLERANCE = 8;
    private const int VS_INPUTS = 16, PS_INPUTS = 4, SINGLE = 1, MESH = 4, EXPENSIVE_WORDS = 256;
    private const int MAX_WORDS = 4096, MAX_FILES = 512, START = 0, DATA = HEADER * 2, VERSION = WORD * 2;
    private static readonly byte[] FILE_TAG = "Gfx2"u8.ToArray(), BLOCK_TAG = "BLK{"u8.ToArray();

    internal static bool Eligible(ShaderPair pair) =>
        pair.VsRegs.Length > VS_INPUTS && pair.PsRegs.Length == REGISTERS / WORD &&
        pair.VsCode.Length <= MAX_WORDS && pair.PsCode.Length <= MAX_WORDS &&
        (pair.VsRegs[VS_INPUTS] == SINGLE && pair.PsRegs[PS_INPUTS] == SINGLE && pair.PsCode.Length >= EXPENSIVE_WORDS ||
        pair.PsRegs[PS_INPUTS] >= MESH && pair.VsCode.Length >= EXPENSIVE_WORDS);

    private static int _Read(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadInt32BigEndian(bytes[offset..]);

    private static bool _Block(ReadOnlySpan<byte> bytes, int type) =>
        bytes.Length >= HEADER && bytes.StartsWith(BLOCK_TAG) && _Read(bytes, WORD) == HEADER && _Read(bytes, TYPE) == type;

    private static ReadOnlySpan<byte> _Code(ReadOnlySpan<byte> file, scoped ReadOnlySpan<byte> registers, scoped ReadOnlySpan<byte> active)
    {
        if (file.Length < DATA || _Read(file, WORD) != HEADER || _Read(file, VERSION) != FILE_HEADER ||
            !_Block(file[HEADER..], PIXEL_HEADER)) return default;

        var data = file[DATA..];
        var length = _Read(file, HEADER + SIZE);
        if (length < REGISTERS + WORD || length > data.Length || !_Block(data[length..], PIXEL_CODE)) return default;

        var size = _Read(data, length + SIZE);
        if (size <= 0 || size > MAX_WORDS * WORD || size > data.Length - length - HEADER || size % SLOT != 0 || _Read(data, REGISTERS) != size ||
            Math.Abs(active.Length - size) > active.Length / TOLERANCE) return default;

        if (!data[WORD..REGISTERS].SequenceEqual(registers[WORD..])) return default;

        var code = data.Slice(length + HEADER, size);
        return code.SequenceEqual(active) ? default : code;
    }

    internal static uint[]? Nearest(ReadOnlySpan<byte> archive, int origin, ShaderPair active)
    {
        if (active.PsRegs.Length != REGISTERS / WORD || active.PsCode.Length > MAX_WORDS) return null;

        var code = MemoryMarshal.AsBytes(active.PsCode.AsSpan());
        if (code.IsEmpty || code.Length % SLOT != 0 || origin < HEADER || origin > archive.Length - code.Length) return null;

        var block = archive[(origin - HEADER)..];
        if (!_Block(block, PIXEL_CODE) || _Read(block, SIZE) != code.Length || !block.Slice(HEADER, code.Length).SequenceEqual(code))
            return null;

        Span<byte> registers = stackalloc byte[REGISTERS];
        BinaryPrimitives.ReverseEndianness(active.PsRegs, MemoryMarshal.Cast<byte, uint>(registers));
        var search = new Search(archive, origin, registers, code);
        PixelTraversal.Apply(ref search, START, MAX_FILES);
        return search.Result.IsEmpty ? null : MemoryMarshal.Cast<byte, uint>(search.Result).ToArray();
    }
}

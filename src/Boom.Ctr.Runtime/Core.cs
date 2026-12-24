using static BitHelper;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Boom.Ctr;

public static unsafe class M
{
    private const int BITMAP_SHIFT = 15;
    private const int PAGE_SHIFT = 12;
    private const int BIT_INDEX_MASK = 7;
    private const uint PAGE_MASK = 0xFFFu;
    private const int UNMAPPED = 0;
    private const string DUMP_FILE = "dump_{0:X8}.bin";
    private const int COMMIT_FLAGS = 0x1000;
    private const int PAGE_READ_WRITE = 0x04;
    private const int PACKING_SHIFT = 3;
    private const int WORD_BYTES = 4;
    private const int HALFWORD_BYTES = 2;
    private const int BYTE_ACCESS = 1;
    private const int DOUBLEWORD_BYTES = 8;
    public static byte* Base { get; private set; }

    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "VirtualAlloc")]
    private static extern void* _VirtualAlloc(void* address, nuint size, uint type, uint protect);

    public static void Initialize()
    {
        if (Base != null) return;

        const ulong GUEST_ADDRESS_SPACE = 0x1_0000_0000UL;
        const uint MEM_RESERVE = 0x2000;
        Base = (byte*)_VirtualAlloc(null, nuint.CreateChecked(GUEST_ADDRESS_SPACE), MEM_RESERVE, PAGE_READ_WRITE);
        if (Base == null) throw new OutOfMemoryException("Could not reserve 4 GiB for guest memory.");
    }

    private static readonly List<(uint Start, uint Size)> REGIONS = new();
    private const int PAGE_BITMAP_BYTES = 131072;
    private static readonly byte[] PAGES = new byte[PAGE_BITMAP_BYTES];
    private static bool _PageMapped(uint a) => HasAny(PAGES[ShiftRight(a, BITMAP_SHIFT)], SignedFlag((int)Extract(a, PAGE_SHIFT, BIT_INDEX_MASK)));

    public static (uint Start, uint Size) Region(uint a)
    {
        lock (REGIONS)
            return REGIONS.FirstOrDefault(region => a >= region.Start && a < region.Start + region.Size,
                (Start: Without(a, PAGE_MASK), Size: (uint)UNMAPPED));
    }

    public static void DumpRegions()
    {
        lock (REGIONS)
            REGIONS.ForEach(region => File.WriteAllBytes(string.Format(DUMP_FILE, region.Start),
                Span(region.Start, (int)region.Size).ToArray()));
    }

    public static string ReadCString(uint a, int max)
    {
        const byte terminator = 0;
        if (max <= 0) return string.Empty;

        var bytes = new ReadOnlySpan<byte>(Base + a, max);
        var end = bytes.IndexOf(terminator);
        return System.Text.Encoding.ASCII.GetString(end < 0 ? bytes : bytes[..end]);
    }

    public static void Map(uint address, uint size)
    {
        if (_VirtualAlloc(Base + address, size, COMMIT_FLAGS, PAGE_READ_WRITE) == null)
            throw new OutOfMemoryException($"Could not commit 0x{address:X8}+0x{size:X}.");

        lock (REGIONS) REGIONS.Add((address, size));
        var firstPage = ShiftRight(address, PAGE_SHIFT);
        var endPage = ShiftRight(address + size + PAGE_MASK, PAGE_SHIFT);
        if (endPage <= firstPage) return;

        var first = ShiftRight(firstPage, PACKING_SHIFT);
        var last = ShiftRight(endPage - 1, PACKING_SHIFT);
        var firstMask = (byte)ShiftLeft(byte.MaxValue, (int)Mask(firstPage, BIT_INDEX_MASK));
        var lastMask = (byte)ShiftRight(byte.MaxValue, BIT_INDEX_MASK - (int)Mask(endPage - 1, BIT_INDEX_MASK));
        if (first == last)
        {
            Set(ref PAGES[first], (byte)Mask(firstMask, lastMask));
            return;
        }

        Set(ref PAGES[first], firstMask);
        PAGES.AsSpan((int)first + 1, (int)(last - first) - 1).Fill(byte.MaxValue);
        Set(ref PAGES[last], lastMask);
    }

    public static readonly bool CHECKED = Environment.GetEnvironmentVariable("BOOM_CHECKED") == "1";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void _Check(uint a, int size, bool write)
    {
        if (!_PageMapped(a) || !_PageMapped(a + (uint)size - 1))
            throw new InvalidOperationException($"guest {(write ? "write" : "read")} of unmapped 0x{a:X8}");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static uint R32(uint a) { if (CHECKED) _Check(a, WORD_BYTES, false); return Unsafe.ReadUnaligned<uint>(Base + a); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static uint R16(uint a) { if (CHECKED) _Check(a, HALFWORD_BYTES, false); return Unsafe.ReadUnaligned<ushort>(Base + a); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static uint R8(uint a) { if (CHECKED) _Check(a, BYTE_ACCESS, false); return Base[a]; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong R64(uint a) { if (CHECKED) _Check(a, DOUBLEWORD_BYTES, false); return Unsafe.ReadUnaligned<ulong>(Base + a); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void W32(uint a, uint v) { if (CHECKED) _Check(a, WORD_BYTES, true); Unsafe.WriteUnaligned(Base + a, v); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void W16(uint a, ushort v) { if (CHECKED) _Check(a, HALFWORD_BYTES, true); Unsafe.WriteUnaligned(Base + a, v); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void W8(uint a, byte v) { if (CHECKED) _Check(a, BYTE_ACCESS, true); Base[a] = v; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void W64(uint a, ulong v) { if (CHECKED) _Check(a, DOUBLEWORD_BYTES, true); Unsafe.WriteUnaligned(Base + a, v); }
    public static Span<byte> Span(uint a, int length) => new(Base + a, length);
    public static uint* Pointer32(uint a) => (uint*)(Base + a);
}

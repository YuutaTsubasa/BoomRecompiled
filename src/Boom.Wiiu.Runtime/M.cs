using static BitHelper;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Boom.Wiiu;

public static unsafe class M
{
    private const string NOTE_FORMAT = "[watch] {0} on {1}: {2}", FRAME_SEPARATOR = " < ";
    private const string WATCH_FORMAT = "[watch] 0x{0:X8} <- 0x{1:X8} on {2}: {3}";
    private const int PAGE_SHIFT = 16, HEX_BASE = 16, NOTE_DEPTH = 10, SKIP_FRAMES = 2, WATCH_DEPTH = 8;
    private const int WORD_BITS = 32, SINGLE_EXPONENT = 0xFF, SINGLE_MANTISSA_BITS = 23;
    private const int SINGLE_MANTISSA = 0x007FFFFF, SPECIAL_EXPONENT = 255, LOW_BIT_MASK = 1;
    private const int EXPONENT_TOP = 7, MANTISSA_DELTA = 29, FRACTION_AND_EXPONENT = 0x3FFFFFFF;
    private const int MIN_NORMAL_BIAS = 126, DOUBLE_BIAS = 1023, DOUBLE_MANTISSA_BITS = 52;
    private const int DOUBLE_EXPONENT = 0x7FF, SUBNORMAL_MAX = 896, SUBNORMAL_MIN = 874;
    private const int NORMALIZE_SHIFT = 21, DENORMAL_SHIFT_BASE = 905, CACHE_LINE = 32;
    private const int MAX_STRING = 4096, TERMINATOR = 0;
    private const string WATCH_OPTION = "--watch", NULL_TEXT = "(null)";
    private const uint WORD_ALIGNMENT = 3u, SIGN_AND_EXPONENT = 0xC0000000, SINGLE_SIGN = 0x80000000;
    private const uint SPAN_WATCH = 0xB01CB01C;
    private const ulong DOUBLE_SIGN = 0x8000000000000000ul;
    private const long DOUBLE_MANTISSA = 0x000FFFFFFFFFFFFF;

    public static byte* Base { get; private set; }

    private const uint MEM_RESERVE = 0x2000, MEM_COMMIT = 0x1000, PAGE_READ_WRITE = 0x04;

    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "VirtualAlloc")]
    private static extern void* _VirtualAlloc(void* address, nuint size, uint type, uint protect);

    public static void Initialize()
    {
        if (Base != null) return;

        const ulong GUEST_ADDRESS_SPACE = 0x1_0000_0000UL;
        Base = (byte*)_VirtualAlloc(null, nuint.CreateChecked(GUEST_ADDRESS_SPACE), MEM_RESERVE, PAGE_READ_WRITE);
        if (Base == null) throw new OutOfMemoryException("Could not reserve 4 GiB for guest memory.");
    }

    public static void Map(uint address, uint size)
    {
        if (_VirtualAlloc(Base + address, size, MEM_COMMIT, PAGE_READ_WRITE) == null)
            throw new OutOfMemoryException($"Could not commit guest memory 0x{address:X8}+0x{size:X}.");

        var first = (int)ShiftRight(address, PAGE_SHIFT);
        var last = (int)ShiftRight(address + size - 1, PAGE_SHIFT);
        if (last < first) return;

        MAPPED.AsSpan(first, last - first + 1).Fill(true);
    }

    public static readonly bool CHECKED = Environment.GetCommandLineArgs().Contains("--checked-memory");
    private static readonly bool[] MAPPED = new bool[0x10000];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte* _At(uint a)
    {
        if (CHECKED && !MAPPED[ShiftRight(a, PAGE_SHIFT)]) throw _Fault(a);

        return Base + a;
    }

    public static uint Watch = _WatchArg();
    private static uint _WatchArg()
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, WATCH_OPTION);
        return i >= 0 ? Without(Convert.ToUInt32(args[i + 1], HEX_BASE), WORD_ALIGNMENT) : uint.MaxValue;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte* _AtW(uint a, uint v)
    {
        if (CHECKED && Without(a, WORD_ALIGNMENT) == Watch) _WatchHit(a, v);
        return _At(a);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Note(string what)
    {
        var frames = new System.Diagnostics.StackTrace(SKIP_FRAMES).GetFrames().Select(f => f.GetMethod()?.Name).Where(n => n is not null).Take(NOTE_DEPTH);
        Log.Write(string.Format(NOTE_FORMAT, what, Threads.TryCurrent?.Name, string.Join(FRAME_SEPARATOR, frames)));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void _WatchHit(uint a, uint v)
    {
        var frames = new System.Diagnostics.StackTrace(SKIP_FRAMES).GetFrames().Select(f => f.GetMethod()?.Name).Where(n => n is not null).Take(WATCH_DEPTH);
        Log.Write(string.Format(WATCH_FORMAT, a, v, Threads.TryCurrent?.Name, string.Join(FRAME_SEPARATOR, frames)));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GuestException _Fault(uint a)
    {
        const string message = "access to unmapped guest memory 0x{0:X8}";
        return new GuestException(string.Format(message, a), null);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static uint R32(uint a) => BinaryPrimitives.ReverseEndianness(Unsafe.ReadUnaligned<uint>(_At(a)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ushort R16(uint a) => BinaryPrimitives.ReverseEndianness(Unsafe.ReadUnaligned<ushort>(_At(a)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static byte R8(uint a) => *_At(a);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static ulong R64(uint a) => BinaryPrimitives.ReverseEndianness(Unsafe.ReadUnaligned<ulong>(_At(a)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void W32(uint a, uint v) => Unsafe.WriteUnaligned(_AtW(a, v), BinaryPrimitives.ReverseEndianness(v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void W16(uint a, ushort v) => Unsafe.WriteUnaligned(_AtW(a, v), BinaryPrimitives.ReverseEndianness(v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void W8(uint a, byte v) => *_AtW(a, v) = v;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void W64(uint a, ulong v) => Unsafe.WriteUnaligned(_AtW(a, (uint)ShiftRight(v, WORD_BITS)), BinaryPrimitives.ReverseEndianness(v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static double RF32(uint a) => BitConverter.UInt64BitsToDouble(SingleBitsToDouble(R32(a)));

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void WF32D(uint a, double v) => W32(a, DoubleBitsToSingle(BitConverter.DoubleToUInt64Bits(v)));

    public static ulong SingleBitsToDouble(uint value)
    {
        ulong x = value;
        var exp = Extract(x, SINGLE_MANTISSA_BITS, SINGLE_EXPONENT);
        var frac = Mask(x, SINGLE_MANTISSA);
        if (exp == 0 && frac != 0)
        {
            var shift = SINGLE_MANTISSA_BITS - System.Numerics.BitOperations.Log2(frac);
            exp = (ulong)(DOUBLE_BIAS - MIN_NORMAL_BIAS - shift);
            frac = ShiftLeft(frac, shift);
            return Combine(Combine(ShiftLeft(Mask(x, SINGLE_SIGN), WORD_BITS), ShiftLeft(exp, DOUBLE_MANTISSA_BITS)),
                ShiftLeft(Mask(frac, SINGLE_MANTISSA), MANTISSA_DELTA));
        }

        const ulong extension = 0x3800000000000000UL, empty = 0;
        var high = ShiftRight(exp, EXPONENT_TOP);
        var extend = exp > 0 && exp < SPECIAL_EXPONENT ? Xor(high, LOW_BIT_MASK) : high;
        var signAndExponent = ShiftLeft(Mask(x, SIGN_AND_EXPONENT), WORD_BITS);
        var mantissa = ShiftLeft(Mask(x, FRACTION_AND_EXPONENT), MANTISSA_DELTA);
        return Combine(Combine(signAndExponent, extend != 0 ? extension : empty), mantissa);
    }

    public static uint DoubleBitsToSingle(ulong x)
    {
        var exp = (uint)Extract(x, DOUBLE_MANTISSA_BITS, DOUBLE_EXPONENT);
        if (exp > SUBNORMAL_MAX || Without(x, DOUBLE_SIGN) == 0) return (uint)Combine(Extract(x, WORD_BITS, SIGN_AND_EXPONENT), Extract(x, MANTISSA_DELTA, FRACTION_AND_EXPONENT));

        if (exp >= SUBNORMAL_MIN)
        {
            var t = (uint)Combine(SINGLE_SIGN, ShiftRight(Mask(x, DOUBLE_MANTISSA), NORMALIZE_SHIFT));
            t = ShiftRight(t, (int)(DENORMAL_SHIFT_BASE - exp));
            return Combine(t, (uint)Extract(x, WORD_BITS, SINGLE_SIGN));
        }

        return (uint)Combine(Extract(x, WORD_BITS, SIGN_AND_EXPONENT), Extract(x, MANTISSA_DELTA, FRACTION_AND_EXPONENT));
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static double RF64(uint a) => BitConverter.UInt64BitsToDouble(R64(a));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void WF32(uint a, float v) => W32(a, BitConverter.SingleToUInt32Bits(v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void WF64(uint a, double v) => W64(a, BitConverter.DoubleToUInt64Bits(v));
    public static void Zero32(uint a) => new Span<byte>(Base + a, CACHE_LINE).Clear();

    public static Span<byte> Span(uint a, int length)
    {
        if (CHECKED && Watch >= a && Watch < a + (uint)length) _WatchHit(Watch, SPAN_WATCH);
        return new(Base + a, length);
    }
    public static uint* Pointer32(uint a) => (uint*)(Base + a);

    public static string ReadCString(uint a, int max = MAX_STRING)
    {
        if (a == 0) return NULL_TEXT;

        if (max <= 0) return string.Empty;

        var bytes = new ReadOnlySpan<byte>(Base + a, max);
        var end = bytes.IndexOf((byte)TERMINATOR);
        return System.Text.Encoding.UTF8.GetString(end < 0 ? bytes : bytes[..end]);
    }

    public static void WriteCString(uint a, string s)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(s);
        bytes.CopyTo(Span(a, bytes.Length));
        Base[a + (uint)bytes.Length] = TERMINATOR;
    }
}

using static BitHelper;
using System.Runtime.CompilerServices;

namespace Boom.Ctr;

[InlineArray(32)]
public struct SingleRegisters { private uint _e; }

public sealed class Cpu
{
    private const int RETURN_CAPACITY = 4096;
    private const int REGISTER_2 = 2;
    private const int WORD_BITS = 32;
    private const int REGISTER_1 = 1;
    private const int REGISTER_3 = 3;
    private const int REGISTER_4 = 4;
    private const int REGISTER_5 = 5;
    private const int REGISTER_6 = 6;
    private const int REGISTER_7 = 7;
    private const int REGISTER_8 = 8;
    private const int REGISTER_9 = 9;
    private const int REGISTER_10 = 10;
    private const int REGISTER_11 = 11;
    private const int REGISTER_12 = 12;
    private const int STACK_POINTER = 13;
    private const int LINK_REGISTER = 14;
    private const int FIRST_REGISTER = 0;
    private const string FIELD_SEPARATOR = " ";
    private const int PROGRAM_COUNTER = 15;
    private const string REGISTER_TEXT = "r{0}={1:X8}";
    private const string FLAGS_TEXT = " npc={0:X8} nzcv={1:X}";
    public uint R0;
    public uint R1;
    public uint R2;
    public uint R3;
    public uint R4;
    public uint R5;
    public uint R6;
    public uint R7;
    public uint R8;
    public uint R9;
    public uint R10;
    public uint R11;
    public uint R12;
    public uint R13;
    public uint R14;

    public bool N, Z, C, V, Q;
    public uint GE;
    public uint Npc;
    public SingleRegisters S;
    public uint Fpscr;
    public uint Tls;
    public uint ExclusiveAddress, ExclusiveValue;
    public bool Exclusive;

    private readonly uint[] _returns = new uint[RETURN_CAPACITY];
    private int _returnDepth;
    public int ReturnDepth => _returnDepth;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void PushReturn(uint address)
    {
        if (address == CrystalVisibility.PERSPECTIVE_RETURN && _returnDepth > 0 && _returnDepth <= _returns.Length)
            CrystalVisibility.Adjust(this, _returns[_returnDepth - 1]);

        if (_returnDepth < _returns.Length) _returns[_returnDepth] = address;
        _returnDepth++;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void PopReturn() => _returnDepth--;

    public bool OuterFrameExpects(uint address) => _Expects(address, _returnDepth);

    internal bool CallerExpects(uint address) => _Expects(address, _returnDepth - 1);

    private bool _Expects(uint address, int depth)
    {
        var count = Math.Min(depth, _returns.Length);
        return count > 0 && _returns.AsSpan()[..count].Contains(address);
    }

    private const int SINGLES_PER_DOUBLE = 2;
    public ulong D(int n) => Combine(ShiftLeft((ulong)S[n * SINGLES_PER_DOUBLE + 1], WORD_BITS), S[n * SINGLES_PER_DOUBLE]);
    public void SetD(int n, ulong v) { S[n * SINGLES_PER_DOUBLE] = (uint)v; S[n * SINGLES_PER_DOUBLE + 1] = (uint)ShiftRight(v, WORD_BITS); }
    public float Fs(int n) => BitConverter.UInt32BitsToSingle(S[n]);
    public void SetFs(int n, float v) => S[n] = BitConverter.SingleToUInt32Bits(v);
    public double Fd(int n) => BitConverter.UInt64BitsToDouble(D(n));
    public void SetFd(int n, double v) => SetD(n, BitConverter.DoubleToUInt64Bits(v));

    public uint GetR(int n) => n switch
    {
        0 => R0,
        REGISTER_1 => R1,
        REGISTER_2 => R2,
        REGISTER_3 => R3,
        REGISTER_4 => R4,
        REGISTER_5 => R5,
        REGISTER_6 => R6,
        REGISTER_7 => R7,
        REGISTER_8 => R8,
        REGISTER_9 => R9,
        REGISTER_10 => R10,
        REGISTER_11 => R11,
        REGISTER_12 => R12,
        STACK_POINTER => R13,
        LINK_REGISTER => R14,
        _ => FIRST_REGISTER,
    };

    public string Dump()
    {
        const int negative = 8, zeroFlag = 4, carry = 2, overflow = 1, clear = 0;
        var flags = Combine(Combine(N ? negative : clear, Z ? zeroFlag : clear), Combine(C ? carry : clear, V ? overflow : clear));
        var registers = Enumerable.Range(0, PROGRAM_COUNTER).Select(i => string.Format(REGISTER_TEXT, i, GetR(i)));
        return string.Join(FIELD_SEPARATOR, registers) + string.Format(FLAGS_TEXT, Npc, flags);
    }
}

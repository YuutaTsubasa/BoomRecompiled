namespace Boom.Wiiu;

public sealed class Cpu
{
    private enum GeneralRegister
    {
        R0, R1, R2, R3, R4, R5, R6, R7,
        R8, R9, R10, R11, R12, R13, R14, R15,
        R16, R17, R18, R19, R20, R21, R22, R23,
        R24, R25, R26, R27, R28, R29, R30, R31
    }

    private const string REGISTER_VALUE = "r{0}={1:X8}", STATUS = " lr={0:X8} ctr={1:X8} cr={2:X8}";
    private const string SEPARATOR = " ";
    private const int GQR_COUNT = 8, GPR_COUNT = 32;

    internal SemaphorePoll SemaphorePoll;
    internal BlockingWorkerPoll? WorkerPoll;
    public uint r0;
    public uint r1;
    public uint r2;
    public uint r3;
    public uint r4;
    public uint r5;
    public uint r6;
    public uint r7;
    public uint r8;
    public uint r9;
    public uint r10;
    public uint r11;
    public uint r12;
    public uint r13;
    public uint r14;
    public uint r15;
    public uint r16;
    public uint r17;
    public uint r18;
    public uint r19;
    public uint r20;
    public uint r21;
    public uint r22;
    public uint r23;
    public uint r24;
    public uint r25;
    public uint r26;
    public uint r27;
    public uint r28;
    public uint r29;
    public uint r30;
    public uint r31;

    public double f0;
    public double f1;
    public double f2;
    public double f3;
    public double f4;
    public double f5;
    public double f6;
    public double f7;
    public double f8;
    public double f9;
    public double f10;
    public double f11;
    public double f12;
    public double f13;
    public double f14;
    public double f15;
    public double f16;
    public double f17;
    public double f18;
    public double f19;
    public double f20;
    public double f21;
    public double f22;
    public double f23;
    public double f24;
    public double f25;
    public double f26;
    public double f27;
    public double f28;
    public double f29;
    public double f30;
    public double f31;

    public double p0;
    public double p1;
    public double p2;
    public double p3;
    public double p4;
    public double p5;
    public double p6;
    public double p7;
    public double p8;
    public double p9;
    public double p10;
    public double p11;
    public double p12;
    public double p13;
    public double p14;
    public double p15;
    public double p16;
    public double p17;
    public double p18;
    public double p19;
    public double p20;
    public double p21;
    public double p22;
    public double p23;
    public double p24;
    public double p25;
    public double p26;
    public double p27;
    public double p28;
    public double p29;
    public double p30;
    public double p31;

    public uint cr, lr, ctr, npc, msr;
    public bool ca, so, ov;
    public ulong fpscr;

    public uint Fn;
    public readonly uint[] gqr = new uint[GQR_COUNT];

    public uint reserveAddress, reserveValue;
    public bool reserved;

    public int Core;
    public uint Thread;

    public uint GetGpr(int n) => (GeneralRegister)n switch
    {
        GeneralRegister.R0 => r0,
        GeneralRegister.R1 => r1,
        GeneralRegister.R2 => r2,
        GeneralRegister.R3 => r3,
        GeneralRegister.R4 => r4,
        GeneralRegister.R5 => r5,
        GeneralRegister.R6 => r6,
        GeneralRegister.R7 => r7,
        GeneralRegister.R8 => r8,
        GeneralRegister.R9 => r9,
        GeneralRegister.R10 => r10,
        GeneralRegister.R11 => r11,
        GeneralRegister.R12 => r12,
        GeneralRegister.R13 => r13,
        GeneralRegister.R14 => r14,
        GeneralRegister.R15 => r15,
        GeneralRegister.R16 => r16,
        GeneralRegister.R17 => r17,
        GeneralRegister.R18 => r18,
        GeneralRegister.R19 => r19,
        GeneralRegister.R20 => r20,
        GeneralRegister.R21 => r21,
        GeneralRegister.R22 => r22,
        GeneralRegister.R23 => r23,
        GeneralRegister.R24 => r24,
        GeneralRegister.R25 => r25,
        GeneralRegister.R26 => r26,
        GeneralRegister.R27 => r27,
        GeneralRegister.R28 => r28,
        GeneralRegister.R29 => r29,
        GeneralRegister.R30 => r30,
        GeneralRegister.R31 => r31,
        _ => throw new ArgumentOutOfRangeException(nameof(n)),
    };

    public string Dump() =>
        string.Join(SEPARATOR, Enumerable.Range(0, GPR_COUNT).Select(i => string.Format(REGISTER_VALUE, i, GetGpr(i))))
        + string.Format(STATUS, lr, ctr, cr);
}

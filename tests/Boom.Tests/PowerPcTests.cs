using Boom.Formats.Wiiu;
using Boom.Ppc;
using static System.Buffers.Binary.BinaryPrimitives;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class PowerPcTests
{
    private const uint START = 0x10000;
    private const uint FMADD = 0xFC00003A, FMADDS = 0xEC00003A, PS_MADD = 0x1000003A, PS_MADDS0 = 0x1000001C;
    private const uint FMSUB = 0xFC000038, FNMADD = 0xFC00003E, FNMSUB = 0xFC00003C;
    private const string FUSED_CALL = "Ppc.FusedMultiplyAdd(";
    private const double UNIT = 1d, MIN_NORMAL_SINGLE = 1.17549435E-38f;
    private static readonly double[] OPERANDS =
    [
        0d, -0d, UNIT, -UNIT, float.BitIncrement(1f), -float.MaxValue, float.MaxValue,
        MIN_NORMAL_SINGLE, -MIN_NORMAL_SINGLE, float.Epsilon, double.Epsilon, double.MaxValue,
        double.BitIncrement(UNIT), double.BitDecrement(UNIT), double.PositiveInfinity, double.NegativeInfinity, double.NaN
    ];

    internal static void FusedOperations()
    {
        var image = _Image();
        uint[] opcodes = [FMADD, FMADDS, PS_MADD, PS_MADDS0, FMSUB, FNMADD, FNMSUB];
        Array.ForEach(opcodes, opcode => Equal(true, _Decode(image, opcode).Code.Contains(FUSED_CALL), opcode));
    }

    internal static void FusedResults()
    {
        var cases = from left in OPERANDS
                    from right in OPERANDS
                    from addend in OPERANDS
                    select (left, right, addend);
        Array.ForEach(cases.ToArray(), item =>
        {
            var (left, right, addend) = item;
            var expected = Math.FusedMultiplyAdd(left, right, addend);
            var actual = Boom.Wiiu.Ppc.FusedMultiplyAdd(left, right, addend);
            Equal(BitConverter.DoubleToUInt64Bits(expected), BitConverter.DoubleToUInt64Bits(actual), item);
        });
    }

    private static RpxImage _Image(int functions = 0, params string[] functionNames)
    {
        const uint magic = 0x7F454C46, dataBase = 0x10000000;
        const int elfClass = 4, encoding = 5, elf32 = 1, bigEndian = 2, entry = 0x18, table = 0x20;
        const int stride = 0x2E, count = 0x30, names = 0x32;
        const int headerBytes = 52, sectionBytes = 40, sections = 5, stringIndex = 3;
        const int text = headerBytes + sectionBytes, data = text + sectionBytes, strings = data + sectionBytes;
        const int payload = headerBytes + sections * sectionBytes, word = sizeof(uint);
        const int progbits = 1, nobits = 8, strtab = 3, execute = 6, writable = 3;
        const int type = 4, flags = 8, address = 12, offset = 16, size = 20;
        const int symbols = strings + sectionBytes, recordSize = 16, symbolTable = 2, link = 24;
        const int symbolAddress = 4, symbolSize = 8, symbolInfo = 12, functionType = 2, minimum = 1;
        int bytes = Math.Max(minimum, functions) * word;
        const char nul = '\0';
        var stringsData = System.Text.Encoding.ASCII.GetBytes(nul + string.Join(nul, functionNames) + nul);
        int records = payload + bytes + (stringsData.Length + word - 1) / word * word;
        var elf = new byte[records + functions * recordSize];
        void Put(int pos, uint value) => WriteUInt32BigEndian(elf.AsSpan(pos), value);

        const int signature = 0, terminatorSize = 1;
        Put(signature, magic);
        elf[elfClass] = elf32;
        elf[encoding] = bigEndian;
        Put(entry, START);
        Put(table, headerBytes);
        WriteUInt16BigEndian(elf.AsSpan(stride), sectionBytes);
        WriteUInt16BigEndian(elf.AsSpan(count), sections);
        WriteUInt16BigEndian(elf.AsSpan(names), stringIndex);

        Put(text + type, progbits);
        Put(text + flags, execute);
        Put(text + address, START);
        Put(text + offset, payload);
        Put(text + size, (uint)bytes);
        Put(data + type, nobits);
        Put(data + flags, writable);
        Put(data + address, dataBase);
        Put(data + size, word);
        Put(strings + type, strtab);
        Put(strings + offset, (uint)(payload + bytes));
        Put(strings + size, (uint)stringsData.Length);
        stringsData.CopyTo(elf, payload + bytes);
        Put(symbols + type, symbolTable);
        Put(symbols + link, stringIndex);
        Put(symbols + offset, (uint)records);
        Put(symbols + size, (uint)(functions * recordSize));
        const int first = 0;
        uint nameOffset = terminatorSize;
        const uint returnInstruction = 0x4E800020;
        Array.ForEach(Enumerable.Range(first, functions).ToArray(), i =>
        {
            int pos = records + i * recordSize;
            if (i < functionNames.Length)
            {
                Put(pos, nameOffset);
                nameOffset += (uint)functionNames[i].Length + terminatorSize;
            }

            Put(pos + symbolAddress, START + (uint)(i * word));
            Put(pos + symbolSize, word);
            elf[pos + symbolInfo] = functionType;
            Put(payload + i * word, returnInstruction);
        });
        return new RpxImage(new Rpl(elf));
    }

    internal static void NonlocalReturn()
    {
        const int count = 6, first = 0, second = 1, third = 2, fourth = 3, save = 4, restore = 5;
        const uint word = sizeof(uint), result = 42, synthetic = 0;
        const string callerName = "caller", setName = "setjmp", jumpName = "longjmp";
        const string link = "c.lr = 0x{0:X}u;", resumed = "c.r3 != 0", fallthrough = "c.r3 = 1;";
        const string snapshot = "c.r12 = c.lr; c.r3 = 0;", unwind = "c.lr = c.r12; c.r3 = 42;";
        const string header = "using Boom.Wiiu; public static class Sample {\n", footer = "}";
        var program = new PpcProgram(_Image(count, callerName, string.Empty, string.Empty, string.Empty, setName, jumpName));
        var caller = program.Functions[first] with { End = START + save * word };
        var set = program.Functions[save];
        var jump = program.Functions[restore];
        var code = program.Insns;
        code[first] = new(START, synthetic, string.Format(link, START + word), PpcFlow.Call, set.Start);
        code[second] = new(START + word, synthetic, string.Empty, PpcFlow.Return, Condition: resumed);
        code[third] = new(START + third * word, synthetic, string.Format(link, START + fourth * word), PpcFlow.Call, jump.Start);
        code[fourth] = new(START + fourth * word, synthetic, fallthrough, PpcFlow.Return);
        code[save] = new(set.Start, synthetic, snapshot, PpcFlow.Return);
        code[restore] = new(jump.Start, synthetic, unwind, PpcFlow.Return);

        var emitter = new PpcEmitter(program);
        var source = header + emitter.EmitFunction(caller) + emitter.EmitFunction(set) + emitter.EmitFunction(jump) + footer;
        var cpu = new Wiiu.Cpu { r1 = START };
        _CompileCaller(source)(cpu);
        Equal(result, cpu.r3);
        var signal = new Wiiu.GuestLongJump(cpu);
        Equal(false, signal.Targets(cpu, START - word, cpu.lr));
        Equal(false, signal.Targets(cpu, START, cpu.lr + word));
        Equal(false, signal.Targets(new Wiiu.Cpu { r1 = START, lr = cpu.lr }, START, cpu.lr));
    }

    private static Action<Wiiu.Cpu> _CompileCaller(string source)
    {
        const string part = "Boom.Part000", name = "JumpTest", sample = "Sample", project = ".csproj", dll = ".dll";
        const string functions = "Functions_000.cs", entry = "Program.cs", table = "Table.cs", main = "return 0;";
        const string items = """<Project><ItemGroup><Compile Include="../Functions_000.cs"/></ItemGroup></Project>""";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var folder = root.CreateSubdirectory(part);
            File.WriteAllText(Path.Combine(folder.FullName, part + project), items);
            File.WriteAllText(Path.Combine(root.FullName, functions), source);
            File.WriteAllText(Path.Combine(root.FullName, entry), main);
            File.WriteAllText(Path.Combine(root.FullName, table), string.Empty);
            Compiler.GameCompiler.Compile(root.FullName, root.FullName, name);
            var assembly = System.Reflection.Assembly.Load(File.ReadAllBytes(Path.Combine(root.FullName, part + dll)));
            return assembly.GetType(sample)!.GetMethod(PpcEmitter.Name(START))!.CreateDelegate<Action<Wiiu.Cpu>>();
        }
        finally { root.Delete(true); }
    }

    internal static void HudAttackReset()
    {
        const int count = 3, hud = 0, other = 1, reset = 2, word = sizeof(uint);
        const uint call = 0x48000001;
        const string controls = "HUD_Enable_GameplayControls__14BRB_HUDManagerFb", idle = "ForceIdle__15CBrbAICompanionFv";
        const string guard = "if (!Runtime.KeepKnucklesAttack(c.r3, c.lr))";
        var image = _Image(count, controls, string.Empty, idle);
        WriteUInt32BigEndian(image.Code, call + reset * word);
        WriteUInt32BigEndian(image.Code.AsSpan(word), call + word);
        var program = new PpcProgram(image);
        var direct = new PpcEmitter(program);
        Equal(true, direct.EmitFunction(program.Functions[hud]).Contains(guard));
        Equal(true, new PpcEmitter(program, true).EmitFunction(program.Functions[hud]).Contains(guard));
        Equal(false, direct.EmitFunction(program.Functions[other]).Contains(guard));
    }

    internal static void PartitionedCalls()
    {
        const int boundary = 32000, word = sizeof(uint), first = 0, second = 1;
        const uint jump = 0x48000000;
        const string across = "Guest.InvokeCompiled(c, 32000);", local = "F000.F_00010008(c);";
        const string direct = "F_0002F400(c);";
        var image = _Image(boundary + 1);
        WriteUInt32BigEndian(image.Code, jump + boundary * word);
        WriteUInt32BigEndian(image.Code.AsSpan(word), jump + word);
        var program = new PpcProgram(image);
        var split = new PpcEmitter(program, true);
        Equal(true, split.EmitFunction(program.Functions[first]).Contains(across));
        Equal(true, split.EmitFunction(program.Functions[second]).Contains(local));
        Equal(true, new PpcEmitter(program).EmitFunction(program.Functions[first]).Contains(direct));
    }

    private static PpcLifted _Decode(RpxImage image, uint opcode)
    {
        WriteUInt32BigEndian(image.Code, opcode);
        var instruction = PpcLifter.Lift(image, START);
        Equal(opcode, instruction.Word);
        return instruction;
    }

    internal static void RelativeAndAbsoluteBranches()
    {
        const uint relativeBack = 0x4BFFFFFC, absoluteCall = 0x48000043, destination = 0x40;
        const int instructionSize = sizeof(uint);
        var image = _Image();
        var jump = _Decode(image, relativeBack);
        Equal((PpcFlow.Jump, START - instructionSize), (jump.Flow, jump.Target));
        var call = _Decode(image, absoluteCall);
        Equal((PpcFlow.Call, destination), (call.Flow, call.Target));
        Equal(START + instructionSize, call.Next);
        Equal(false, string.IsNullOrEmpty(call.Code));
    }

    internal static void ConditionalBranches()
    {
        const uint equal = 0x41820000;
        const int word = sizeof(uint), branchSpan = ushort.MaxValue + 1;
        var image = _Image();
        Enumerable.Range(0, branchSpan / word).ToList().ForEach(i =>
        {
            var displacement = i * word;
            var branch = _Decode(image, equal + (uint)displacement);
            var target = (uint)(START + (short)displacement);
            Equal((PpcFlow.Jump, target, true), (branch.Flow, branch.Target, branch.Condition != null), displacement);
        });
    }

    internal static void IndirectTransfers()
    {
        const uint blr = 0x4E800020, bctr = 0x4E800420, bctrl = 0x4E800421;
        var image = _Image();
        Equal(PpcFlow.Return, _Decode(image, blr).Flow);
        Equal(PpcFlow.IndirectJump, _Decode(image, bctr).Flow);
        Equal(PpcFlow.IndirectCall, _Decode(image, bctrl).Flow);
    }
}

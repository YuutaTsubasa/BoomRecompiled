using Boom.Formats.Wiiu;
using Boom.Ppc;
using static System.Buffers.Binary.BinaryPrimitives;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class PowerPcTests
{
    private const uint START = 0x10000;

    private static RpxImage _Image(int functions = 0)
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
        int records = payload + bytes + word;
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
        Put(strings + size, terminatorSize);
        Put(symbols + type, symbolTable);
        Put(symbols + link, stringIndex);
        Put(symbols + offset, (uint)records);
        Put(symbols + size, (uint)(functions * recordSize));
        const int first = 0;
        const uint returnInstruction = 0x4E800020;
        Array.ForEach(Enumerable.Range(first, functions).ToArray(), i =>
        {
            int pos = records + i * recordSize;
            Put(pos + symbolAddress, START + (uint)(i * word));
            Put(pos + symbolSize, word);
            elf[pos + symbolInfo] = functionType;
            Put(payload + i * word, returnInstruction);
        });
        return new RpxImage(new Rpl(elf));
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

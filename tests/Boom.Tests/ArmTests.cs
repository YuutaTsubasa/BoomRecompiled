using Boom.Arm;
using static System.Buffers.Binary.BinaryPrimitives;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ArmTests
{
    private const uint START = 0x4000;
    private const int HALF = sizeof(ushort), WORD = sizeof(uint);

    internal static void DiscoverMixedModeCalls()
    {
        const uint callThumb = 0xFA000000, returnArm = 0xE12FFF1E;
        const ushort returnThumb = 0x4770;
        const int thumbOffset = WORD * 2;
        const uint thumbEntry = START + thumbOffset + 1;
        var bytes = new byte[thumbOffset + HALF];
        WriteUInt32LittleEndian(bytes, callThumb);
        WriteUInt32LittleEndian(bytes.AsSpan(WORD), returnArm);
        WriteUInt16LittleEndian(bytes.AsSpan(thumbOffset), returnThumb);
        var image = new CodeImage(bytes, START, START + (uint)bytes.Length);
        var program = new ArmDiscovery(image, [START]);
        Equal(true, program.Functions.SetEquals([START, thumbEntry]));
        Equal(Flow.Call, program.Insns[START].Flow);
        Equal(thumbEntry, program.Insns[START].Target);
        Equal(Flow.Return, program.Insns[START + WORD].Flow);
        Equal(Flow.Return, program.Insns[thumbEntry].Flow);
        Equal(true, program.Insns[thumbEntry].Thumb);
    }

    internal static void ConditionalArmBranches()
    {
        const uint bne = 0x1A000000, blne = 0x1B000000, pc = START + WORD * 2;
        const int notEqual = 1, immediateRange = 0x1000000, firstNegative = immediateRange / 2;
        const int samples = ushort.MaxValue + 1, step = immediateRange / samples;
        const int lowEdge = 0, highEdge = step - 1;
        var image = new CodeImage(new byte[WORD], START, START + WORD);
        Enumerable.Range(0, samples).ToList().ForEach(index =>
        {
            var link = int.IsOddInteger(index);
            var displacement = index * step + (link ? highEdge : lowEdge);
            var opcode = (link ? blne : bne) + (uint)displacement;
            WriteUInt32LittleEndian(image.Bytes, opcode);
            var instruction = ArmLifter.Lift(image, START);
            var offset = displacement < firstNegative ? displacement : displacement - immediateRange;
            var expected = (link ? Flow.Call : Flow.Jump, notEqual, (uint)(pc + offset * WORD));
            Equal(expected, (instruction.Flow, instruction.Cond, instruction.Target), opcode);
        });
    }

    internal static void DoubleConversions()
    {
        const uint truncate = 0xEEFC0BC2, round = 0xEEFC0B42, signed = 0xEEFDFBCF, narrow = 0xEEF72BC3;
        const uint highSource = 0xEEFC0BE2, highDestination = 0xEE700B01, highWiden = 0xEEF70AC1;
        const uint widen = 0xEEB71AE2, even = 0xEEBC1BC3;
        const string unsignedCode = "c.S[1] = Vfp.ToUInt(c, c.Fd(2), true);";
        const string roundedCode = "c.S[1] = Vfp.ToUInt(c, c.Fd(2), false);";
        const string signedCode = "c.S[31] = Vfp.ToInt(c, c.Fd(15), true);";
        const string narrowCode = "c.SetFs(5, (float)c.Fd(3));";
        const string widenCode = "c.SetFd(1, (double)c.Fs(5));";
        const string evenCode = "c.S[2] = Vfp.ToUInt(c, c.Fd(3), true);";
        var image = new CodeImage(new byte[WORD], START, START + WORD);
        Lifted Decode(uint opcode)
        {
            WriteUInt32LittleEndian(image.Bytes, opcode);
            return ArmLifter.Lift(image, START);
        }

        Equal(unsignedCode, Decode(truncate).Code);
        Equal(roundedCode, Decode(round).Code);
        Equal(signedCode, Decode(signed).Code);
        Equal(narrowCode, Decode(narrow).Code);
        Equal(widenCode, Decode(widen).Code);
        Equal(evenCode, Decode(even).Code);
        Equal(Flow.Undefined, Decode(highSource).Flow);
        Equal(Flow.Undefined, Decode(highDestination).Flow);
        Equal(Flow.Undefined, Decode(highWiden).Flow);
    }

    internal static void ThumbInstructionWidths()
    {
        const int halfwords = ushort.MaxValue + 1;
        const int firstPrefix = 0xF000, lastPrefix = 0xF7FF;
        const ushort suffix = 0xF800;
        var image = new CodeImage(new byte[WORD], START, START + WORD);
        WriteUInt16LittleEndian(image.Bytes.AsSpan(HALF), suffix);
        Enumerable.Range(0, halfwords).ToList().ForEach(opcode =>
        {
            WriteUInt16LittleEndian(image.Bytes, (ushort)opcode);
            var decoded = ThumbLifter.Lift(image, START);
            var width = opcode is >= firstPrefix and <= lastPrefix ? WORD : HALF;
            Equal((START, true, width), (decoded.Address, decoded.Thumb, decoded.Size), opcode);
        });
    }

    internal static void ThumbSignedBranchTargets()
    {
        const int firstBranch = 0xE000, displacementCount = 2048, firstNegative = displacementCount / 2;
        const uint taggedPc = START + WORD + 1;
        var image = new CodeImage(new byte[HALF], START, START + HALF);
        Enumerable.Range(0, displacementCount).ToList().ForEach(operand =>
        {
            WriteUInt16LittleEndian(image.Bytes, (ushort)(firstBranch + operand));
            var branch = ThumbLifter.Lift(image, START);
            var signed = operand < firstNegative ? operand : operand - displacementCount;
            Equal((Flow.Jump, (uint)(taggedPc + signed * HALF)), (branch.Flow, branch.Target), operand);
        });
    }

    internal static void ThumbCallAlignment()
    {
        const ushort prefix = 0xF000, bl = 0xF800, blx = 0xE800;
        const uint address = START + HALF;
        var image = new CodeImage(new byte[WORD], address, address + WORD);
        WriteUInt16LittleEndian(image.Bytes, prefix);
        WriteUInt16LittleEndian(image.Bytes.AsSpan(HALF), bl);
        var thumb = ThumbLifter.Lift(image, address);
        Equal((Flow.Call, address + WORD + 1), (thumb.Flow, thumb.Target));
        WriteUInt16LittleEndian(image.Bytes.AsSpan(HALF), blx);
        var arm = ThumbLifter.Lift(image, address);
        Equal((Flow.Call, START + WORD), (arm.Flow, arm.Target));
        var truncated = new CodeImage(image.Bytes[..HALF], address, address + HALF);
        Equal(Flow.Undefined, ThumbLifter.Lift(truncated, address).Flow);
    }
}

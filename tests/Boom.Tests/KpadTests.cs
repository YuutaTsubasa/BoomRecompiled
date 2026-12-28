using System.Buffers.Binary;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class KpadTests
{
    internal static void ExtraPads()
    {
        const uint p2 = 0, p3 = 1, p4 = 2, unused = 3;
        const int ok = 0, missing = -2, noSamples = -1;
        const int extension = 0x5C, format = 0x5F, held = 0x60, trigger = 0x64, release = 0x68;
        const int lx = 0x6C, ly = 0x70, rx = 0x74, ry = 0x78;
        const byte pro = 0x1F, proFormat = 0x16, guard = 0xCC;
        const uint aPlus = 0x8008, aPlusPro = 0x0410, leftZr = 0x0840, leftZrPro = 0x0006;
        const uint sticks = 0x60000, sticksPro = 0x30000, none = 0;
        var pads = new Kpad();
        var status = new byte[Kpad.STATUS_SIZE + 1];
        uint Buttons(int offset) => BinaryPrimitives.ReadUInt32BigEndian(status.AsSpan(offset));
        float Axis(int offset) => BinaryPrimitives.ReadSingleBigEndian(status.AsSpan(offset));

        Array.Fill(status, guard);
        Equal(missing, pads.Read(p2, status));
        Equal(missing, pads.Read(unused, status));
        Equal(missing, pads.Read(uint.MaxValue, status));
        Equal(guard, status[held]);

        pads.Set((int)p2, true, aPlus, 1, -1, 0.25f, -0.5f);
        pads.Set((int)p3, true, leftZr, 0, 0, 0, 0);
        pads.Set((int)p4, true, sticks, 0, 0, 0, 0);
        Equal(noSamples, pads.Read(p2, Span<byte>.Empty));
        Equal(ok, pads.Read(p2, status));
        Equal(pro, status[extension]);
        Equal(proFormat, status[format]);
        Equal(none, Buttons(0));
        Equal(aPlusPro, Buttons(held));
        Equal(aPlusPro, Buttons(trigger));
        Equal(none, Buttons(release));
        Equal(1f, Axis(lx));
        Equal(-1f, Axis(ly));
        Equal(0.25f, Axis(rx));
        Equal(-0.5f, Axis(ry));
        Equal(guard, status[Kpad.STATUS_SIZE]);

        Equal(ok, pads.Read(p4, status));
        Equal(sticksPro, Buttons(trigger));
        Equal(ok, pads.Read(p3, status));
        Equal(leftZrPro, Buttons(trigger));
        Equal(0f, Axis(lx));
        Equal(ok, pads.Read(p2, status));
        Equal(aPlusPro, Buttons(held));
        Equal(none, Buttons(trigger));
        pads.Set((int)p2, true, leftZr, 0, 0, 0, 0);
        Equal(ok, pads.Read(p2, status));
        Equal(leftZrPro, Buttons(trigger));
        Equal(aPlusPro, Buttons(release));

        pads.Set((int)p3, false, none, 0, 0, 0, 0);
        Equal(missing, pads.Read(p3, status));
        pads.Set((int)p3, true, leftZr, 0, 0, 0, 0);
        Equal(ok, pads.Read(p3, status));
        Equal(leftZrPro, Buttons(trigger));
        Equal(ok, pads.Read(p4, status));
        Equal(sticksPro, Buttons(held));
        Equal(none, Buttons(trigger));
    }
}

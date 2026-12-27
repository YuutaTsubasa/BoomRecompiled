using Boom.Formats.Wiiu;
using Boom.Wiiu;
using System.Numerics;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class RoadNormalTests
{
    private const uint STACK = Runtime.DEFAULT_HEAP_START, PAGE = 65536, DEST = STACK + 256;
    private const uint RESULT = STACK + 44, START = STACK + 80, END = STACK + 92, TANGENT = STACK + 104;
    private const uint Y = 4, Z = 8, VECTOR_BYTES = 12, RETURN = 540;
    private const int SIZE = 556;
    private const float MID = 0.5f, EPSILON = 0.00001f, MIN_DOT = 0.99f;
    private const int STEPS = 32, FIRST = 0;
    private const byte FLAGS = 0;
    private const uint UNKNOWN = 0;
    private const float UNIT = 1;
    private const string SYMBOL = "GetLocalBezierNormal__7BrbRoadFif";

    private static void _Write(uint address, Vector3 value)
    {
        M.WF32(address, value.X);
        M.WF32(address + Y, value.Y);
        M.WF32(address + Z, value.Z);
    }

    private static Vector3 _Sample(Cpu c, float t)
    {
        c.f31 = t;
        Equal(true, RoadNormal.TryCopyOppositeNormal(c));
        var value = new Vector3((float)M.RF32(DEST), (float)M.RF32(DEST + Y), (float)M.RF32(DEST + Z));
        Equal(true, MathF.Abs(value.LengthSquared() - 1) < EPSILON);
        Equal(true, double.IsNaN(M.RF32(RESULT)));
        return value;
    }

    internal static void OppositeNormals()
    {
        Equal(STACK + RETURN, RoadNormal.CopyReturn([new RplSymbol(SYMBOL, STACK, SIZE, FLAGS, FLAGS)]));
        Equal(UNKNOWN, RoadNormal.CopyReturn([new RplSymbol(SYMBOL, STACK, SIZE + 1, FLAGS, FLAGS)]));
        Equal(UNKNOWN, RoadNormal.CopyReturn([]));
        M.Initialize();
        M.Map(STACK, PAGE);
        var c = new Cpu { r1 = STACK, r3 = DEST, r4 = RESULT, r5 = VECTOR_BYTES, f31 = MID };
        _Write(START, Vector3.UnitX * MathF.BitDecrement(UNIT));
        _Write(END, -Vector3.UnitX);
        _Write(TANGENT, Vector3.UnitY);
        _Write(RESULT, new Vector3(float.NaN));
        var previous = Vector3.UnitX;
        Enumerable.Range(FIRST, STEPS + 1).ToList().ForEach(i =>
        {
            var sample = _Sample(c, (float)i / STEPS);
            Equal(true, Vector3.Dot(previous, sample) > MIN_DOT);
            previous = sample;
        });

        Equal(true, Vector3.Distance(previous, -Vector3.UnitX) < EPSILON);
        _Write(TANGENT, Vector3.Zero);
        Equal(true, MathF.Abs(_Sample(c, MID).X) < EPSILON);
        _Write(RESULT, Vector3.UnitZ);
        Equal(false, RoadNormal.TryCopyOppositeNormal(c));
        _Write(RESULT, new Vector3(float.NaN));
        _Write(END, Vector3.UnitY);
        Equal(false, RoadNormal.TryCopyOppositeNormal(c));
        _Write(END, -Vector3.UnitX);
        c.f31 = double.NaN;
        Equal(false, RoadNormal.TryCopyOppositeNormal(c));
        c.f31 = MID;
        c.r5 = Y;
        Equal(false, RoadNormal.TryCopyOppositeNormal(c));
        c.r5 = VECTOR_BYTES;
        c.r4 = DEST;
        Equal(false, RoadNormal.TryCopyOppositeNormal(c));
    }
}

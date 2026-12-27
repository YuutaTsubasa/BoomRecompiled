using Boom.Formats.Wiiu;
using System.Numerics;

namespace Boom.Wiiu;

internal static class RoadNormal
{
    private const string SYMBOL = "GetLocalBezierNormal__7BrbRoadFif";
    private const int FUNCTION_BYTES = 556;
    private const uint COPY_RETURN = 540, RESULT = 44, START = 80, END = 92, TANGENT = 104;
    private const uint Y = 4, Z = 8, VECTOR_BYTES = 12;
    internal const uint UNKNOWN = 0;
    private const float UNIT = 1, TOLERANCE = 0.00001f, PARALLEL = 0.99f;

    internal static uint CopyReturn(IReadOnlyList<RplSymbol> symbols)
    {
        var entry = symbols.FirstOrDefault(s => s.Name == SYMBOL && s.Size == FUNCTION_BYTES).Value;
        return entry == UNKNOWN ? UNKNOWN : entry + COPY_RETURN;
    }

    private static Vector3 _Read(uint address) =>
        new((float)M.RF32(address), (float)M.RF32(address + Y), (float)M.RF32(address + Z));

    private static bool _Unit(Vector3 v) => MathF.Abs(v.LengthSquared() - UNIT) < TOLERANCE;

    private static Vector3 _HalfCircle(Vector3 start, Vector3 tangent, float t)
    {
        var mid = Vector3.Cross(start, tangent);
        if (!(mid.LengthSquared() > TOLERANCE) || !float.IsFinite(mid.LengthSquared()))
            mid = Vector3.Cross(start, MathF.Abs(start.Z) < PARALLEL ? Vector3.UnitZ : Vector3.UnitY);

        var (sin, cos) = MathF.SinCos(MathF.PI * t);
        return Vector3.Normalize(start * cos + Vector3.Normalize(mid) * sin);
    }

    internal static bool TryCopyOppositeNormal(Cpu c)
    {
        if (c.r5 != VECTOR_BYTES || c.r4 != c.r1 + RESULT || c.f31 is not (>= 0 and <= UNIT)) return false;

        var result = _Read(c.r4);
        if (!float.IsNaN(result.X) || !float.IsNaN(result.Y) || !float.IsNaN(result.Z)) return false;

        var start = _Read(c.r1 + START);
        var end = _Read(c.r1 + END);
        if (!_Unit(start) || !_Unit(end) || (start + end).LengthSquared() > TOLERANCE) return false;

        var normal = _HalfCircle(start, _Read(c.r1 + TANGENT), (float)c.f31);
        M.WF32(c.r3, normal.X);
        M.WF32(c.r3 + Y, normal.Y);
        M.WF32(c.r3 + Z, normal.Z);
        return true;
    }
}

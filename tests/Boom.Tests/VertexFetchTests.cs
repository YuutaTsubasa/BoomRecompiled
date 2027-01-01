using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class VertexFetchTests
{
    private const uint SLOT = 1, OTHER = 2, UNUSED = 0, STRIDE = 32, SIZE = 4096;
    private const uint VERTEX = 0, INSTANCE = 1, DIVISOR = 2, POSITION = 4, NORMAL = 12;
    private const uint FIRST = 3, LAST = 6, START = 36, END = 156, INSTANCE_END = 84, ZERO_DIVISOR_END = 148;
    private const int BASE = -2, INSTANCES = 5;

    private static Attrib _Attribute(uint offset, uint type = VERTEX, uint divisor = UNUSED) =>
        new(UNUSED, SLOT, offset, UNUSED, type, divisor, UNUSED, UNUSED);

    internal static void Vertices()
    {
        Attrib[] layout = [_Attribute(NORMAL), _Attribute(POSITION), _Attribute(SIZE) with { Buffer = OTHER }];
        Equal((START, END), VertexFetch.Range(layout, (int)SLOT, FIRST, LAST, INSTANCES, BASE, STRIDE, SIZE));
        Equal((UNUSED, SIZE), VertexFetch.Range([], (int)SLOT, FIRST, LAST, INSTANCES, BASE, STRIDE, SIZE));
        Equal((UNUSED, SIZE), VertexFetch.Range(layout, (int)UNUSED, FIRST, LAST, INSTANCES, BASE, STRIDE, SIZE));
    }

    internal static void Instances()
    {
        var instance = _Attribute(POSITION, INSTANCE, DIVISOR);
        Equal((POSITION, INSTANCE_END), VertexFetch.Range([instance], (int)SLOT, FIRST, LAST, INSTANCES, BASE, STRIDE, SIZE));
        Equal((POSITION, ZERO_DIVISOR_END), VertexFetch.Range([instance with { Divisor = UNUSED }], (int)SLOT, FIRST, LAST, INSTANCES, BASE, STRIDE, SIZE));
        Equal((POSITION, END), VertexFetch.Range([instance, _Attribute(NORMAL)], (int)SLOT, FIRST, LAST, INSTANCES, BASE, STRIDE, SIZE));
    }
}

using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Boom.Remake.Collections;

namespace Boom.Remake.Assets;

internal sealed class CookedSpline
{
    private const int ONE = 1, AXES = 3, WORD = sizeof(float), NAME = 62, LABEL = 32, COUNT = 35, SAMPLES = 24;
    private readonly Vector3[] _points;
    private readonly float[] _distances;
    public Vector3 End => _points.Last();

    public CookedSpline(Chunk[] profiles, string name)
    {
        var definition = profiles.Where(p => p.Tag == "SPDS").Select(p => p.Children().ToArray())
            .Single(parts => _Label(parts.Single(c => c.Tag == "SPDH"), ONE) == name);
        var header = definition.Single(p => p.Tag == "SPDH").Payload.Span;
        var count = BinaryPrimitives.ReadInt32LittleEndian(header[COUNT..]);
        var data = definition.Single(p => p.Tag == "SPDP").Payload;
        if (count < ONE + ONE || data.Length != count * AXES * AXES * WORD)
            throw new InvalidDataException("Invalid cubic spline " + name);
        var instance = profiles.Where(p => p.Tag == "SPIS").Select(p => p.Children().Single(c => c.Tag == "SPIH")).Single(i => _Label(i, NAME) == name);
        const int RIGHT = 2, FORWARD = 14, OFFSET = 26, SCALE = 38;
        var right = _Vector(instance.Payload, RIGHT);
        var forward = _Vector(instance.Payload, FORWARD);
        var up = Vector3.Cross(forward, right);
        var origin = _Vector(instance.Payload, OFFSET);
        var scale = _Vector(instance.Payload, SCALE);
        var controls = Enumerable.Range(default, count * AXES).Select(i =>
        {
            var p = _Vector(data, i * AXES * WORD) * scale;
            return origin + p.X * right + p.Y * up + p.Z * forward;
        }).ToArray();
        _points = new Vector3[(count - ONE) * SAMPLES + ONE];
        _distances = new float[_points.Length];
        _points[default] = controls.First();
        Sequence.Range(count - ONE, segment => Sequence.Range(SAMPLES, sample =>
        {
            var t = (sample + ONE) / (float)SAMPLES;
            var k = segment * AXES;
            var a = Vector3.Lerp(controls[k], controls[k + ONE], t);
            var b = Vector3.Lerp(controls[k + ONE], controls[k + AXES - ONE], t);
            var c = Vector3.Lerp(controls[k + AXES - ONE], controls[k + AXES], t);
            var index = segment * SAMPLES + sample + ONE;
            _points[index] = Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t);
            _distances[index] = _distances[index - ONE] + Vector3.Distance(_points[index], _points[index - ONE]);
        }));
    }

    public Vector3 Sample(float progress)
    {
        var distance = Math.Clamp(progress, default, ONE) * _distances.Last();
        var index = Array.BinarySearch(_distances, distance);
        if (index >= default(int))
            return _points[index];
        var next = -index - ONE;
        var previous = next - ONE;
        return Vector3.Lerp(_points[previous], _points[next], (distance - _distances[previous]) / (_distances[next] - _distances[previous]));
    }

    private static string _Label(Chunk c, int start) => Encoding.ASCII.GetString(c.Payload.Span.Slice(start, LABEL)).TrimEnd('\0');
    private static Vector3 _Vector(ReadOnlyMemory<byte> bytes, int start)
    {
        var s = bytes.Span[start..];
        return new(BinaryPrimitives.ReadSingleLittleEndian(s), BinaryPrimitives.ReadSingleLittleEndian(s[WORD..]), BinaryPrimitives.ReadSingleLittleEndian(s[(WORD + WORD)..]));
    }
}

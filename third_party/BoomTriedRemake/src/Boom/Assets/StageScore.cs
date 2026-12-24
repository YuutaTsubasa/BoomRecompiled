using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Boom.Remake.Assets;

internal sealed record MusicZone(string Cue, Matrix4x4 Inverse, Vector3 Min, Vector3 Max)
{
    public bool Contains(Point3 point)
    {
        var local = Vector3.Transform(new(point.X, point.Y, point.Z), Inverse);
        return local == Vector3.Clamp(local, Min, Max);
    }
}

internal static class VolumeMusic
{
    private const uint CLASS = 0xf0a4f346, CUE = 0x04b6d0ef;
    private const int CLASS_OFFSET = 1, KEYS = 29, COUNT = 9, OFFSETS = 13, VALUES = 15, WORD = sizeof(int), SHORT = sizeof(ushort);
    private const int MIN = 77, MAX = 89, VECTOR_Y = WORD, VECTOR_Z = WORD * 2;
    public static MusicZone[] Read(Chunk[] profiles, SceneObject[] instances)
    {
        var volumes = instances.ToLookup(item => item.Definition);
        return profiles.Where(p => p.Tag == "VOLB").SelectMany(p =>
        {
            var chunks = p.Children().ToArray();
            var tag = chunks.FirstOrDefault(c => c.Tag == "TAG2" && Word(c, CLASS_OFFSET) == CLASS);
            if (tag == null)
                return [];
            var count = checked((int)Word(tag, COUNT));
            var key = Enumerable.Range(default, count).First(i => Word(tag, KEYS + i * WORD) == CUE);
            var text = KEYS + U16(tag, VALUES) + U16(tag, KEYS + U16(tag, OFFSETS) + key * SHORT);
            var span = tag.Payload.Span[text..];
            var cue = Encoding.ASCII.GetString(span[..span.IndexOf((byte)default)]);
            var header = chunks.Single(c => c.Tag == "VOLH");
            var defs = volumes[Word(header, CLASS_OFFSET)];
            return defs.Select(item => Matrix4x4.Invert(item.Transform, out var inverse) ? new MusicZone(cue, inverse, V(header, MIN), V(header, MAX))
                : throw new InvalidDataException("Singular music volume")).ToArray();
        }).ToArray();
        static uint Word(Chunk c, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(c.Payload.Span[offset..]);
        static ushort U16(Chunk c, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(c.Payload.Span[offset..]);
        static float F(Chunk c, int offset) => BinaryPrimitives.ReadSingleLittleEndian(c.Payload.Span[offset..]);
        static Vector3 V(Chunk c, int at) => new(F(c, at), F(c, at + VECTOR_Y), F(c, at + VECTOR_Z));
    }
}

using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Boom.Remake.Assets;

internal sealed record SceneWeather(string Model, HandheldWeatherVolume Volume)
{
    private const string BEACH = "BeachVFx";
    private const int VOLUME_ID = 1, PATH = 1;
    private const byte TERMINATOR = 0;

    public static SceneWeather[] Read(Chunk[] profiles, Chunk[][] groups, SceneObject[] placed,
        Func<uint, (Vector3 Min, Vector3 Max)?> bounds)
    {
        var ids = groups.Where(g => g.Any(t => t.Tag == "TAG2" && HandheldStageTag.ReadWeatherEffect(t.Payload) == BEACH))
            .Select(g => BinaryPrimitives.ReadUInt32LittleEndian(g.Single(h => h.Tag == "VOLH").Payload.Span[VOLUME_ID..])).ToHashSet();
        if (ids.Count == default)
            return [];
        var entity = profiles.Where(c => c.Tag == "EPFF").Select(c => c.Children().ToArray())
            .Single(g => _IsBeach(g.Single(c => c.Tag == "EPFH").Payload.Span));
        var model = Xmb.Read(entity.Single(c => c.Tag == "EPFD").Payload).SelectMany(n => n.Descendants())
            .Single(n => n.Text("Name") == BEACH).Text("geometry3D") ?? throw new InvalidDataException("Missing beach weather model.");
        return placed.Where(i => i.Placed && ids.Contains(i.Definition)).Select(i =>
        {
            if (bounds(i.Definition) is not {} box || !Matrix4x4.Invert(i.Transform, out var inverse))
                throw new InvalidDataException("Invalid weather volume " + i.Name);
            return new SceneWeather(model, new(inverse, box.Min, box.Max));
        }).ToArray();
    }

    private static bool _IsBeach(ReadOnlySpan<byte> header)
    {
        var path = header[PATH..];
        var end = path.IndexOf(TERMINATOR);
        return Encoding.ASCII.GetString(end < default(int) ? path : path[..end]).Replace('\\', '/')
            .EndsWith("/Effects/BeachVFx_Entities.xmb", StringComparison.OrdinalIgnoreCase);
    }
}

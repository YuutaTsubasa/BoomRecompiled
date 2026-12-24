using System.Numerics;

namespace Boom.Remake.Assets;

internal sealed record FieldLight(string Name, uint Mask, Vector3 Color, Vector3 ToLight)
{
    public static FieldLight[] Read(Chunk[] profiles, SceneObject[] instances)
    {
        var definitions = profiles.Where(c => c.Tag == "LITB").Select(c => c.Children().Single(h => h.Tag == "LITH"))
            .Select(h => HandheldLightHeader.Read(h.Payload.Span)).ToDictionary(h => h.Id);
        return instances.Where(i => i.Placed && i.LightMask != default).Select(i =>
        {
            var light = definitions[i.Definition];
            var axis = new Vector3(i.Forward.X, i.Forward.Y, i.Forward.Z);
            return light.Sample(axis) is {} sample ? new FieldLight(i.Name, i.LightMask, sample.Color, sample.Direction) : null;
        }).OfType<FieldLight>().ToArray();
    }
}

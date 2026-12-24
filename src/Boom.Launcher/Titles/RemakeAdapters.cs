using System.Numerics;
using System.Text.Json;
using Boom.Remake.Assets;

namespace Boom.Remake.Assets
{
    internal static class InstalledBundles
    {
        public static string InstallDirectory => AppContext.BaseDirectory;
    }

    internal static class RuntimeAssets
    {
        public static byte[]? Read(string id, string format) => null;
        public static Dictionary<string, string> TitleTextures(string game, string source) => [];
    }

    internal static class AssetLink
    {
        public static JsonSerializerOptions JSON => JsonSerializerOptions.Web;
    }

    public readonly record struct Bone(uint Id, string Name, int Parent, Matrix4x4 LocalBind, Matrix4x4 InverseBind);
}

namespace Boom.Remake.Display
{
    internal static class GameWindow { public const int SKY = 0x132840; }

    internal static class HandheldDepth
    {
        internal readonly record struct MaskMesh(Vector3[] Positions, int[] Indices, Matrix4x4 Model);
        internal sealed class Lighting(Vector3 ambient, FieldLight[] suns)
        {
            public Vector3 Ambient => ambient;
            public FieldLight[] Suns => suns;

            public static Lighting? Select(FieldLight[] scene, uint mask)
            {
                var lights = scene.Where(l => Boom.Launcher.BitHelper.Intersects(l.Mask, mask)).ToArray();
                return lights.Length == 0 ? null : new(lights.Where(l => l.ToLight == Vector3.Zero)
                    .Aggregate(Vector3.Zero, (sum, l) => sum + l.Color), lights.Where(l => l.ToLight != Vector3.Zero).ToArray());
            }
        }

        internal static readonly Vector4 OCCLUDED = new(.24f, .82f, 1f, 1f);
    }
}

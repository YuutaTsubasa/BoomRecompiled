using Boom.Titles.Display;

namespace Boom.Titles.Assets;

internal static class SecondaryPreview
{
    private const string GAMEPAD = "/meta/bootDrcTex.tga";

    internal static SurfaceMap? Read(GameDisc disc, bool wiiU)
    {
        try
        {
            if (!wiiU) return HandheldTitleScene.TouchPreview(disc);

            var asset = Array.Find(disc.Assets, a => a.Path.Equals(GAMEPAD, StringComparison.OrdinalIgnoreCase));
            return asset == null ? null : TitleArtwork.BootImage(asset, gamePad: true);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or OverflowException
            or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or NotSupportedException)
        {
            return null;
        }
    }
}

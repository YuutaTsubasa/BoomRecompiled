using Boom.Titles.Assets;

namespace Boom.Titles.Display;

internal static class SoftwareCanvas
{
    private const int PIXEL = sizeof(uint);

    public static SurfaceMap Create(int width, int height) => new(width, height, new byte[checked(width * height * PIXEL)]);
}

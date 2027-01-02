namespace Boom.Titles.Assets;

internal static class AwardCrop
{
    private readonly struct Rows(SurfaceMap image, int x, int y, int stride, byte[] output) : IPixelVisitor
    {
        public void Visit(int row) =>
            Array.Copy(image.Rgba, ((y + row) * image.Width + x) * CHANNELS, output, row * stride, stride);
    }

    private readonly struct Mask(SurfaceMap image) : IPixelVisitor
    {
        public void Visit(int index)
        {
            const int alpha = 3;
            const float half = .5f, full = 1f;
            var center = (image.Width - full) * half;
            float x = index % image.Width - center, y = index / image.Width - center;
            float coverage = Math.Clamp(center + full - MathF.Sqrt(x * x + y * y), START, full);
            var offset = index * CHANNELS + alpha;
            image.Rgba[offset] = (byte)(image.Rgba[offset] * coverage);
        }
    }

    private const int START = 0, CHANNELS = 4;

    internal static SurfaceMap Disc(SurfaceMap square)
    {
        if (square.Width != square.Height) throw new InvalidDataException("Expected square award artwork.");

        var mask = new Mask(square);
        PixelTraversal.Apply(ref mask, START, square.Width * square.Height);
        return square;
    }

    internal static SurfaceMap Tile(SurfaceMap image, int x, int y, int width, int height)
    {
        if (width <= START || height <= START || x < START || y < START ||
            x > image.Width - width || y > image.Height - height)
            throw new InvalidDataException("Award artwork lies outside the atlas.");

        var pixels = new byte[checked(width * height * CHANNELS)];
        var rows = new Rows(image, x, y, width * CHANNELS, pixels);
        PixelTraversal.Apply(ref rows, START, height);
        return new(width, height, pixels);
    }
}

namespace Boom.Ctr;

internal readonly record struct LcdLayer(bool Touch, int Style, int Sx, int Sy, int Sw, int Sh, int X, int Y, int W, int H);

internal static class LcdReplay
{
    internal const string FILE_NAME = "lcd.bin";
    private const uint MAGIC = 0x3144434C;
    private const int OFF = 0, ON = 1;

    internal static void Write(Stream output, int rotatedScale, LcdLayer[] layers, byte[] top, byte[] bottom, byte[] expected)
    {
        using var writer = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(MAGIC);
        writer.Write(rotatedScale);
        writer.Write(layers.Length);
        Array.ForEach(layers, layer =>
        {
            writer.Write(layer.Touch ? ON : OFF);
            writer.Write(layer.Style);
            writer.Write(layer.Sx);
            writer.Write(layer.Sy);
            writer.Write(layer.Sw);
            writer.Write(layer.Sh);
            writer.Write(layer.X);
            writer.Write(layer.Y);
            writer.Write(layer.W);
            writer.Write(layer.H);
        });
        writer.Write(top);
        writer.Write(bottom);
        writer.Write(expected);
    }
}

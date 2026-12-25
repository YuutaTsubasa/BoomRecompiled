using Boom.Wiiu.Gpu;

namespace Boom.Ctr;

internal static unsafe partial class LcdRenderer
{
    private const string REPLAY_OPTION = "BOOM_PICA_REPLAY", LCD_MODE = "lcd";
    private const string VERTEX_FILE = "lcd.vert", FRAGMENT_FILE = "lcd.frag";

    static partial void _CaptureLcd(string path, ScreenComposition.Layer[] layers)
    {
        if (!Display.TRANSFER_ENABLED && Environment.GetEnvironmentVariable(REPLAY_OPTION) != LCD_MODE) return;

        if (Display.TRANSFER_ENABLED && (_selectedTop != _top || !Display.HasTransfer)) return;

        if (ScreenComposition.Expand && Pointer != ORIGIN) return;

        var name = Path.GetFileNameWithoutExtension(path);
        if (Directory.Exists(name)) return;

        var directory = Directory.CreateDirectory(name).FullName;
        File.WriteAllText(Path.Combine(directory, VERTEX_FILE), LcdShaders.VERTEX);
        File.WriteAllText(Path.Combine(directory, FRAGMENT_FILE), LcdShaders.FRAGMENT);
        var scale = _selectedTop == _top ? UPRIGHT : ScreenComposition.RESOLUTION;
        var top = scale == UPRIGHT
            ? _Pixels(_top, TOP_WIDTH, LCD_HEIGHT)
            : _Pixels(_selectedTop, LCD_HEIGHT * scale, TOP_WIDTH * scale);
        var bottom = _Pixels(_bottom, BOTTOM_WIDTH, LCD_HEIGHT);
        var expected = _Pixels(_capture, Display.WIDTH, Display.HEIGHT);
        var commands = Array.ConvertAll(layers, layer =>
        {
            var (sx, sy, sw, sh) = layer.Source;
            var (x, y, w, h) = layer.Destination;
            return new LcdLayer(layer.Touch, (int)layer.Style, sx, sy, sw, sh, x, y, w, h);
        });
        if (Display.TRANSFER_ENABLED) Display.SaveTransfer(directory);

        using var file = File.Open(Path.Combine(directory, LcdReplay.FILE_NAME), FileMode.CreateNew);
        LcdReplay.Write(file, scale, commands, top, bottom, expected);
    }

    private static byte[] _Pixels(uint texture, int width, int height)
    {
        var pixels = new byte[checked(width * height * BYTES_PER_PIXEL)];
        fixed (byte* p = pixels)
            Gl.GetTextureImage(texture, BASE_LEVEL, Gl.RGBA, Gl.UNSIGNED_BYTE, pixels.Length, p);
        return pixels;
    }
}

using Boom.Graphics;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private static readonly int[] REVERSE_STRIP = [7, 8, 9, 10];
    private static readonly uint[] Z_INITIAL = [0xFFFFFFA5, 0x000000A5, 0xFFFFFEA4, 0x7FFFFFA5];
    private static readonly uint[] Z_FIRST = [0x00000035, 0x00000005, 0xFFFFFE54, 0x00000035];
    private static readonly uint[] Z_SECOND = [0x00000036, 0x00000005, 0xFFFFFE54, 0x00000036];

    private static void _Depth(DirectoryInfo work, string path, PicaReplay draw, float[] vertices, float[] vs, float[] fs)
    {
        const string depth = "depth", culled = "culled";
        const int origin = 0, first = 7;
        const uint mask = 15, unused = 0, ccw = 2, cw = 1, lessWrite = 0x1041, equalRead = 0x21;
        const uint matchLowNibble = 0x0F35F021, replaceZeroInvert = 0x215, matchByte = 0xFF35FF21, increment = 0x300;
        const uint seed = 0xFF402010, red = 0xFF0000FF, blue = 0xFFFF0000;
        var box = new RasterBox(origin, origin, draw.Width, draw.Height);
        var color = new PicaRaster(box, box, mask, false, unused, unused);
        var a = new PicaDepth(lessWrite, matchLowNibble, replaceZeroInvert, ccw);
        var b = new PicaDepth(equalRead, matchByte, increment, cw);
        var count = draw.Width * draw.Height;
        uint[] Tile(uint[] row) => Enumerable.Range(origin, count).Select(i => row[i % row.Length]).ToArray();
        var initial = Enumerable.Repeat(seed, count).ToArray();
        void Save(DirectoryInfo folder, uint solid, int[] order, uint[] expected)
        {
            File.Copy(Path.Combine(work.FullName, VERTEX_MODULE), Path.Combine(folder.FullName, VERTEX_MODULE));
            File.Copy(Path.Combine(work.FullName, FRAGMENT_MODULE), Path.Combine(folder.FullName, FRAGMENT_MODULE));
            var texture = Enumerable.Repeat(solid, draw.TextureWidth * draw.TextureHeight).ToArray();
            draw.Save(folder.FullName, vertices, order, first, vs, fs, _Bytes(texture), _Bytes(expected));
        }

        var directory = work.CreateSubdirectory(depth);
        Save(directory, red, STRIP_INDICES, Tile([red, seed, seed, red]));
        Save(directory.CreateSubdirectory(PicaRaster.SECOND), blue, REVERSE_STRIP, Tile([blue, seed, seed, blue]));
        color.SavePair(directory.FullName, color, _Bytes(initial));
        a.SavePair(directory.FullName, b, Tile(Z_INITIAL), Tile(Z_FIRST), Tile(Z_SECOND));
        _Run(directory, path, depth);

        var back = work.CreateSubdirectory(culled);
        Save(back, red, REVERSE_STRIP, initial);
        Save(back.CreateSubdirectory(PicaRaster.SECOND), blue, STRIP_INDICES, initial);
        color.SavePair(back.FullName, color, _Bytes(initial));
        a.SavePair(back.FullName, b, Tile(Z_INITIAL), Tile(Z_INITIAL), Tile(Z_INITIAL));
        _Run(back, path, depth);

        _Sequence(work, path, color, a, b, initial, Save);
    }

    private static void _Sequence(DirectoryInfo work, string path, PicaRaster color, PicaDepth write, PicaDepth read,
        uint[] initial, Action<DirectoryInfo, uint, int[], uint[]> save)
    {
        const string sequence = "sequence";
        const int start = 0, bands = 4, referenceShift = 16;
        const uint far = 0xFFFFFFA5, replaced = 0x35, baseColor = 0xFF402080, colorStep = 16;
        var directory = work.CreateSubdirectory(sequence);
        var width = color.Viewport.Width;
        var span = width / bands;
        var seed = Enumerable.Repeat(far, initial.Length).ToArray();
        var columns = Enumerable.Range(start, initial.Length).Select(i => i % width / span).ToArray();
        uint BandColor(int band) => baseColor + (uint)band * colorStep;
        PicaStep WriteBand(int index)
        {
            var clip = color.Scissor with { X = index * span, Width = span };
            var pixels = columns.Select((column, i) => column <= index ? BandColor(column) : initial[i]).ToArray();
            var depth = columns.Select(column => column <= index ? replaced : far).ToArray();
            var folder = directory.CreateSubdirectory(PicaStep.Folder(index));
            save(folder, BandColor(index), STRIP_INDICES, pixels);
            return new PicaStep(color with { Scissor = clip }, write, depth);
        }

        PicaStep IncrementStencil(int index)
        {
            var increments = (uint)(index - bands);
            var state = read with { Stencil = read.Stencil + BitHelper.ShiftLeft(increments, referenceShift) };
            var solid = BandColor(index);
            var folder = directory.CreateSubdirectory(PicaStep.Folder(index));
            save(folder, solid, REVERSE_STRIP, Enumerable.Repeat(solid, initial.Length).ToArray());
            return new PicaStep(color, state, Enumerable.Repeat(replaced + increments + 1, initial.Length).ToArray());
        }

        var steps = Enumerable.Range(start, bands).Select(WriteBand)
            .Concat(Enumerable.Range(bands, PicaStep.MAX_COUNT - bands).Select(IncrementStencil)).ToArray();
        PicaStep.Save(directory.FullName, _Bytes(initial), seed, steps);
        _Run(directory, path, sequence);
    }
}

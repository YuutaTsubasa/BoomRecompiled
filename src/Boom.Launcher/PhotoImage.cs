using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal readonly record struct PhotoEdits(float Zoom = PhotoEdits.MIN_ZOOM, float PanX = 0, float PanY = 0,
    float Roll = 0, float Exposure = 0, int Filter = 0)
{
    public PhotoEdits() : this(MIN_ZOOM) { }

    internal const float MIN_ZOOM = 1, MAX_ZOOM = 4, MAX_ROLL = 30, MAX_EXPOSURE = 2;
    internal const int ORIGINAL = 0, MONO = 1, WARM = 2, COOL = 3;
}

internal static class PhotoImage
{
    private readonly record struct Crop(Vector2 Origin, Vector2 Column, Vector2 Row)
    {
        internal static Crop Frame(Vector2 source, Vector2 output, PhotoEdits edits)
        {
            var angle = Math.Clamp(edits.Roll, -PhotoEdits.MAX_ROLL, PhotoEdits.MAX_ROLL);
            var (sin, cos) = MathF.SinCos(float.DegreesToRadians(angle));
            var rotated = output * cos + new Vector2(output.Y, output.X) * MathF.Abs(sin);
            var ratios = source / rotated;
            var scale = Math.Min(ratios.X, ratios.Y) / Math.Clamp(edits.Zoom, PhotoEdits.MIN_ZOOM, PhotoEdits.MAX_ZOOM);
            var column = new Vector2(cos, -sin) * scale;
            var row = new Vector2(sin, cos) * scale;
            var pan = Vector2.Clamp(new(edits.PanX, edits.PanY), -Vector2.One, Vector2.One);
            var center = (source - Vector2.One + pan * (source - rotated * scale)) * HALF;
            var offset = output * HALF - HALF_PIXEL;
            return new(center - column * offset.X - row * offset.Y, column, row);
        }
    }

    private readonly record struct Grade(Vector4 Gain, bool Monochrome)
    {
        internal static Grade From(PhotoEdits edits)
        {
            var tint = edits.Filter switch
            {
                PhotoEdits.WARM => WARM,
                PhotoEdits.COOL => COOL,
                _ => Vector4.One
            };
            var stops = Math.Clamp(edits.Exposure, -PhotoEdits.MAX_EXPOSURE, PhotoEdits.MAX_EXPOSURE);
            return new(tint * MathF.Pow(STOP, stops / GAMMA), edits.Filter == PhotoEdits.MONO);
        }

        internal uint Apply(Vector4 color)
        {
            if (Monochrome) color = new(Vector4.Dot(color, LUMA));
            var bgr = Vector4.Clamp(color * Gain + ROUNDING, Vector4.Zero, WHITE);
            return OPAQUE + (uint)bgr.Z * RED_STEP + (uint)bgr.Y * GREEN_STEP + (uint)bgr.X;
        }
    }

    private readonly struct Scanline(uint[] source, int width, int height, Vector2 origin, Vector2 step,
        Grade grade, uint[] output, int offset) : IPixelVisitor
    {
        private Vector4 _Read(int index)
        {
            var pixel = source[index];
            var channels = Vector128.CreateScalar(BitConverter.IsLittleEndian ? pixel : BinaryPrimitives.ReverseEndianness(pixel)).AsByte();
            return Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.WidenLower(channels)).AsInt32()).AsVector4();
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public void Visit(int x)
        {
            var position = Vector2.Clamp(origin + x * step, Vector2.Zero, new(width - 1, height - 1));
            var left = (int)position.X;
            var top = (int)position.Y;
            var right = Math.Min(left + 1, width - 1);
            var row = top * width;
            var next = Math.Min(top + 1, height - 1) * width;
            var fraction = position.X - left;
            var upper = Vector4.Lerp(_Read(row + left), _Read(row + right), fraction);
            var lower = Vector4.Lerp(_Read(next + left), _Read(next + right), fraction);
            output[offset + x] = grade.Apply(Vector4.Lerp(upper, lower, position.Y - top));
        }
    }

    private const int START = 0, WORKERS = 4, RED_STEP = 65536, GREEN_STEP = 256, BYTES_PER_PIXEL = sizeof(uint);
    private const float UNIT = 1, HALF = .5f, GAMMA = 2.2f, STOP = 2;
    private const uint OPAQUE = 0xFF000000;
    private const string APP = "BoomRecompiled", DIRECTORY = "Screenshots", NO_FOLDER = "No local data folder.";
    private const string NAME = "{0:yyyy-MM-dd_HH-mm-ss-fff}_{1:N}_Photo.png", PARTIAL = ".tmp";
    private static readonly Vector4 WARM = new(.86f, 1.02f, 1.12f, 1), COOL = new(1.12f, 1.02f, .86f, 1);
    private static readonly Vector4 LUMA = new(.0722f, .7152f, .2126f, 0);
    private static readonly Vector4 WHITE = new(byte.MaxValue), ROUNDING = new(HALF);
    private static readonly Vector2 HALF_PIXEL = new(HALF);
    private static readonly ParallelOptions OPTIONS = new() { MaxDegreeOfParallelism = WORKERS };

    private static void _Validate(uint[] pixels, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)width * height, pixels.LongLength, nameof(pixels));
    }

    internal static uint[] Render(uint[] source, int width, int height, PhotoEdits edits, int outputWidth, int outputHeight, int viewWidth = 0)
    {
        _Validate(source, width, height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(outputWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(outputHeight);
        if (viewWidth <= 0) viewWidth = width;
        var crop = Crop.Frame(new(viewWidth, height), new(outputWidth, outputHeight), edits);
        var ratio = new Vector2((float)width / viewWidth, UNIT);
        crop = new((crop.Origin + HALF_PIXEL) * ratio - HALF_PIXEL, crop.Column * ratio, crop.Row * ratio);
        var grade = Grade.From(edits);
        var output = GC.AllocateUninitializedArray<uint>(checked(outputWidth * outputHeight));
        Parallel.For(START, outputHeight, OPTIONS, y =>
        {
            var row = new Scanline(source, width, height, crop.Origin + y * crop.Row, crop.Column, grade, output, y * outputWidth);
            PixelTraversal.Apply(ref row, START, outputWidth);
        });
        return output;
    }

    internal static unsafe string Save(uint[] pixels, int width, int height, string? root = null)
    {
        _Validate(pixels, width, height);
        root ??= Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(root)) throw new IOException(NO_FOLDER);

        var directory = Directory.CreateDirectory(Path.Combine(root, APP, DIRECTORY));
        var path = Path.Combine(directory.FullName, string.Format(NAME, DateTime.Now, Guid.NewGuid()));
        var temporary = path + PARTIAL;
        fixed (uint* data = pixels)
        {
            var surface = SDL_CreateSurfaceFrom(width, height, SDL_PixelFormat.SDL_PIXELFORMAT_XRGB8888,
                (nint)data, checked(width * BYTES_PER_PIXEL));
            if (surface == null) throw new IOException(SDL_GetError());

            try
            {
                if (!SDL_SavePNG(surface, temporary)) throw new IOException(SDL_GetError());

                File.Move(temporary, path);
                return path;
            }
            finally
            {
                SDL_DestroySurface(surface);
                File.Delete(temporary);
            }
        }
    }
}

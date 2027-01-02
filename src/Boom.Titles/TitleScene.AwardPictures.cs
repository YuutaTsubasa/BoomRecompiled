using Boom.Titles.Assets;
using SDL;
using static SDL.SDL3;

namespace Boom.Titles;

public sealed unsafe partial class TitleScene
{
    public sealed class AwardPictures(ITitleSource source, bool handheld, bool fire)
    {
        private readonly Task<Dictionary<string, SurfaceMap>> _art = Task.Run(() => _Read(source, handheld, fire));
        public bool Ready => _art.IsCompleted;

        private static Dictionary<string, SurfaceMap> _Read(ITitleSource source, bool handheld, bool fire)
        {
            Dictionary<string, SurfaceMap> art = [];
            try
            {
                if (handheld) return HandheldAwardArt.Load(source, fire);

                art = LyricAwardArt.Load(source);
                using var disc = GameDisc.Open(source);
                var (main, secondary) = TitleArtwork.Lyric(disc);
                art[LOGO] = _LyricLogo(main, secondary);
                LyricAwardArt.AddScenery(art, main, secondary);
            }
            catch (Exception) { }

            return art;
        }

        private readonly struct LogoRows(SurfaceMap tile, SurfaceMap output, int x, int y) : IPixelVisitor
        {
            public void Visit(int row)
            {
                int stride = tile.Width * BYTES_PER_PIXEL;
                int start = ((row + y) * output.Width + x) * BYTES_PER_PIXEL;
                Array.Copy(tile.Rgba, row * stride, output.Rgba, start, stride);
            }
        }

        private static SurfaceMap _LyricLogo(SurfaceMap main, SurfaceMap secondary)
        {
            var height = LYRIC_SUBTITLE.Max(letter => letter.Source.H);
            int Scale(int offset) => (int)MathF.Round(offset * (float)height / LYRIC_HEIGHT);
            int width = LYRIC_SUBTITLE.Max(letter => Scale(letter.Target.X - LYRIC_LEFT) + letter.Source.W);
            var output = new SurfaceMap(width, height, new byte[width * height * BYTES_PER_PIXEL]);
            Array.ForEach(LYRIC_SUBTITLE, letter =>
            {
                var atlas = letter.Atlas == SECONDARY_ATLAS ? secondary : main;
                var src = letter.Source;
                var tile = AwardCrop.Tile(atlas, src.X, src.Y, src.W, src.H);
                var rows = new LogoRows(tile, output, Scale(letter.Target.X - LYRIC_LEFT), Scale(letter.Target.Y - SUBTITLE_TOP));
                PixelTraversal.Apply(ref rows, FIRST_FRAME, tile.Height);
            });
            return output;
        }

        private readonly struct Silver(byte[] pixels) : IPixelVisitor
        {
            public void Visit(int index)
            {
                const int green = 1, blue = 2, redWeight = 3, greenWeight = 6, total = 10;
                const int floor = 48, range = 160, redTint = 16, greenTint = 8;
                int i = index * BYTES_PER_PIXEL;
                int luma = (pixels[i] * redWeight + pixels[i + green] * greenWeight + pixels[i + blue]) / total;
                int light = floor + luma * range / byte.MaxValue;
                pixels[i] = (byte)(light - redTint);
                pixels[i + green] = (byte)(light - greenTint);
                pixels[i + blue] = (byte)light;
            }
        }

        internal static SurfaceMap Muted(SurfaceMap image)
        {
            var pixels = (byte[])image.Rgba.Clone();
            var muted = new Silver(pixels);
            PixelTraversal.Apply(ref muted, FIRST_FRAME, image.Width * image.Height);
            return new(image.Width, image.Height, pixels);
        }

        private struct Extent(SurfaceMap image, SDL_FRect area) : IPixelVisitor
        {
            private const int ALPHA = 3, OPAQUE = 64;
            private const float HALF = .5f;
            private float _squared;
            public readonly float Diameter => Math.Max(Math.Max(area.w, area.h), HALVES * MathF.Sqrt(_squared));

            public void Visit(int index)
            {
                if (image.Rgba[index * BYTES_PER_PIXEL + ALPHA] < OPAQUE) return;

                float x = index % image.Width + HALF - (area.x + area.w * HALF);
                float y = index / image.Width + HALF - (area.y + area.h * HALF);
                _squared = Math.Max(_squared, x * x + y * y);
            }
        }

        public sealed class Pins(AwardPictures pictures) : IDisposable
        {
            private readonly record struct Pin(nint Address, SDL_FRect Bounds, float Diameter);
            private readonly Dictionary<(string Name, bool Dim), Pin> _textures = [];

            private Pin _Create(SDL_Renderer* renderer, string name, bool dim)
            {
                if (!pictures._art.Result.TryGetValue(name, out var image)) return default;

                var ink = new InkBounds(image);
                PixelTraversal.Apply(ref ink, FIRST_FRAME, image.Width * image.Height);
                if (ink.Area.w <= FIRST_FRAME || ink.Area.h <= FIRST_FRAME) return default;

                var extent = new Extent(image, ink.Area);
                PixelTraversal.Apply(ref extent, FIRST_FRAME, image.Width * image.Height);
                return new((nint)_OptionalTexture(renderer, dim ? Muted(image) : image), ink.Area, extent.Diameter);
            }

            public void Wait() => pictures._art.GetAwaiter().GetResult();

            private Pin _Get(SDL_Renderer* renderer, string name, bool dim)
            {
                if (!pictures.Ready) return default;

                var key = (name, dim);
                if (!_textures.TryGetValue(key, out var pin)) _textures[key] = pin = _Create(renderer, name, dim);

                return pin;
            }

            public bool Has(SDL_Renderer* renderer, string name) => _Get(renderer, name, false).Address != nint.Zero;

            public bool DrawBackdrop(SDL_Renderer* renderer, string? name, SDL_FRect area)
            {
                var pin = _Get(renderer, name ?? BACKDROP, false);
                if (pin.Address == nint.Zero && name != null) pin = _Get(renderer, BACKDROP, false);

                if (pin.Address == nint.Zero) return false;

                var src = pin.Bounds;
                var scale = Math.Max(area.w / src.w, area.h / src.h);
                src.x += (src.w - area.w / scale) / HALVES;
                src.y += (src.h - area.h / scale) / HALVES;
                src.w = area.w / scale;
                src.h = area.h / scale;
                return SDL_RenderTexture(renderer, (SDL_Texture*)pin.Address, &src, &area);
            }

            public float DrawLogo(SDL_Renderer* renderer, float left, float middle, float limit, float height)
            {
                var logo = _Get(renderer, LOGO, false);
                if (logo.Address == nint.Zero) return FIRST_FRAME;

                var src = logo.Bounds;
                float scale = Math.Min(limit / src.w, height / src.h);
                float w = src.w * scale, h = src.h * scale;
                var dst = new SDL_FRect { x = left, y = middle - h / HALVES, w = w, h = h };
                return SDL_RenderTexture(renderer, (SDL_Texture*)logo.Address, &src, &dst) ? w : FIRST_FRAME;
            }

            public bool Draw(SDL_Renderer* renderer, string name, bool dim, float x, float y, float size)
            {
                var pin = _Get(renderer, name, dim);
                if (pin.Address == nint.Zero) return false;

                var source = pin.Bounds;
                float scale = size / pin.Diameter;
                float width = source.w * scale, height = source.h * scale;
                var target = new SDL_FRect { x = x - width / HALVES, y = y - height / HALVES, w = width, h = height };
                return SDL_RenderTexture(renderer, (SDL_Texture*)pin.Address, &source, &target);
            }

            public void Dispose()
            {
                _textures.Values.ToList().ForEach(pin =>
                {
                    if (pin.Address != nint.Zero) SDL_DestroyTexture((SDL_Texture*)pin.Address);
                });
                _textures.Clear();
            }
        }

        internal const string LOGO = "GameLogo", BACKDROP = "Backdrop";
    }
}

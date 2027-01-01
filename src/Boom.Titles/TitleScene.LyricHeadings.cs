using Boom.Titles.Assets;
using SDL;
using static SDL.SDL3;

namespace Boom.Titles;

public sealed unsafe partial class TitleScene
{
    public sealed class LyricHeadings : IDisposable
    {
        public sealed class Font(ITitleSource source, bool handheld)
        {
            private readonly Lazy<Func<string, SurfaceMap?>> _render = new(() => _Load(source, handheld));
            internal ITitleSource Source => source;

            internal Dictionary<string, SurfaceMap?> Render(string[] captions) =>
                captions.Distinct().ToDictionary(text => text, _render.Value);

            private static Func<string, SurfaceMap?> _Load(ITitleSource source, bool handheld)
            {
                using var disc = GameDisc.Open(source);
                if (handheld)
                {
                    var atlas = HandheldFont.Load(disc, headings: true);
                    return text => atlas?.Render(text);
                }

                var font = LyricFont.Load(disc);
                return text => font?.Render(text, compact: text.Length > MAX_LETTERS);
            }
        }

        public const int MAX_LETTERS = LyricFont.MAX_LETTERS;
        private readonly Dictionary<string, nint> _textures = [];
        private Task<Dictionary<string, SurfaceMap?>>? _art;
        public ITitleSource Source { get; }

        public bool Ready => _art == null || _art.IsCompleted;

        public LyricHeadings(ITitleSource source, string[] labels, bool handheld = false)
            : this(new Font(source, handheld), labels) { }

        public LyricHeadings(Font font, string[] labels)
        {
            Source = font.Source;
            _art = Task.Run(() => font.Render(labels));
        }

        public void Update(SDL_Renderer* renderer, bool wait)
        {
            if (_art == null || (!wait && !_art.IsCompleted)) return;

            Dictionary<string, SurfaceMap?> images;
            try { images = _art.GetAwaiter().GetResult(); }
            catch (Exception) { return; }
            finally { _art = null; }

            images.ToList().ForEach(pair =>
            {
                if (pair.Value is { } image) _textures[pair.Key] = (nint)_OptionalTexture(renderer, image);
            });
        }

        public (float Width, float Height)? Measure(string text)
        {
            if (!_textures.TryGetValue(text, out var address) || address == nint.Zero) return null;

            var texture = (SDL_Texture*)address;
            return (texture->w, texture->h);
        }

        public bool Draw(SDL_Renderer* renderer, string text, SDL_FRect area, byte red, byte green, byte blue)
        {
            if (!_textures.TryGetValue(text, out var address)) return false;

            var texture = (SDL_Texture*)address;
            if (texture == null || !SDL_SetTextureColorMod(texture, red, green, blue)) return false;

            var scale = Math.Min(area.w / texture->w, area.h / texture->h);
            area.x += (area.w - texture->w * scale) / HALVES;
            area.y += (area.h - texture->h * scale) / HALVES;
            area.w = texture->w * scale;
            area.h = texture->h * scale;
            return SDL_RenderTexture(renderer, texture, null, &area);
        }

        public void Dispose()
        {
            _art = null;
            _textures.Values.ToList().ForEach(address =>
            {
                if (address != nint.Zero) SDL_DestroyTexture((SDL_Texture*)address);
            });
            _textures.Clear();
        }
    }
}

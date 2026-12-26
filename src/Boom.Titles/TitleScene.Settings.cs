using Boom.Titles.Assets;
using SDL;
using static SDL.SDL3;

namespace Boom.Titles;

public sealed unsafe partial class TitleScene
{
    private readonly record struct SettingsArt(SurfaceMap? Pad, SurfaceMap? Category, SurfaceMap? Guide, SurfaceMap? Layout);
    private Task<SettingsArt>? _settings;
    private SDL_Texture* _pad;
    private SDL_Texture* _category;
    private SDL_Texture* _guide;
    private SDL_Texture* _layoutHeading;
    private bool _settingsLoaded;

    private static SettingsArt _ReadSettings(ITitleSource source, bool wiiU, string category, string guide, string layout)
    {
        using var disc = GameDisc.Open(source);
        var pad = SecondaryPreview.Read(disc, wiiU);
        var tv = wiiU ? LyricFont.Load(disc) : null;
        var lcd = wiiU ? null : HandheldFont.Load(disc);
        SurfaceMap? Text(string text) => tv?.Render(text) ?? lcd?.Render(text);
        return new(pad, Text(category), Text(guide), Text(layout));
    }

    public void UpdateSettings(SDL_Renderer* renderer, bool wait, string category, string guide, string layout)
    {
        if (_settingsLoaded || _disposed) return;

        if (_settings == null)
        {
            var source = Files;
            var tv = _wiiU;
            _settings = Task.Run(() => _ReadSettings(source, tv, category, guide, layout), _stop.Token);
        }

        if (!wait && !_settings.IsCompleted) return;

        _settingsLoaded = true;
        SettingsArt art;
        try { art = _settings.GetAwaiter().GetResult(); }
        catch (Exception) { return; }
        finally { _settings = null; }

        if (art.Pad != null) _pad = _OptionalTexture(renderer, art.Pad);
        if (art.Category != null) _category = _OptionalTexture(renderer, art.Category);
        if (art.Guide != null) _guide = _OptionalTexture(renderer, art.Guide);
        if (art.Layout == null) return;

        _layoutHeading = _OptionalTexture(renderer, art.Layout);
    }

    public bool DrawSecondary(SDL_Renderer* renderer, SDL_FRect area) =>
        _pad != null && SDL_RenderTexture(renderer, _pad, null, &area);

    public bool DrawHeading(SDL_Renderer* renderer, SDL_FRect area, bool layout, bool settings, byte red, byte green, byte blue)
    {
        var texture = settings ? _category : _guide;
        if (layout) texture = _layoutHeading;
        if (texture == null) return false;

        var scale = Math.Min(area.w / texture->w, area.h / texture->h);
        area.w = texture->w * scale;
        area.y += (area.h - texture->h * scale) / HALVES;
        area.h = texture->h * scale;
        return SDL_SetTextureColorMod(texture, red, green, blue) && SDL_RenderTexture(renderer, texture, null, &area);
    }

    private void _ReleaseSettings()
    {
        if (_pad != null) SDL_DestroyTexture(_pad);
        if (_category != null) SDL_DestroyTexture(_category);
        if (_guide != null) SDL_DestroyTexture(_guide);
        if (_layoutHeading != null) SDL_DestroyTexture(_layoutHeading);
        _pad = _category = _guide = _layoutHeading = null;
    }
}

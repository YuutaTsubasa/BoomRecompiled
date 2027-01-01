using Boom.Titles.Assets;
using Boom.Titles.Display;
using SDL;
using static SDL.SDL3;

namespace Boom.Titles;

public sealed unsafe partial class TitleScene
{
    public bool SaveRoomImage(SDL_Renderer* renderer, string path, bool backdrop)
    {
        if (!Ready || !_wiiU || _page == null) return false;

        const int width = 1280, height = 720;

        var target = SDL_CreateTexture(renderer, SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888,
            SDL_TextureAccess.SDL_TEXTUREACCESS_TARGET, backdrop ? width : ATLAS_WIDTH, backdrop ? height : LETTERS.Max(l => l.Target.Y + l.Target.H));
        if (target == null) return false;

        var previous = SDL_GetRenderTarget(renderer);
        const int start = 0;
        const byte transparent = 0;
        try
        {
            if (!SDL_SetRenderTarget(renderer, target)) return false;

            SDL_SetRenderDrawColor(renderer, transparent, transparent, transparent, transparent);
            SDL_RenderClear(renderer);
            if (backdrop) _DrawParty(renderer);
            else DrawLogo(renderer, start, start, ATLAS_WIDTH);
            var pixels = SDL_RenderReadPixels(renderer, null);
            if (pixels == null) return false;

            try { return SDL_SavePNG(pixels, path); }
            finally { SDL_DestroySurface(pixels); }
        }
        finally
        {
            SDL_SetRenderTarget(renderer, previous);
            SDL_DestroyTexture(target);
        }
    }

    private void _DrawParty(SDL_Renderer* renderer)
    {
        using var disc = GameDisc.Open(Files);
        var picture = TitleArtwork.BootImage(disc.Find(BOOT_IMAGE));
        var art = FilteredLayer.Create(renderer, picture);
        try { SDL_RenderTexture(renderer, art, null, null); }
        finally { SDL_DestroyTexture(art); }
    }
}

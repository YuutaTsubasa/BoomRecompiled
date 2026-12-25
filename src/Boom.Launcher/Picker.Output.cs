using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    public (float X, float Y) Pointer(float x, float y) => _layout.Pointer(x, y, Page is Page.Games or Page.Title);

    private void _Resize()
    {
        int w, h;
        var layout = SDL_GetRenderOutputSize(_r, &w, &h) && w > 0 && h > 0
            ? PickerLayout.FromOutput(w, h) : new PickerLayout(WIDTH, HEIGHT);
        if (layout == _layout) return;

        if (!SDL_SetRenderLogicalPresentation(_r, layout.Width, layout.Height,
                SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_STRETCH))
            throw new InvalidOperationException(SDL_GetError());

        _layout = layout;
    }

    private void _Viewport(int x, int y, int width = WIDTH)
    {
        var rect = new SDL_Rect { x = x, y = y, w = width, h = HEIGHT };
        SDL_SetRenderViewport(_r, &rect);
    }

    private void _SaveScreenshot(string path, bool fromCanvas)
    {
        var pixels = SDL_RenderReadPixels(_r, null);
        if (pixels == null) throw new IOException(SDL_GetError());

        SDL_Surface* scaled = null;
        try
        {
            if (fromCanvas)
            {
                int w, h;
                if (!SDL_GetRenderOutputSize(_r, &w, &h)) throw new IOException(SDL_GetError());

                scaled = SDL_ScaleSurface(pixels, w, h, SDL_ScaleMode.SDL_SCALEMODE_LINEAR);
                if (scaled == null) throw new IOException(SDL_GetError());
            }

            if (!SDL_SaveBMP(fromCanvas ? scaled : pixels, path)) throw new IOException(SDL_GetError());
        }
        finally
        {
            if (scaled != null) SDL_DestroySurface(scaled);
            SDL_DestroySurface(pixels);
        }
    }
}

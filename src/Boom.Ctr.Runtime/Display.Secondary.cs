using SDL;
using static SDL.SDL3;

namespace Boom.Ctr;

public static unsafe partial class Display
{
    private const int PIXEL_SIZE = sizeof(uint), NO_TEXTURE = 0;
    private static SDL_Renderer* _secondaryRenderer;
    private static SDL_Texture* _secondaryTexture;
    private static int _secondaryWidth;
    private static long _secondaryFrame;
    private static uint[]? _lastPage;

    private static bool _DrawSecondary()
    {
        var upper = TouchWindow.Swapped && !ScreenComposition.Expand;
        var width = upper ? TOP_WIDTH : BOTTOM_WIDTH;
        var frame = Interlocked.Read(ref _frame);
        var page = ScreenComposition.Settings;
        if (_secondaryWidth == width && _secondaryFrame == frame && _lastPage == page) return true;

        if (_secondaryWidth != width && !_PrepareSecondary(width)) return false;

        _secondaryFrame = frame;
        _lastPage = page;
        lock (GATE)
        {
            fixed (uint* pixels = upper ? TOP : _TouchPixels())
                if (!SDL_UpdateTexture(_secondaryTexture, null, (nint)pixels, width * PIXEL_SIZE)) return false;
        }

        return SDL_RenderClear(_secondaryRenderer) && SDL_RenderTexture(_secondaryRenderer, _secondaryTexture, null, null)
            && SDL_RenderPresent(_secondaryRenderer);
    }

    private static bool _PrepareSecondary(int width)
    {
        if (_secondaryRenderer == null) _secondaryRenderer = SDL_CreateRenderer(TouchWindow.Window, (string?)null);
        if (_secondaryRenderer == null) return false;

        if (_secondaryTexture != null) SDL_DestroyTexture(_secondaryTexture);
        _secondaryWidth = NO_TEXTURE;
        _secondaryTexture = SDL_CreateTexture(_secondaryRenderer, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888,
            SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, width, LCD_HEIGHT);
        if (_secondaryTexture == null || !SDL_SetRenderLogicalPresentation(_secondaryRenderer, width, LCD_HEIGHT,
            SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_LETTERBOX)) return false;

        _secondaryWidth = width;
        return true;
    }
}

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
    private static bool _secondaryWide;

    private static bool _DrawSecondary()
    {
        var upper = TouchWindow.Swapped && !ScreenComposition.Expand;
        var width = upper ? TOP_WIDTH : BOTTOM_WIDTH;
        var frame = Interlocked.Read(ref _frame);
        var wide = upper && ScreenComposition.FillStage;
        if (_secondaryWidth == width && _secondaryWide == wide && _secondaryFrame == frame) return true;

        if (_secondaryWidth != width && !_PrepareSecondary(width)) return false;

        if (_secondaryWide != wide && !SDL_SetRenderLogicalPresentation(_secondaryRenderer, width, LCD_HEIGHT, wide
            ? SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_STRETCH
            : SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_LETTERBOX)) return false;

        _secondaryWide = wide;
        _secondaryFrame = frame;
        lock (GATE)
        {
            fixed (uint* pixels = upper ? TOP : BOTTOM)
                if (!SDL_UpdateTexture(_secondaryTexture, null, (nint)pixels, width * PIXEL_SIZE)) return false;
        }

        var shown = SDL_RenderClear(_secondaryRenderer) && SDL_RenderTexture(_secondaryRenderer, _secondaryTexture, null, null)
            && SDL_RenderPresent(_secondaryRenderer);
        return upper ? FrameRate.Game.Presented(shown) : shown;
    }

    private static bool _PrepareSecondary(int width)
    {
        if (_secondaryRenderer == null) _secondaryRenderer = SDL_CreateRenderer(TouchWindow.Window, (string?)null);
        if (_secondaryRenderer == null) return false;

        if (_secondaryTexture != null) SDL_DestroyTexture(_secondaryTexture);
        _secondaryWide = false;
        _secondaryWidth = NO_TEXTURE;
        _secondaryTexture = SDL_CreateTexture(_secondaryRenderer, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888,
            SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, width, LCD_HEIGHT);
        if (_secondaryTexture == null || !SDL_SetRenderLogicalPresentation(_secondaryRenderer, width, LCD_HEIGHT,
            SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_LETTERBOX)) return false;

        _secondaryWidth = width;
        return true;
    }
}

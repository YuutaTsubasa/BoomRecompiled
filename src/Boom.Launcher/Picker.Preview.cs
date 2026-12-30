using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const int PIXEL_STRIDE = sizeof(uint);
    private int _previewIndex;
    private SDL_Texture* _pausedMain;
    private SDL_Texture* _pausedPad;

    internal void SetPreview(int selected, MenuPreview? preview)
    {
        _ReleasePreview();
        if (preview == null || Game.All[selected].WiiU != (preview.Format == MenuPreview.TV)) return;

        _previewIndex = selected;
        _photoFrame = preview.Photo;
        _freeCamera = preview.CanMove;
        if (preview.OpenPhoto && !ConfirmSingle && _CanPhoto(selected)) _OpenPhoto();
        _pausedMain = _SnapshotTexture(preview.Main, preview.MainWidth);
        _pausedPad = _SnapshotTexture(preview.Pad, preview.PadWidth);
    }

    private SDL_Texture* _SnapshotTexture(uint[] pixels, int width)
    {
        var texture = SDL_CreateTexture(_r, SDL_PixelFormat.SDL_PIXELFORMAT_XRGB8888,
            SDL_TextureAccess.SDL_TEXTUREACCESS_STATIC, width, pixels.Length / width);
        if (texture == null) return null;

        fixed (uint* p = pixels)
        {
            if (SDL_SetTextureBlendMode(texture, SDL_BlendMode.SDL_BLENDMODE_NONE) &&
                SDL_UpdateTexture(texture, null, (nint)p, width * PIXEL_STRIDE)) return texture;
        }

        SDL_DestroyTexture(texture);
        return null;
    }

    private bool _DrawPaused(int index, SDL_FRect area, bool pad)
    {
        var texture = pad ? _pausedPad : _pausedMain;
        if (index != _previewIndex || texture == null) return false;

        _Box(area.x, area.y, area.w, area.h, PREVIEW_BLACK);
        float scale = Math.Min(area.w / texture->w, area.h / texture->h);
        area.x += (area.w - texture->w * scale) / HALVES;
        area.y += (area.h - texture->h * scale) / HALVES;
        area.w = texture->w * scale;
        area.h = texture->h * scale;
        return SDL_RenderTexture(_r, texture, null, &area);
    }

    private bool _DrawScreen(int selected, SDL_FRect area, bool pad)
    {
        if (InGame && _DrawPaused(selected, area, pad)) return true;

        if (pad) return _scenes[selected]?.DrawSecondary(_r, area) == true;

        bool drawn = false;
        _DrawMedia(selected, area, ref drawn, scenery: true);
        return drawn || _art[selected] != null && SDL_RenderTexture(_r, _art[selected], null, &area);
    }

    private void _Screen(int selected, bool ready, float px, float py, float w, float h, bool pad)
    {
        var area = new SDL_FRect { x = px, y = py, w = w, h = h };
        if (ready && _DrawScreen(selected, area, pad)) return;

        _Box(px, py, w, h, pad ? PAD_COLOR : MAIN_COLOR);
        if (pad && !ready)
        {
            uint accent = _Accent(selected);
            Array.ForEach(PAD_ROWS, i =>
                _Box(px+w*BAR_X, py+h*(BAR_Y+i*BAR_GAP), w*BAR_FRACTION, h*SCREEN_BAR_HEIGHT, i == 0 ? accent : QUIET));
            return;
        }

        var label = ready ? PREVIEW_TITLE : UNBOUND_LABEL;
        if (pad) label = Game.All[selected].WiiU ? PAD_LABEL : TOUCH_LABEL;
        _Crest(selected, px+w*CENTER, py+h*CREST_POSITION, h*CREST_RATIO);
        _Text(px+w*CENTER, py+h*TITLE_POSITION, Math.Min(h*TITLE_RATIO,TITLE_MAX), label, WHITE, w-SCREEN_TITLE_MARGIN);
    }

    private void _ReleasePreview()
    {
        if (_photoFrame != null && Page == Page.Settings) _row = FIRST_ROW;
        _ClosePhoto();
        _photoFrame = null;
        _EndCamera();
        if (_pausedMain != null) SDL_DestroyTexture(_pausedMain);
        if (_pausedPad != null) SDL_DestroyTexture(_pausedPad);
        _pausedMain = _pausedPad = null;
    }
}

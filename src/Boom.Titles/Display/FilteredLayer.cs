using Boom.Titles.Assets;
using SDL;
using static SDL.SDL3;

namespace Boom.Titles.Display;

internal static unsafe class FilteredLayer
{
    private const int PIXEL = sizeof(uint);
    private static readonly SDL_PixelFormat RGBA = BitConverter.IsLittleEndian
        ? SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888 : SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888;

    public static SDL_Texture* Create(SDL_Renderer* renderer, SurfaceMap image)
    {
        var texture = SDL_CreateTexture(renderer, RGBA, SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, image.Width, image.Height);
        if (texture == null)
            throw new IOException(SDL_GetError());

        try
        {
            if (!SDL_SetTextureScaleMode(texture, SDL_ScaleMode.SDL_SCALEMODE_LINEAR)
                || !SDL_SetTextureBlendMode(texture, SDL_BlendMode.SDL_BLENDMODE_BLEND_PREMULTIPLIED)
                    && !SDL_SetTextureBlendMode(texture, SDL_BlendMode.SDL_BLENDMODE_BLEND))
                throw new IOException(SDL_GetError());

            Update(texture, image);
            return texture;
        }
        catch { SDL_DestroyTexture(texture); throw; }
    }

    public static void Update(SDL_Texture* texture, SurfaceMap image)
    {
        var pitch = checked(image.Width * PIXEL);
        if (texture->w != image.Width || texture->h != image.Height || image.Rgba.Length != checked(pitch * image.Height))
            throw new InvalidDataException("Unexpected layer dimensions or RGBA byte count.");

        SDL_BlendMode mode;
        if (!SDL_GetTextureBlendMode(texture, &mode))
            throw new IOException(SDL_GetError());

        fixed (byte* pixels = image.Rgba)
        {
            if (mode != SDL_BlendMode.SDL_BLENDMODE_BLEND_PREMULTIPLIED)
            {
                if (!SDL_UpdateTexture(texture, null, (nint)pixels, pitch))
                    throw new IOException(SDL_GetError());

                return;
            }

            nint target;
            int stride;
            if (!SDL_LockTexture(texture, null, &target, &stride))
                throw new IOException(SDL_GetError());

            try
            {
                if (!SDL_PremultiplyAlpha(image.Width, image.Height, RGBA, (nint)pixels, pitch, RGBA, target, stride, false))
                    throw new IOException(SDL_GetError());
            }
            finally { SDL_UnlockTexture(texture); }
        }
    }
}

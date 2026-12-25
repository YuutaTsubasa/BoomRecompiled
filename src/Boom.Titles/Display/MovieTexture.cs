using Boom.Titles.Assets;
using SDL;
using static SDL.SDL3;

namespace Boom.Titles.Display;

internal static unsafe class MovieTexture
{
    public static SDL_Texture* Create(SDL_Renderer* renderer, MovieStreams movie)
    {
        var settings = SDL_CreateProperties();
        SDL_Texture* texture;
        try
        {
            SDL_SetNumberProperty(settings, SDL_PROP_TEXTURE_CREATE_FORMAT_NUMBER, (long)SDL_PixelFormat.SDL_PIXELFORMAT_IYUV);
            SDL_SetNumberProperty(settings, SDL_PROP_TEXTURE_CREATE_ACCESS_NUMBER, (long)SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING);
            SDL_SetNumberProperty(settings, SDL_PROP_TEXTURE_CREATE_WIDTH_NUMBER, movie.Width);
            SDL_SetNumberProperty(settings, SDL_PROP_TEXTURE_CREATE_HEIGHT_NUMBER, movie.Height);
            if (movie.FullRange)
                SDL_SetNumberProperty(settings, SDL_PROP_TEXTURE_CREATE_COLORSPACE_NUMBER, (long)SDL_Colorspace.SDL_COLORSPACE_JPEG);
            texture = SDL_CreateTextureWithProperties(renderer, settings);
        }
        finally
        {
            SDL_DestroyProperties(settings);
        }

        if (texture == null)
            throw new IOException(SDL_GetError());

        return texture;
    }

    public static void Update(SDL_Texture* texture, MovieStreams movie)
    {
        fixed (byte* y = movie.Pixels)
        {
            var u = y + movie.Width * movie.Height;
            var v = u + movie.ChromaWidth * movie.ChromaHeight;
            if (!SDL_UpdateYUVTexture(texture, null, y, movie.Width, u, movie.ChromaWidth, v, movie.ChromaWidth))
                throw new IOException(SDL_GetError());
        }
    }
}

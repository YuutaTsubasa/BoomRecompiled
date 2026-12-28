using SDL;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ScreenshotTests
{
    internal static void Hotkey()
    {
        const string app = "BoomRecompiled", folder = "Screenshots", files = "*.bmp", tv = "*_TV.bmp";
        const int width = 2, height = 1, widthOffset = 18, heightOffset = 22, header = 54, captures = 3, tvFiles = 2;
        const uint first = 0xFF1267A3, second = 0xFF4599AB;
        var key = new SDL_KeyboardEvent { scancode = SDL_Scancode.SDL_SCANCODE_F12 };
        var map = ControlMap.Gameplay(true);
        map.Assign(ControlId.A, key.scancode);
        GameScreenshot.Request(key, map.Keyboard(key.scancode));
        Equal(false, GameScreenshot.Take());
        map.Reset();
        var binding = map.Keyboard(key.scancode);
        key.repeat = true;
        GameScreenshot.Request(key, binding);
        Equal(false, GameScreenshot.Take());
        key.repeat = false;
        key.mod = SDL_Keymod.SDL_KMOD_LCTRL;
        GameScreenshot.Request(key, binding);
        Equal(false, GameScreenshot.Take());
        key.mod = default;

        var root = Directory.CreateTempSubdirectory();
        var directory = Path.Combine(root.FullName, app, folder);
        var frame = (new uint[] { first, second }, width, height);
        var logs = new List<string>();
        try
        {
            GameScreenshot.Request(key, binding);
            Equal(true, GameScreenshot.Take());
            Equal(false, GameScreenshot.Take());
            GameScreenshot.Save(true, frame, frame, logs.Add, root.FullName).GetAwaiter().GetResult();
            var image = Directory.GetFiles(directory, tv).Single();
            var data = File.ReadAllBytes(image);
            Equal(width, BitConverter.ToInt32(data, widthOffset));
            Equal(-height, BitConverter.ToInt32(data, heightOffset));
            Equal(first, BitConverter.ToUInt32(data, header));

            GameScreenshot.Request(key, binding);
            Equal(true, GameScreenshot.Take());
            GameScreenshot.Save(false, frame, null, logs.Add, root.FullName).GetAwaiter().GetResult();
            Equal(captures, Directory.GetFiles(directory, files).Length);
            GameScreenshot.Request(key, binding);
            Equal(true, GameScreenshot.Take());
            GameScreenshot.Save(true, frame, null, logs.Add, image).GetAwaiter().GetResult();
            Equal(true, data.SequenceEqual(File.ReadAllBytes(image)));
            GameScreenshot.Request(key, binding);
            Equal(true, GameScreenshot.Take());
            GameScreenshot.Save(true, frame, null, logs.Add, root.FullName).GetAwaiter().GetResult();
            Equal(tvFiles, Directory.GetFiles(directory, tv).Length);
        }
        finally { root.Delete(true); }
    }
}

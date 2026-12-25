using System.Diagnostics;

namespace Boom.Launcher;

internal static partial class IosHost
{
    static partial void _SmokeTest(ref int? status)
    {
        const string option = "BOOM_IOS_PROBE", ctr = "ShatteredCrystal", gx2 = "RiseOfLyric";
        const string screenshot = "--screenshot", picker = "picker.bmp", extension = ".dll", invalid = "invalid";
        var probe = Environment.GetEnvironmentVariable(option);
        if (probe is not (ctr or gx2)) return;

        if (Program.GameUsed || Program.SessionMessage != null)
        {
            if (Program.SessionMessage != null) throw new InvalidOperationException(Program.SessionMessage);

            Console.WriteLine($"PASS {probe} returned to picker");
            return;
        }

        status = Program.Main([screenshot, picker]);
        if (status != SUCCESS) throw new InvalidOperationException(SDL.SDL3.SDL_GetError());

        _Memory();
        var path = Path.Combine(MobileHost.IosDocuments!, FOLDER, probe + extension);
        var info = new ProcessStartInfo(path) { WorkingDirectory = Directory.GetCurrentDirectory() };
        if (_Invoke(info, invalid) || Program.GameUsed) throw new InvalidOperationException("Untrusted import.");

        info.ArgumentList.Add(ScreenLayout.LAYOUT_OPTION);
        info.ArgumentList.Add(nameof(ScreenMode.SideBySide));
        Program.QueueGame(info);
    }

    private static unsafe void _Memory()
    {
        var memory = GuestMemory.Reserve();
        const uint address = 4096, size = sizeof(byte);
        const byte marker = 1;
        GuestMemory.Commit(memory, address, size);
        memory[address] = marker;
        if (memory[address] != marker) throw new InvalidOperationException("Guest memory test failed.");
    }
}

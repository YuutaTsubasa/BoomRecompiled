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

#if BOOM_IOS_PREVIEW
        _CheckTrust(info);
#endif
        info.ArgumentList.Add(ScreenLayout.LAYOUT_OPTION);
        info.ArgumentList.Add(nameof(ScreenMode.SideBySide));
        Program.QueueGame(info);
    }

#if BOOM_IOS_PREVIEW
    private static void _CheckTrust(ProcessStartInfo info)
    {
        const string missing = "FireAndIce.dll", key = "sc", lyricKey = "rol", crystal = "ShatteredCrystal";
        const string unknownEntry = "<key>x</key><string>ignored</string>";
        const char digestDigit = 'A';
        const string prefix = "<plist version=\"1.0\"><dict>", suffix = "</dict></plist>";
        const string entry = "<key>sc</key><string>{0}</string>";
        const int digestLength = 64;
        var hash = new string(digestDigit, digestLength);
        var known = string.Format(entry, hash);
        string? Parse(string xml)
        {
            using var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
            return PreviewTrust.Read(input, key);
        }

        if (Parse(prefix + known + suffix) != hash || Parse(prefix + known + known + suffix) != null ||
            Parse(prefix + known.ToLowerInvariant() + suffix) != null || Parse(prefix + known) != null ||
            Parse(prefix + known + unknownEntry + suffix) != null)
            throw new InvalidOperationException("Invalid trust validation.");

        _Play(new ProcessStartInfo(missing));
        if (Program.GameUsed || Program.SessionMessage != UNTRUSTED)
            throw new InvalidOperationException("Missing fingerprint accepted.");

        Program.SessionMessage = null;
        var other = Path.GetFileNameWithoutExtension(info.FileName) == crystal ? lyricKey : key;
        var wrong = PreviewTrust.Digest(other) ?? throw new InvalidOperationException("Missing test digest.");
        if (_Invoke(info, wrong) || Program.GameUsed) throw new InvalidOperationException("Wrong digest accepted.");

        Console.WriteLine("PASS malformed, duplicate, missing and mismatched fingerprints rejected");
    }
#endif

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

using Boom.Ctr;
using Boom.Launcher;
using static Boom.Tests.Check;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Boom.Tests;

internal static class MusicTests
{
    private static readonly byte[] MAGIC = "FSB5"u8.ToArray();
    private const float FULL = 1f, HALF = 0.5f, QUARTER = 0.25f, SILENT = 0f, MOST = 0.75f;

    internal static void Levels()
    {
        var half = new MusicOptions(MusicMode.Both, MusicReduction.Half);
        Equal(FULL, default(MusicOptions).Gain(true, true));
        Equal(HALF, half.Gain(true, true));
        Equal(FULL, (half with { Mode = MusicMode.Background }).Gain(true, false));
        Equal(FULL, (half with { Mode = MusicMode.Dialogue }).Gain(false, true));
        Equal(QUARTER, new MusicOptions(MusicMode.Always, MusicReduction.ThreeQuarters).Gain(false, false));
        Equal(MOST, new MusicOptions(MusicMode.Dialogue, MusicReduction.Quarter).Gain(true, false));

        const ulong start = 0, away = BackgroundPlayback.SWITCH_MS;
        var playback = new BackgroundPlayback(_ => { }) { Options = new(false, true, half) };
        playback.Update(false, false, false, start);
        Equal(FULL, playback.MusicGain(false));
        Equal(HALF, playback.MusicGain(true));
        Equal(true, playback.Update(false, false, false, away));
        Equal(HALF, playback.MusicGain(true));
        Equal(HALF, playback.MusicGain(false));
        Equal(true, playback.Update(false, false, true, away));
        Equal(false, playback.Update(false, true, false, away));
        Equal(HALF, playback.MusicGain(true));
        Equal(FULL, playback.MusicGain(false));

        var level = new MusicLevel();
        Equal(QUARTER, level.Apply(HALF, HALF));
        Equal(QUARTER, level.Apply(QUARTER, HALF));
        Equal(SILENT, level.Apply(QUARTER, SILENT));
        Equal(HALF, level.Apply(SILENT, FULL));
        Equal(SILENT, level.Apply(FULL, SILENT));
        Equal(QUARTER, level.Apply(HALF, HALF));
        Equal(HALF, level.Apply(QUARTER, FULL));
    }

    internal static void SelectiveMix()
    {
        const int header = 60, mode = 8, record = 46, chunk = header + mode, data = chunk + sizeof(int);
        const int version = 4, count = 8, codec = 24, dsp = 6, first = 0, format = 1, samples = 1, extra = 1, missing = 1, coefficients = 16;
        const int descriptor = 0x0E00005C;
        const short theme = 1234, speech = 4321, effect = 2222;
        var banks = new AudioBanks();
        var bytes = new byte[data + record];
        MAGIC.CopyTo(bytes, first);
        bytes[version] = format;
        bytes[count] = samples;
        bytes[codec] = dsp;
        bytes[header] = extra;
        WriteInt32LittleEndian(bytes.AsSpan(chunk), descriptor);
        var key = new short[coefficients];
        key[first] = theme;
        WriteInt16BigEndian(bytes.AsSpan(data), theme);
        banks.Index(bytes[..^missing], AudioKind.Music);
        Equal(AudioKind.Other, banks.Identify(key));
        banks.Index(bytes, AudioKind.Music);
        Equal(AudioKind.Music, banks.Identify(key));
        WriteInt16BigEndian(bytes.AsSpan(data), speech);
        banks.Index(bytes, AudioKind.Voice);
        key[first] = speech;
        Equal(AudioKind.Voice, banks.Identify(key));
        banks.Index(bytes, AudioKind.Music);
        Equal(AudioKind.Other, banks.Identify(key));
        key[first] = effect;
        Equal(AudioKind.Other, banks.Identify(key));
    }

    internal static void Preferences()
    {
        const int first = 0, step = 1;
        const string invalid = "123";
        Equal(default(MusicOptions), MusicOptions.Parse(invalid, invalid));
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(temp.FullName);
            var page = new ExtraPages(first, null, null, null, library);
            page.Select(Array.IndexOf(page.Sections, ExtraSection.Improvement));
            Equal(default(MusicOptions), page.Values.Music);
            page.SelectRow(Array.IndexOf(page.Items, Improvement.Music));
            MusicMode[] modes = [MusicMode.Dialogue, MusicMode.Background, MusicMode.Both, MusicMode.Always, MusicMode.Off];
            Array.ForEach(modes, mode =>
            {
                page.Move(step, false, false, true);
                Equal(mode, library.Music.Mode);
            });
            page.SelectRow(Array.IndexOf(page.Items, Improvement.Reduction));
            page.Move(step, false, false, true);
            Equal(MusicReduction.ThreeQuarters, library.Music.Reduction);
            Array.ForEach(Game.All, game => Equal(library.Music, BackgroundOptions.Load(library.ControlPath(game)).Music));
        }
        finally { temp.Delete(true); }
    }
}

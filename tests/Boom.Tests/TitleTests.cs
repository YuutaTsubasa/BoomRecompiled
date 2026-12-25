extern alias TitleLibrary;

global using Titles = TitleLibrary::Boom.Titles;
using System.Runtime.CompilerServices;
using Boom.Launcher;
using TitleLibrary::Boom.Titles;
using TitleLibrary::Boom.Titles.Assets;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class TitleTests
{
    internal static void StandaloneTitles()
    {
        RuntimeHelpers.RunClassConstructor(typeof(TitleScene).TypeHandle);
        const string missing = "unbound.cci";
        var files = new GameFiles(missing);
        using var scene = new TitleScene(files);
        Equal(files, scene.Files);
        Equal(false, scene.Ready);
        Equal(null, scene.Error);
    }

    internal static void LyricPlayback()
    {
        using var stream = new MemoryStream();
        short[] samples = [-123, 456, 0, 0, short.MinValue, short.MaxValue];
        var clip = new PcmClip(32000, 2, samples, 1, 3);
        LyricStream.WriteHeader(stream, 1280, 720, 30000, 1001, clip);
        stream.WriteByte(42);
        stream.Position = 0;
        var header = LyricStream.ReadHeader(stream);
        Equal(1280, header.Width);
        Equal(720, header.Height);
        Equal(1001d / 30000, header.FrameSeconds);
        var music = header.Music!.Value;
        Equal(32000, music.Rate);
        Equal(2, music.Channels);
        Equal(1, music.LoopStart);
        Equal(3, music.LoopEnd);
        Equal(true, samples.SequenceEqual(music.Samples));
        Equal(42, stream.ReadByte());

        stream.Position = 0;
        LyricStream.WriteHeader(stream, 1280, 720, 30, 1, null);
        stream.WriteByte(17);
        stream.Position = 0;
        Equal(null, LyricStream.ReadHeader(stream).Music);
        Equal(17, stream.ReadByte());
    }

    internal static void InvalidLyricStream()
    {
        static void Reject(int width, int rate, int end, int truncate = 0)
        {
            using var stream = new MemoryStream();
            LyricStream.WriteHeader(stream, width, 720, rate, 1, new PcmClip(32000, 2, [1, 2], 0, end));
            stream.SetLength(stream.Length - truncate);
            stream.Position = 0;
            try { LyricStream.ReadHeader(stream); }
            catch (InvalidDataException) { return; }
            catch (EndOfStreamException) when (truncate != 0) { return; }
            throw new InvalidOperationException("Accepted invalid RoL media.");
        }

        Reject(1279, 30, 1);
        Reject(1280, 0, 1);
        Reject(1280, 30, 2);
        Reject(1280, 30, 1, 1);
    }
}

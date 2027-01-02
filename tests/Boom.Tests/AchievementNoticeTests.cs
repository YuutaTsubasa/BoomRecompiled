using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static unsafe class AchievementNoticeTests
{
    private sealed class MissingSource : Titles.ITitleSource
    {
        internal int Attempts { get; private set; }
        public string Image => string.Empty;
        public string? CommonKey => null;
        public string? DiscKey
        {
            get
            {
                Attempts++;
                return null;
            }
        }
    }

    private const int EMPTY = 0, SINGLE = 1, WRAPPED = 2, READS = 1;
    private const string SHORT = "Whoa!", LONG = "The real heroes are the friends we make along the way.";
    private const string FIRST_LINE = "The real heroes are the", LAST_LINE = "friends we make along the way.";
    private const string DOUBLE_SPACE = "Fire  Ice", FIRE = "Fire", ICE = "Ice";
    private const char SPACE = ' ';

    internal static void Captions()
    {
        Equal(SHORT, Achievement.SplitLines(SHORT).Single());
        Equal(true, Achievement.SplitLines(LONG).SequenceEqual([FIRST_LINE, LAST_LINE]));
        Equal(true, Achievement.SplitLines(DOUBLE_SPACE).SequenceEqual([FIRE, ICE]));
        var catalog = LyricAchievement.All.Concat(CrystalAchievement.ALL).Concat(FireAchievement.ALL);
        Array.ForEach(catalog.ToArray(), item =>
        {
            var lines = Achievement.SplitLines(item.Title);
            Equal(true, lines.Length is SINGLE or WRAPPED && lines.All(line => line.Length > EMPTY && line == line.Trim()));
            Equal(true, item.Title.Split(SPACE, StringSplitOptions.RemoveEmptyEntries)
                .SequenceEqual(lines.SelectMany(line => line.Split(SPACE, StringSplitOptions.RemoveEmptyEntries))));
        });
    }

    internal static void MissingPictures()
    {
        var source = new MissingSource();
        var pictures = new Titles.TitleScene.AwardPictures(source, handheld: true, fire: false);
        using var pins = new Titles.TitleScene.AwardPictures.Pins(pictures);
        pins.Wait();
        Equal(true, pictures.Ready);
        Equal(false, pins.Has(null, FIRE));
        Equal(false, pins.DrawBackdrop(null, FIRE, default));
        Equal((float)EMPTY, pins.DrawLogo(null, EMPTY, EMPTY, SINGLE, SINGLE));
        Equal(false, pins.Draw(null, FIRE, true, EMPTY, EMPTY, SINGLE));
        Equal(READS, source.Attempts);
    }

    internal static void MissingFont()
    {
        var source = new MissingSource();
        var font = new Titles.TitleScene.LyricHeadings.Font(source, handheld: true);
        Equal(EMPTY, source.Attempts);
        Array.ForEach(new[] { SHORT, LONG }, label =>
        {
            using var type = new Titles.TitleScene.LyricHeadings(font, [label]);
            type.Update(null, true);
            Equal(true, type.Ready && type.Measure(label) == null);
        });
        Equal(READS, source.Attempts);
    }
}

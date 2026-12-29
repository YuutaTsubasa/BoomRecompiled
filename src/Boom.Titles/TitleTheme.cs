using Boom.Formats;
using Boom.Titles.Assets;

namespace Boom.Titles;

public sealed class TitleTheme
{
    private const string WII_MUSIC_BANK = "/content/Sonic_Crytek/Sounds/music.acb";
    private const string TITLE_CUE = "G00_01_GP_TitleTheme", EVENTS_FILE = "/Audio/Music.fev";
    private const string TITLE_EVENT = "Music_Title", HANDHELD_MUSIC_BANK = "/Audio/Music.fsb";
    private readonly PcmClip _clip;

    internal TitleTheme(PcmClip clip) => _clip = clip;

    public AudioVoice Play(float gain) => new(_clip, gain);

    public static TitleTheme Load(ITitleSource files)
    {
        if (TitleScene.IsWiiU(files)) throw new InvalidOperationException("Use the music supplied by the RoL title scene.");

        using var disc = GameDisc.Open(files);
        var events = new FevEvents(disc.Assets.Single(a => a.Path == EVENTS_FILE));
        var track = events.Sample(TITLE_EVENT) ?? throw new InvalidDataException("Missing Music_Title event.");
        return new TitleTheme(new FsbBank(disc.Assets.Single(a => a.Path == HANDHELD_MUSIC_BANK)).Decode(track));
    }

    internal static PcmClip Lyric(ITitleSource files, Func<ReadOnlyMemory<byte>, short[]> decode, ModLibrary? mods)
    {
        using var disc = GameDisc.Open(files, mods);
        var bank = disc.Find(WII_MUSIC_BANK);
        return new CueSheet(bank).Decode(disc, bank.Path, TITLE_CUE, decode);
    }
}

namespace Boom.Wiiu;

public enum LyricLanguage : uint { English = 1, French = 2, Spanish = 5 }

public static class LyricLanguages
{
    public const string OPTION = "--rol-language";
    private const int FIRST = 0, STEP = 1;
    private static readonly LyricLanguage[] ALL = Enum.GetValues<LyricLanguage>();

    public static LyricLanguage Next(this LyricLanguage value) =>
        ALL[(Array.IndexOf(ALL, value) + STEP) % ALL.Length];

    public static LyricLanguage Parse(string? text) =>
        Enum.TryParse<LyricLanguage>(text, true, out var language) && Enum.IsDefined(language)
            ? language : LyricLanguage.English;

    public static LyricLanguage FromArguments(string[] args)
    {
        var index = Array.IndexOf(args, OPTION);
        return index >= FIRST && index + STEP < args.Length ? Parse(args[index + STEP]) : LyricLanguage.English;
    }
}

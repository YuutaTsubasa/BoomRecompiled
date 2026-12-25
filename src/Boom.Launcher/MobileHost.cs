namespace Boom.Launcher;

internal static class MobileHost
{
    private const string IOS_IMPORT = "In Files, copy the game import into {0}/{1}.";
    private const string DISC = "image.wux", CARD = "image.cci", FOLDER = "Boom";

    internal static bool Android { get; set; } = OperatingSystem.IsAndroid();
    internal static string? IosDocuments { get; set; } = OperatingSystem.IsIOS()
        ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        : null;

    internal static bool Ios => IosDocuments != null;
    internal static bool Active => Android || Ios;

    internal static string GameDirectory(string work, Game game)
    {
        if (IosDocuments is { } documents) return Path.Combine(documents, FOLDER, game.Id);

        return Android ? AndroidHost.GameDirectory(work, game.Id) : Path.Combine(work, game.Id);
    }

    internal static string ImportMessage(Game game) => Ios
        ? string.Format(IOS_IMPORT, FOLDER, game.Id)
        : AndroidHost.ImportMessage;

    internal static GameFiles Imported(string directory, Game game)
    {
        var files = GameFiles.FromImage(game, Path.Combine(directory, game.WiiU ? DISC : CARD));
        if (!File.Exists(files.Image) || game.WiiU && (files.DiscKey == null || files.CommonKey == null))
            throw new InvalidOperationException(ImportMessage(game));

        return files;
    }
}

using Boom.Formats.Ctr;
using System.Globalization;

namespace Boom.Launcher;

internal readonly record struct Achievements(int? Saved, int Best, int Unlocked, bool WriteFailed)
{
    internal const int FULL = 100, STEP = 25;
    internal static readonly int[] GOALS = [STEP, STEP * 2, STEP * 3, FULL];

    internal static int? Highest(Game game, string? folder, LyricProgress?[]? slots = null)
    {
        if (folder == null) return null;

        if (!game.WiiU) return CardProgress.Read(game.Id, folder)?.Max(slot => (int?)slot.Percent);

        slots ??= Enumerable.Range(1, LyricProgress.FILE_COUNT).Select(slot => LyricProgress.Read(folder, slot)).ToArray();
        return slots.Max(slot => (int?)slot?.Percentage);
    }
}

internal sealed partial class Library
{
    private const string MILESTONES = ".milestones", MILESTONE_LOCK = ".milestones.lock";
    private const int NONE_EARNED = 0;

    internal Achievements RecordProgress(Game game, int? saved)
    {
        int best = NONE_EARNED;
        try
        {
            var directory = Path.Combine(work, SETTINGS_DIRECTORY);
            Directory.CreateDirectory(directory);
            using var gate = new FileStream(Path.Combine(directory, game.Id + MILESTONE_LOCK), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
            var path = Path.Combine(directory, game.Id + MILESTONES);
            if (File.Exists(path) && (!int.TryParse(File.ReadAllText(path), NumberStyles.None, CultureInfo.InvariantCulture, out best)
                || !Achievements.GOALS.Contains(best))) return new(saved, NONE_EARNED, NONE_EARNED, true);

            var highest = Achievements.GOALS.LastOrDefault(target => saved >= target);
            if (highest <= best) return new(saved, best, NONE_EARNED, false);

            _SaveSetting(game, MILESTONES, highest.ToString(CultureInfo.InvariantCulture));
            return new(saved, highest, (highest - best) / Achievements.STEP, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(saved, best, NONE_EARNED, true);
        }
    }
}

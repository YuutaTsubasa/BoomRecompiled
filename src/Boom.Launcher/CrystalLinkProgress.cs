using Boom.Formats.Ctr;

namespace Boom.Launcher;

internal static partial class CrystalProgress
{
    internal static int? Linked(string run)
    {
        string folder = Path.Combine(run, SaveBackups.FOLDER);
        return CrystalSlot.Selected(run) is { } slot ? Read(folder, slot) : Read(folder);
    }
}

using Boom.Formats;

namespace Boom.Launcher;

internal enum ModCommand { Toggle, Raise, Lower, Conflicts, Remove, Install, Folder, Refresh }

internal sealed class ModBrowser(int game)
{
    internal const int PAGE_SIZE = 5;
    private const int FIRST = 0, STEP = 1;
    private static readonly ModCommand[] ALL = Enum.GetValues<ModCommand>();
    private static readonly ModCommand[] EMPTY = [ModCommand.Install, ModCommand.Folder, ModCommand.Refresh];
    internal int Game => game;
    internal IReadOnlyList<ModEntry> Items { get; private set; } = [];
    internal int Index { get; private set; }
    internal int Start => Index / PAGE_SIZE * PAGE_SIZE;
    internal ModEntry? Current => Items.Count == FIRST ? null : Items[Index];
    internal ModCommand[] Commands => Current == null ? EMPTY : ALL;
    internal bool Actions { get; private set; } = true;
    internal bool Confirming { get; private set; }
    internal bool Accept { get; set; }
    internal ModCommand Command { get; private set; } = ModCommand.Install;
    internal int FileIndex { get; private set; } = -STEP;
    internal int ProviderPage { get; private set; }
    internal ModConflict? Conflict => FileIndex < FIRST ? null : Current?.SharedFiles[FileIndex];
    internal int ProviderPages => ((Conflict?.Providers.Count ?? FIRST) + PAGE_SIZE - STEP) / PAGE_SIZE;

    internal void Reload(IReadOnlyList<ModEntry> items, string? id = null)
    {
        CloseConflicts();
        id ??= Current?.Id;
        Items = items;
        var fallback = Math.Clamp(Index, FIRST, Math.Max(FIRST, items.Count - STEP));
        Index = items.Index().Where(pair => pair.Item.Id == id).Select(pair => pair.Index).FirstOrDefault(fallback);
        if (items.Count == FIRST) Choose(ModCommand.Install);
        else if (Command is not (ModCommand.Raise or ModCommand.Lower)) FocusActions(false);
        Confirming = false;
    }

    internal void CycleFile(int delta)
    {
        if (Current is not { Conflicts: > FIRST } entry) return;

        FileIndex = (FileIndex + delta + entry.Conflicts) % entry.Conflicts;
        ProviderPage = FIRST;
    }

    internal void CycleProviders(int delta)
    {
        if (ProviderPages <= STEP) return;

        ProviderPage = (ProviderPage + delta + ProviderPages) % ProviderPages;
    }

    internal void CloseConflicts() => FileIndex = -STEP;

    internal void FocusActions(bool active)
    {
        if (Current == null) return;

        Actions = active;
        Command = ModCommand.Toggle;
    }

    internal void Select(int index)
    {
        Index = index;
        FocusActions(false);
    }

    internal void Choose(ModCommand command)
    {
        Actions = true;
        Command = command;
    }

    internal void CyclePage(int delta)
    {
        if (Items.Count <= PAGE_SIZE) return;

        int count = (Items.Count + PAGE_SIZE - STEP) / PAGE_SIZE;
        Select((Start / PAGE_SIZE + count + delta) % count * PAGE_SIZE);
    }

    internal void Move(int delta)
    {
        if (Actions)
        {
            var commands = Commands;
            Choose(commands[(Array.IndexOf(commands, Command) + delta + commands.Length) % commands.Length]);
        }
        else Select((Index + delta + Items.Count) % Items.Count);
    }

    internal bool Available(ModCommand command) => command switch
    {
        ModCommand.Toggle => Current is { Error: null },
        ModCommand.Raise => Index > FIRST,
        ModCommand.Lower => Index + STEP < Items.Count,
        ModCommand.Conflicts => Current is { Conflicts: > FIRST },
        ModCommand.Remove => Current != null,
        _ => true
    };

    internal bool Confirm()
    {
        if (!Available(Command)) return false;

        if (Command == ModCommand.Conflicts)
        {
            CycleFile(STEP);
            return false;
        }

        if (Command != ModCommand.Remove) return true;

        if (Confirming)
        {
            Confirming = false;
            return Accept;
        }

        Confirming = true;
        Accept = false;
        return false;
    }

    internal void Cancel() => Confirming = false;
}

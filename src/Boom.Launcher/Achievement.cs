namespace Boom.Launcher;

internal enum AwardIcon
{
    Ring, Bolt, Spring, Button, Triple, Wing, Claw, Chest, Loop, Speed, Bot, Gem,
    Tool, Crown, Flag, Clock, Wave, Plane, Star, Cup, Arrow, Palm, Dog,
    Shard, Blueprint, Boomerang, Tunnel, Toy,
    Flame, Frost, Elements, Hammer, Card, Ragnium, Gear, Submarine, Racer
}

internal readonly record struct Achievement(int Id, string Category, string Title, string Task,
    string Speaker, string Scene, AwardIcon Icon, string? Picture = null, string? Accent = null, string? Backdrop = null)
{
    internal static string[] SplitLines(string text)
    {
        const int first = 1, halves = 2, none = 0;
        const char space = ' ';
        if (text.Length <= first) return [text];

        int cut = Enumerable.Range(first, text.Length - first)
            .Where(i => text[i] == space).DefaultIfEmpty().MinBy(i => Math.Abs(i - text.Length / halves));
        return cut == none ? [text] : [text[..cut].TrimEnd(), text[cut..].TrimStart()];
    }
}

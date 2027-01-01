namespace Boom.Launcher;

internal enum AwardIcon
{
    Ring, Bolt, Spring, Button, Triple, Wing, Claw, Chest, Loop, Speed, Bot, Gem,
    Tool, Crown, Flag, Clock, Wave, Plane, Star, Cup, Arrow, Palm, Dog,
    Shard, Blueprint, Boomerang, Tunnel, Toy,
    Flame, Frost, Elements, Hammer, Card, Ragnium, Gear, Submarine, Racer
}

internal readonly record struct Achievement(int Id, string Category, string Title, string Task,
    string Speaker, string Scene, AwardIcon Icon);

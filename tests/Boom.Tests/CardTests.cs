using Boom.Formats.Ctr;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class CardTests
{
    private const int US_CARD = 1, EU_CARD = 2;
    private const string CRYSTAL = "sc", FIRE = "fi", WORK = "work";

    internal static void RegionalCards()
    {
        var library = new Library(WORK);
        foreach (var game in Game.All.Where(g => !g.WiiU))
        {
            var original = CardProfile.Get(game.Id);
            var us = CardProfile.Get(game.Id, US_CARD);
            var eu = CardProfile.Get(game.Id, EU_CARD);
            Equal(game.ProgramId, original.Program);
            Equal(game.ProgramId, us.Program);
            Equal(false, us.Program == eu.Program);
            Equal(us.Size, eu.Size);
            Equal(false, us.European);
            Equal(true, eu.European);
            Equal(library.Preview(game), library.Preview(game, US_CARD));
            Equal(false, library.Preview(game) == library.Preview(game, EU_CARD));
            Equal(false, library.BuildDirectory(game) == library.BuildDirectory(game, US_CARD));
            Equal(false, library.BuildDirectory(game, US_CARD) == library.BuildDirectory(game, EU_CARD));
            foreach (var card in new[] { original, us, eu })
                Equal(card, CardProfile.Find(game.Id, card.Program, card.Size, card.Header));

            _Reject(() => CardProfile.Find(game.Id, us.Program, us.Size, eu.Header));
            _Reject(() => CardProfile.Find(game.Id, eu.Program, original.Size, eu.Header));
            _Reject(() => CardProfile.Find(game.Id == FIRE ? CRYSTAL : FIRE, us.Program, us.Size, us.Header));
        }
    }

    private static void _Reject(Action test)
    {
        try { test(); }
        catch (InvalidDataException) { return; }

        throw new InvalidOperationException("Accepted mismatched card metadata.");
    }
}

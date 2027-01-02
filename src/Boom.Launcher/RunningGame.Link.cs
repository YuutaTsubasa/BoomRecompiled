using SDL;
using static SDL.SDL3;
using Notice = Boom.Launcher.MenuPipe.Notice;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private const int NOT_FOUND = -1;

        internal int Partner()
        {
            if (!OperatingSystem.IsWindows() || library.QuickLink) return NOT_FOUND;

            var id = Game.All[_selected].Id switch
            {
                MenuPipe.LYRIC => MenuPipe.CRYSTAL,
                MenuPipe.CRYSTAL => MenuPipe.LYRIC,
                _ => null
            };
            int index = Array.FindIndex(Game.All, game => game.Id == id);
            return index >= 0 && _files[index] != null && !view.NeedsBuild[index] &&
                _build.Index != index && !view.Queued[index] ? index : NOT_FOUND;
        }

        internal string WithPartner(int index, Func<GameSession, string> play)
        {
            var game = Game.All[index];
            var files = _files[index]!;
            files.Validate(game);
            preloads.Reset(index);
            return library.Backups(game, files.Version).Play(() =>
            {
                var info = library.Start(game, files);
                info.Environment[MenuPipe.PARTNER] = game.Id;
                using var guest = new GameSession(parent, info);
                return play(guest);
            });
        }
    }

    private sealed partial class RunningGame
    {
        private const string OPENING = "Opening {0}  |  F1 or L3 + R3 to cancel";
        private const string SC_GUIDE = "Shattered Crystal  |  World map > Pause > Connect to Wii U  |  F1 to cancel";
        private const string LC_GUIDE = "Rise of Lyric  |  Load a file > Nintendo 3DS Connect  |  F1 to cancel";
        private const string LINK_FAILED = "Local link unavailable. Check the other game's files and save folder.";
        private string? _linkError;

        private void _ConfigureLink()
        {
            if (session.Lan || !OperatingSystem.IsWindows() || Game.All[selected].Id is not (MenuPipe.LYRIC or MenuPipe.CRYSTAL)) return;

            session.SendLink(menu.Partner() >= 0 ? Notice.LinkEnabled : Notice.LinkQuick);
        }

        private void _CheckLink()
        {
            if (session.Lan || _cancelledAt >= 0 || !session.ReadLink(out var request) || !MenuPipe.LinkRequest(request)) return;

            _Link(request);
        }

        private void _Link(Notice request)
        {
            Notice resultSignal = Notice.LinkAbort;
            try
            {
                int index = menu.Partner();
                if (index < 0) return;

                SDL_SetWindowTitle(window, string.Format(OPENING, Game.All[index].Name));
                string result = menu.WithPartner(index, guest =>
                {
                    resultSignal = _Exchange(guest, request);
                    return SUCCESS_MESSAGE;
                });
                if (result != SUCCESS_MESSAGE) _linkError = result;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                _linkError = LINK_FAILED;
            }
            finally
            {
                session.SendLink(resultSignal);
                SDL_SetWindowTitle(window, TITLE);
                _FlushInput();
            }
        }

        private bool _StartSplit(GameSession guest, bool lyric, long elapsed, out bool split)
        {
            split = guest.Playing;
            if (!split) return elapsed < MenuPipe.StartupTimeoutMs;

            SDL_SetWindowTitle(window, lyric ? SC_GUIDE : LC_GUIDE);
            return session.SendLink(Notice.LinkSplit);
        }

        private bool _PollLink(GameSession guest, LinkExchange link, long now)
        {
            if (session.ReadLink(out var first)) link.Receive(true, first, now);
            if (guest.ReadLink(out var second)) link.Receive(false, second, now);
            return link.Finished(now);
        }

        private void _ClosePartner(GameSession guest)
        {
            guest.Cancel();
            var deadline = _timer.ElapsedMilliseconds + SHUTDOWN_TIMEOUT_MS;
            EventPump.RunUntil(() =>
            {
                EventPump.RunUntil(_EventsDrained);
                return guest.Process.WaitForExit(WAIT_MS) || _timer.ElapsedMilliseconds >= deadline;
            });
        }

        private Notice _Exchange(GameSession guest, Notice request)
        {
            var lyric = Game.All[selected].WiiU;
            var link = new LinkExchange(lyric, session.SendLink, guest.SendLink);
            var started = _timer.ElapsedMilliseconds;
            link.Receive(true, request, started);
            bool split = false;
            bool Pump()
            {
                EventPump.RunUntil(_EventsDrained);
                if (_cancelledAt >= 0 || session.Process.HasExited || guest.Process.WaitForExit(WAIT_MS)) return true;

                var now = _timer.ElapsedMilliseconds;
                if (!split && !_StartSplit(guest, lyric, now - started, out split)) return true;

                return _PollLink(guest, link, now);
            }

            EventPump.RunUntil(Pump);
            _ClosePartner(guest);
            if (link.Success) return Notice.LinkRestore;

            return link.Cancelled ? Notice.LinkBack : Notice.LinkAbort;
        }
    }
}

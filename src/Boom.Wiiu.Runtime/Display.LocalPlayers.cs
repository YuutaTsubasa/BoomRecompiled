using SDL;
using static SDL.SDL3;
using static Boom.Wiiu.VpadButtons;

namespace Boom.Wiiu;

internal static unsafe partial class Display
{
    private sealed partial class LocalPlayers : IDisposable
    {
        private const int FIRST_EXTRA_PLAYER = 1, UNLOADED = -1;
        private static readonly int[] EXTRA_PLAYERS =
            Enumerable.Range(FIRST_EXTRA_PLAYER, PlayerSlots.COUNT - FIRST_EXTRA_PLAYER).ToArray();

        private readonly Dictionary<SDL_JoystickID, nint> _opened = new();
        internal List<nint> Pads { get; } = [];
        private readonly List<nint>[] _assigned = Enumerable.Range(0, PlayerSlots.COUNT).Select(_ => new List<nint>()).ToArray();
        internal readonly ControlMap[] Profiles = Enumerable.Range(0, PlayerSlots.COUNT)
            .Select(i => i == 0 ? GameOverlay.Controls : ControlMap.Gameplay(true)).ToArray();
        private PlayerSlots _slots = null!;
        private int _revision = UNLOADED;
        private readonly Lazy<RemotePlay?> _remote = new(_StartRemote);

        private static RemotePlay? _StartRemote()
        {
            const string open = "BOOM_REMOTE_OPEN", enabled = "1", failed = "[remote] Open in a browser: ";
            var session = RemotePlay.Start(Environment.GetEnvironmentVariable(RemotePlay.SETTING), Log.Write);
            if (session == null || STORY != null || Environment.GetEnvironmentVariable(open) != enabled) return session;

            if (!SDL_OpenURL(session.Address)) Log.Write(failed + session.Address);
            return session;
        }

        internal LocalPlayers(SDL_Window* window)
        {
            _window = window;
            _Reload();
        }

        private void _Reload()
        {
            if (_revision == GameOverlay.Revision) return;

            _revision = GameOverlay.Revision;
            var path = Environment.GetEnvironmentVariable(ControlMap.SETTING);
            if (_slots == null) _slots = PlayerSlots.Load(path);
            else _slots.Reload();
            Array.ForEach(EXTRA_PLAYERS, i =>
                Profiles[i].Load(path == null ? null : PlayerSlots.ControlPath(path, i)));

            _Assign();
        }

        private void _Assign()
        {
            Array.ForEach(_assigned, static list => list.Clear());
            _opened.ToList().ForEach(pair =>
            {
                var owner = _slots.Owner(pair.Key);
                if (owner >= 0) _assigned[owner].Add(pair.Value);
            });
        }

        internal void Refresh()
        {
            _slots.Refresh();
            _Assign();
        }

        internal void Add(SDL_JoystickID id)
        {
            if (_opened.ContainsKey(id)) return;

            var pad = SDL_OpenGamepad(id);
            if (pad == null) return;

            _opened.Add(id, (nint)pad);
            Pads.Add((nint)pad);
            Refresh();
        }

        internal void Remove(SDL_JoystickID id)
        {
            if (!_opened.Remove(id, out var pad)) return;

            Pads.Remove(pad);
            SDL_CloseGamepad((SDL_Gamepad*)pad);
            Refresh();
        }

        internal ControlMap MapFor(SDL_Event e) => (SDL_EventType)e.type switch
        {
            SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN or SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_UP =>
                Profiles[_slots.PlayerFor(e.gbutton.which)],
            SDL_EventType.SDL_EVENT_GAMEPAD_AXIS_MOTION => Profiles[_slots.PlayerFor(e.gaxis.which)],
            _ => Profiles[_slots.KeyboardPlayer]
        };

        internal uint Read(int player, out float lx, out float ly, out float rx, out float ry)
        {
            var buttons = _ReadButtons(Profiles[player], _slots.KeyboardOwner == player, _assigned[player], out lx, out ly, out rx, out ry);
            if (_relative && BitHelper.HasAny(buttons, PLUS)) _ReleaseMouse();
            return buttons;
        }

        internal void PollExtras(bool captured)
        {
            _Reload();
            _UpdateMouse(captured);
            _PollExtra(FIRST_EXTRA_PLAYER, captured);
        }

        internal void PollGuests()
        {
            if (_remote.Value == null) return;

            _PollExtra(FIRST_EXTRA_PLAYER, false);
        }

        private void _PollExtra(int player, bool captured)
        {
            if (player >= PlayerSlots.COUNT) return;

            var connected = STORY == null && (_slots.KeyboardOwner == player || _assigned[player].Count != 0);
            uint buttons = NO_INPUT;
            float lx = NO_INPUT, ly = NO_INPUT, rx = NO_INPUT, ry = NO_INPUT;
            if (!captured && connected) buttons = Read(player, out lx, out ly, out rx, out ry);
            var channel = player - FIRST_EXTRA_PLAYER;
            if (_remote.Value?.Poll(channel, _slots.Disabled(player), captured) is { } pad)
                Misc.SetExtraPad(channel, true, pad.Buttons, pad.Lx, pad.Ly, pad.Rx, pad.Ry);
            else Misc.SetExtraPad(channel, connected, buttons, lx, ly, rx, ry);
            _PollExtra(player + 1, captured);
        }

        public void Dispose()
        {
            if (_remote.IsValueCreated) _remote.Value?.Dispose();
            _ReleaseMouse();
            Pads.ForEach(static pad => SDL_CloseGamepad((SDL_Gamepad*)pad));
            Pads.Clear();
            _opened.Clear();
        }
    }
}

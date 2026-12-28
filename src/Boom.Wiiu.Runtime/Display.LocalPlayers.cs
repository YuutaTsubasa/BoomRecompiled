using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu;

internal static unsafe partial class Display
{
    // The overlay sees every pad. Only gameplay is partitioned by player.
    private sealed partial class LocalPlayers : IDisposable
    {
        private readonly Dictionary<SDL_JoystickID, nint> _opened = new();
        internal List<nint> Pads { get; } = [];
        private readonly List<nint>[] _assigned = Enumerable.Range(0, PlayerSlots.Count).Select(_ => new List<nint>()).ToArray();
        internal readonly ControlMap[] Profiles = Enumerable.Range(0, PlayerSlots.Count)
            .Select(i => i == 0 ? GameOverlay.Controls : ControlMap.Gameplay(true)).ToArray();
        private PlayerSlots _slots = null!;
        private int _revision = -1;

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
            for (var i = 1; i < PlayerSlots.Count; i++)
                Profiles[i].Load(path == null ? null : PlayerSlots.ControlPath(path, i));

            _Assign();
        }

        private void _Assign()
        {
            foreach (var list in _assigned) list.Clear();
            foreach (var (id, pad) in _opened)
            {
                var owner = _slots.Owner(id);
                if (owner >= 0) _assigned[owner].Add(pad);
            }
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
            for (var player = 1; player < PlayerSlots.Count; player++)
            {
                var connected = _slots.KeyboardOwner == player || _assigned[player].Count != 0;
                if (captured || !connected)
                {
                    Misc.SetExtraPad(player - 1, connected, 0, 0, 0, 0, 0);
                    continue;
                }

                var buttons = Read(player, out var lx, out var ly, out var rx, out var ry);
                Misc.SetExtraPad(player - 1, true, buttons, lx, ly, rx, ry);
            }
        }

        public void Dispose()
        {
            _ReleaseMouse();
            foreach (var pad in Pads) SDL_CloseGamepad((SDL_Gamepad*)pad);
            Pads.Clear();
            _opened.Clear();
        }
    }
}

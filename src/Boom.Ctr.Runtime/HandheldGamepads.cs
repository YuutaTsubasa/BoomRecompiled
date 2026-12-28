using SDL;
using static SDL.SDL3;

namespace Boom.Ctr;

internal sealed unsafe class HandheldGamepads : IDisposable
{
    private readonly EmbeddedGamepadInput _input = new();
    private readonly Dictionary<SDL_JoystickID, nint> _opened = new();
    internal List<nint> Handles { get; } = [];

    internal void Update(bool waiting, bool headless, bool launcherForeground) =>
        _input.Update(!waiting && !headless && launcherForeground);

    internal void Add(SDL_JoystickID id)
    {
        if (_opened.ContainsKey(id)) return;

        var pad = SDL_OpenGamepad(id);
        if (pad == null) return;

        _opened.Add(id, (nint)pad);
        Handles.Add((nint)pad);
    }

    internal void Remove(SDL_JoystickID id)
    {
        if (!_opened.Remove(id, out var pad)) return;

        Handles.Remove(pad);
        SDL_CloseGamepad((SDL_Gamepad*)pad);
    }

    public void Dispose()
    {
        _input.Dispose();
        Handles.ForEach(static pad => SDL_CloseGamepad((SDL_Gamepad*)pad));
        Handles.Clear();
        _opened.Clear();
    }
}

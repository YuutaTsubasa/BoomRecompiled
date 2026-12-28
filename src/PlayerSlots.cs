using System.Security.Cryptography;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Boom;

// Instance IDs are process-local. Match the launcher and the running game by
// hardware identity, retaining only a digest in the portable settings.
internal readonly record struct LocalPad(SDL_JoystickID Id, string Name, SDL_GamepadType Type, string Identity)
{
    internal static unsafe LocalPad[] Connected()
    {
        int count;
        var ids = SDL_GetGamepads(&count);
        if (ids == null) return [];

        try
        {
            var result = new LocalPad[count];
            for (var i = 0; i < count; i++)
            {
                var id = ids[i];
                var pad = SDL_GetGamepadFromID(id);
                var name = SDL_GetGamepadNameForID(id) ?? "Controller";
                var serial = pad == null ? null : SDL_GetGamepadSerial(pad);
                var path = string.IsNullOrWhiteSpace(serial) ? SDL_GetGamepadPathForID(id) : serial;
                var identity = $"{SDL_GetGamepadVendorForID(id)}:{SDL_GetGamepadProductForID(id)}:{(string.IsNullOrWhiteSpace(path) ? name : path)}";
                result[i] = new(id, name, SDL_GetGamepadTypeForID(id),
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))));
            }
            return result;
        }
        finally { SDL_free(ids); }
    }
}

internal sealed class PlayerSlots
{
    internal const int Count = 4;
    private const string AUTO = "Auto", OFF = "Disabled", KEYBOARD = "Keyboard", OFFLINE = "Disconnected";
    private readonly record struct Device(LocalPad Pad, string Key, string Label, int Number);
    private readonly string[] _choice = [AUTO, OFF, OFF, OFF];
    private readonly string?[] _prompts = new string?[Count];
    private readonly string? _path;
    private readonly Func<LocalPad[]> _discover;
    private Device[] _devices = [];

    internal static string ControlPath(string path, int player) =>
        player == 0 ? path : Path.ChangeExtension(path, $"p{player + 1}{ControlMap.EXTENSION}");

    internal static PlayerSlots Load(string? path, Func<LocalPad[]>? discover = null) =>
        new(path, discover ?? LocalPad.Connected);

    private PlayerSlots(string? path, Func<LocalPad[]> discover)
    {
        _discover = discover;
        _path = path == null ? null : path + ".players";
        Reload();
    }

    internal void Reload()
    {
        Refresh();
        Array.Fill(_choice, OFF);
        _choice[0] = AUTO;
        Array.Clear(_prompts);
        if (!File.Exists(_path)) return;

        try
        {
            var lines = File.ReadAllLines(_path);
            if (lines.Length != Count) return;

            for (var i = 0; i < Count; i++)
            {
                var fields = lines[i].Split(' ');
                if (fields.Length != 2) continue;
                var key = fields[0];
                if (key == (i == 0 ? AUTO : OFF) || ((key == KEYBOARD || key.StartsWith("pad-", StringComparison.Ordinal))
                    && !_choice.Contains(key))) _choice[i] = key;
                if (fields[1].Length != 0) _prompts[i] = fields[1];
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    internal void Refresh()
    {
        var pads = _discover();
        var next = new List<Device>();
        // Keep a surviving anonymous twin in its slot when its sibling disconnects.
        foreach (var pad in pads)
        {
            var old = Array.Find(_devices, d => d.Pad.Id == pad.Id && d.Pad.Identity == pad.Identity);
            if (old.Key != null) next.Add(old with { Pad = pad });
        }
        foreach (var pad in pads)
        {
            if (next.Exists(d => d.Pad.Id == pad.Id)) continue;
            var n = 1;
            string key;
            do { key = $"pad-{pad.Identity}-{n++}"; } while (next.Exists(d => d.Key == key));
            var number = 1;
            while (next.Exists(d => d.Number == number)) number++;
            next.Add(new(pad, key, pad.Name, number));
        }
        _devices = next.ToArray();
        for (var i = 0; i < _devices.Length; i++)
        {
            var pad = _devices[i].Pad;
            var label = pads.Count(p => p.Name == pad.Name) > 1 ? $"{_devices[i].Number}. {pad.Name}" : pad.Name;
            _devices[i] = _devices[i] with { Label = label };
        }
    }

    internal string Label(int player) => _choice[player] switch
    {
        AUTO or OFF or KEYBOARD => _choice[player],
        var key => Array.Find(_devices, d => d.Key == key).Label ?? OFFLINE
    };

    internal SDL_GamepadType GamepadType(int player) =>
        Array.Find(_devices, d => d.Key == _choice[player]).Pad.Type;

    internal string? Prompt(int player) => _prompts[player];
    internal void SetPrompt(int player, string value) => _Update(player, _choice[player], value);

    internal void Cycle(int player, int delta)
    {
        Refresh();
        var choices = new List<string> { player == 0 ? AUTO : OFF };
        foreach (var key in _devices.Select(d => d.Key).Prepend(KEYBOARD))
            if (_choice[player] == key || !_choice.Contains(key)) choices.Add(key);

        var current = choices.IndexOf(_choice[player]);
        var index = current < 0 ? 0 : (current + Math.Sign(delta) + choices.Count) % choices.Count;
        _Update(player, choices[index], _prompts[player]);
    }

    private void _Update(int player, string choice, string? prompt)
    {
        if (_path != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            var lines = Enumerable.Range(0, Count).Select(i => i == player
                ? $"{choice} {prompt}" : $"{_choice[i]} {_prompts[i]}");
            File.WriteAllLines(_path + ".tmp", lines);
            File.Move(_path + ".tmp", _path, true);
        }
        _choice[player] = choice;
        _prompts[player] = prompt;
    }

    private int _Owner(string key)
    {
        var index = Array.IndexOf(_choice, key);
        return index < 0 && _choice[0] == AUTO ? 0 : index;
    }

    internal int KeyboardOwner => _Owner(KEYBOARD);
    internal int KeyboardPlayer => Math.Max(0, KeyboardOwner);
    internal int PlayerFor(SDL_JoystickID gamepad) => Math.Max(0, Owner(gamepad));
    internal int Owner(SDL_JoystickID gamepad)
    {
        foreach (var d in _devices)
            if (d.Pad.Id == gamepad) return _Owner(d.Key);
        return _choice[0] == AUTO ? 0 : -1;
    }
}

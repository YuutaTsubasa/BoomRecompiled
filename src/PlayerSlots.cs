using System.Security.Cryptography;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Boom;

internal readonly record struct LocalPad(SDL_JoystickID Id, string Name, SDL_GamepadType Type, string Identity)
{
    private const string DEFAULT_NAME = "Controller", HARDWARE_ID = "{0}:{1}:{2}";

    private static unsafe LocalPad _Describe(SDL_JoystickID id)
    {
        var pad = SDL_GetGamepadFromID(id);
        var name = SDL_GetGamepadNameForID(id) ?? DEFAULT_NAME;
        var serial = pad == null ? null : SDL_GetGamepadSerial(pad);
        var path = string.IsNullOrWhiteSpace(serial) ? SDL_GetGamepadPathForID(id) : serial;
        var identity = string.Format(HARDWARE_ID, SDL_GetGamepadVendorForID(id), SDL_GetGamepadProductForID(id),
            string.IsNullOrWhiteSpace(path) ? name : path);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return new(id, name, SDL_GetGamepadTypeForID(id), Convert.ToHexString(digest));
    }

    internal static unsafe LocalPad[] Connected()
    {
        int count;
        var ids = SDL_GetGamepads(&count);
        if (ids == null) return [];

        try
        {
            var pads = new ReadOnlySpan<SDL_JoystickID>(ids, count).ToArray();
            return Array.ConvertAll(pads, _Describe);
        }
        finally { SDL_free(ids); }
    }
}

internal sealed class PlayerSlots
{
    private readonly record struct Device(LocalPad Pad, string Key, string Label, int Number);
    internal const int COUNT = 4;
    private const int PRIMARY = 0, FIRST_NUMBER = 1;
    private const string AUTO = "Auto", OFF = "Disabled", KEYBOARD = "Keyboard", OFFLINE = "Disconnected";
    private const string PAD_PREFIX = "pad-", PAD_KEY = PAD_PREFIX + "{0}-{1}", NUMBERED_NAME = "{0}. {1}";
    private const string PLAYER_SETTINGS = ".players", PROFILE_SUFFIX = "p{0}" + ControlMap.EXTENSION;
    private const string TEMP_SUFFIX = ".tmp";
    private const char SEPARATOR = ' ';
    private static readonly int[] PLAYERS = Enumerable.Range(PRIMARY, COUNT).ToArray();

    private readonly string[] _choice = [AUTO, OFF, OFF, OFF];
    private readonly string?[] _prompts = new string?[COUNT];
    private readonly string? _path;
    private readonly Func<LocalPad[]> _discover;
    private Device[] _devices = [];

    internal static string ControlPath(string path, int player) =>
        player == PRIMARY ? path : Path.ChangeExtension(path, string.Format(PROFILE_SUFFIX, player + FIRST_NUMBER));

    internal static PlayerSlots Load(string? path, Func<LocalPad[]>? discover = null) =>
        new(path, discover ?? LocalPad.Connected);

    private PlayerSlots(string? path, Func<LocalPad[]> discover)
    {
        _discover = discover;
        _path = path == null ? null : path + PLAYER_SETTINGS;
        Reload();
    }

    internal void Reload()
    {
        Refresh();
        Array.Fill(_choice, OFF);
        _choice[PRIMARY] = AUTO;
        Array.Clear(_prompts);
        if (!File.Exists(_path)) return;

        try
        {
            var lines = File.ReadAllLines(_path);
            if (lines.Length != COUNT) return;

            Array.ForEach(PLAYERS, player => _ReadSlot(player, lines[player]));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static string _Default(int player) => player == PRIMARY ? AUTO : OFF;

    private void _ReadSlot(int player, string line)
    {
        if (line.Split(SEPARATOR) is not [var key, var prompt]) return;

        var device = key == KEYBOARD || key.StartsWith(PAD_PREFIX, StringComparison.Ordinal);
        if (key == _Default(player) || (device && !_choice.Contains(key))) _choice[player] = key;
        if (prompt.Length == 0) return;

        _prompts[player] = prompt;
    }

    internal void Refresh()
    {
        const int uniqueNameCount = 1;
        var pads = _discover();
        var next = new List<Device>(pads.Length);
        Array.ForEach(pads, pad =>
        {
            var old = Array.Find(_devices, d => d.Pad.Id == pad.Id && d.Pad.Identity == pad.Identity);
            if (old.Key != null) next.Add(old with { Pad = pad });
        });

        Array.ForEach(pads, pad => _AddNewDevice(next, pad));
        _devices = next.Select(device =>
        {
            var name = device.Pad.Name;
            var label = pads.Count(p => p.Name == name) > uniqueNameCount ? string.Format(NUMBERED_NAME, device.Number, name) : name;
            return device with { Label = label };
        }).ToArray();
    }

    private static void _AddNewDevice(List<Device> devices, LocalPad pad)
    {
        if (devices.Exists(d => d.Pad.Id == pad.Id)) return;

        var candidates = Enumerable.Range(FIRST_NUMBER, devices.Count + FIRST_NUMBER);
        var key = candidates.Select(n => string.Format(PAD_KEY, pad.Identity, n)).First(k => !devices.Exists(d => d.Key == k));
        var number = candidates.First(n => !devices.Exists(d => d.Number == n));
        devices.Add(new(pad, key, pad.Name, number));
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
        var choices = _devices.Select(d => d.Key).Prepend(KEYBOARD)
            .Where(key => _choice[player] == key || !_choice.Contains(key)).Prepend(_Default(player)).ToList();
        var current = choices.IndexOf(_choice[player]);
        const int defaultIndex = 0;
        var index = current < 0 ? defaultIndex : (current + Math.Sign(delta) + choices.Count) % choices.Count;
        _Update(player, choices[index], _prompts[player]);
    }

    private void _Update(int player, string choice, string? prompt)
    {
        if (_path != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            var lines = PLAYERS.Select(i => i == player
                ? choice + SEPARATOR + prompt : _choice[i] + SEPARATOR + _prompts[i]);
            var temporary = _path + TEMP_SUFFIX;
            File.WriteAllLines(temporary, lines);
            File.Move(temporary, _path, true);
        }

        _choice[player] = choice;
        _prompts[player] = prompt;
    }

    private int _Owner(string? key)
    {
        var index = Array.IndexOf(_choice, key);
        return index < 0 && _choice[PRIMARY] == AUTO ? PRIMARY : index;
    }

    internal bool Disabled(int player) => _choice[player] == OFF;
    internal int KeyboardOwner => _Owner(KEYBOARD);
    internal int KeyboardPlayer => Math.Max(PRIMARY, KeyboardOwner);
    internal int PlayerFor(SDL_JoystickID gamepad) => Math.Max(PRIMARY, Owner(gamepad));
    internal int Owner(SDL_JoystickID gamepad) => _Owner(Array.Find(_devices, d => d.Pad.Id == gamepad).Key);
}

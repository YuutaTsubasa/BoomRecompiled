using Boom.Remake.Assets;
using Boom.Remake.Display;
using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private readonly TitleScene?[] _scenes = new TitleScene?[Game.All.Length];
    private readonly (GameFiles? Files, Task<PcmClip>? Load)[] _themes = new (GameFiles?, Task<PcmClip>?)[Game.All.Length];
    private AudioVoice? _voice;
    private GameFiles? _focused;
    private bool? _audio;

    private static PcmClip _Theme(GameFiles files)
    {
        using var disc = GameDisc.Open(files);
        if (files.DiscKey != null)
        {
            var bank = disc.Assets.Single(a => a.Path == WII_MUSIC_BANK);
            return new CueSheet(bank).Decode(disc, bank.Path, TITLE_CUE);
        }

        var events = new FevEvents(disc.Assets.Single(a => a.Path == EVENTS_FILE));
        var track = events.Sample(TITLE_EVENT) ?? throw new InvalidDataException("Missing Music_Title event.");
        return new FsbBank(disc.Assets.Single(a => a.Path == HANDHELD_MUSIC_BANK)).Decode(track);
    }

    private void _Music(int index, GameFiles? files)
    {
        if (files != _focused)
        {
            _StopMusic();
            _focused = files;
        }

        if (files == null) return;

        _audio ??= SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
        if (_audio != true) return;

        ref var theme = ref _themes[index];
        if (theme.Files != files) theme = (files, Task.Run(() => _Theme(files)));
        if (theme.Load is not { IsCompleted: true } load) return;

        try
        {
            _voice ??= new AudioVoice(load.GetAwaiter().GetResult(), MUSIC_VOLUME);
            _voice.Loop();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Title music: " + ex.Message);
            theme.Load = null;
            _StopMusic();
        }
    }

    private void _StopMusic()
    {
        _voice?.Dispose();
        _voice = null;
        _focused = null;
    }

    private void _FinishDecode(int index)
    {
        if (_themes[index].Load is not { } load) return;

        try { load.GetAwaiter().GetResult(); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Title music: " + ex.Message);
            _themes[index] = (null, null);
        }
    }

    partial void _UpdateMedia(GameFiles?[] files, int selected, bool shot)
    {
        if (!shot) _Music(selected, files[selected]);
        Array.ForEach(Game.Indices, i =>
        {
            if (_scenes[i]?.Files != files[i])
            {
                _scenes[i]?.Dispose();
                _scenes[i] = files[i] is { } source ? new TitleScene(source) : null;
            }

            _scenes[i]?.Update(_r, shot);
        });
    }

    partial void _DrawMedia(int index, SDL_FRect panel, ref bool rendered, bool scenery, float expansion)
        => rendered = _scenes[index]?.Draw(_r, panel, scenery, expansion, Game.All[index].Id == CRYSTAL_ID) == true;

    partial void _AdvanceTitle(int index)
    {
        _scenes[index]?.Update(_r, false);
        _voice?.Loop();
    }

    partial void _DrawBrand(int index, ref bool rendered)
    {
        var scene = _scenes[index];
        if (scene is not { Ready: true }) return;

        var clip = new SDL_Rect { x = ORIGIN, y = ORIGIN, w = CLIP_WIDTH, h = CLIP_HEIGHT };
        SDL_SetRenderClipRect(_r, &clip);
        if (index == CRYSTAL_INDEX) scene.DrawLogo(_r, -CRYSTAL_OFFSET_X, -CRYSTAL_OFFSET_Y, CRYSTAL_WIDTH);
        else scene.DrawLogo(_r, LOGO_LEFT, index == ICE_INDEX ? ICE_TOP : LYRIC_TOP, LOGO_WIDTH);
        SDL_SetRenderClipRect(_r, null);
        rendered = true;
    }

    partial void _PauseMedia(bool release)
    {
        _StopMusic();
        if (!release) return;

        Array.ForEach(Game.Indices, i =>
        {
            _scenes[i]?.Dispose();
            _scenes[i] = null;
            _FinishDecode(i);
            if (_themes[i].Load == null) _themes[i] = (null, null);
        });
        if (_audio == true) SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
        _audio = null;
    }

    partial void _ResetMedia(int index)
    {
        _scenes[index]?.Dispose();
        _scenes[index] = null;
        _FinishDecode(index);
        _themes[index] = (null, null);
    }
}

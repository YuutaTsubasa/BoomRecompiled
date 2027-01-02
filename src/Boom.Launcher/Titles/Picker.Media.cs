using Boom.Titles;
using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private readonly TitleScene?[] _scenes = new TitleScene?[Game.All.Length];
    private readonly (GameFiles? Files, Task<TitleTheme>? Load)[] _themes = new (GameFiles?, Task<TitleTheme>?)[Game.All.Length];
    private AudioVoice? _voice;
    private GameFiles? _focused;
    private bool? _audio;
    private float _musicGain;
    private readonly BackgroundPlayback _titlePlayback = new(static _ => { });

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
        if (theme.Files != files)
        {
            if (!TitleScene.IsWiiU(files)) theme = (files, Task.Run(() => TitleTheme.Load(files)));
            else if (_scenes[index]?.Music is { } music) theme = (files, Task.FromResult(music));
            else return;
        }

        if (theme.Load is not { IsCompleted: true } load) return;

        try
        {
            _titlePlayback.Options = new(false, false, MusicSetting);
            _titlePlayback.Update(SDL_GetKeyboardFocus() == SDL_GetRenderWindow(_r), false, false, SDL_GetTicks());
            var gain = MUSIC_VOLUME * _titlePlayback.MusicGain(false);
            if (_voice == null) _voice = load.GetAwaiter().GetResult().Play(gain);
            else if (_musicGain != gain) _voice.SetGain(gain);
            _musicGain = gain;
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
        Array.ForEach(Game.Indices, i =>
        {
            if (Game.All[i].WiiU && MobileHost.Active && (Page == Page.Games || Page == Page.Title && i != selected)) return;

            _UpdateScene(i, files[i], shot);
            if (!MobileHost.Active && !shot && Page == Page.Games && (Game.All[i].WiiU || i == selected))
                _scenes[i]?.UpdateSettings(_r, false, SETTINGS_HEADING, CONTROLS_HEADING, PREVIEW_LABEL);
        });
        if (Page != Page.Games && files[selected] != null)
            _scenes[selected]?.UpdateSettings(_r, shot, SETTINGS_HEADING, CONTROLS_HEADING, PREVIEW_LABEL);

        if (shot || InGame) return;

        _Music(selected, Game.All[selected].WiiU && MobileHost.Active ? null : files[selected]);
    }

    private void _UpdateScene(int i, GameFiles? files, bool shot)
    {
        if (_scenes[i]?.Files != files)
        {
            _scenes[i]?.Dispose();
            _scenes[i] = files == null
                ? null
                : Game.All[i].WiiU && MobileHost.Active
                    ? TitleScene.ForArtwork(files)
                    : new TitleScene(files, NeedsBuild[i] ? null : TitleWorker.Start);
        }

        _scenes[i]?.Update(_r, shot);
        if (!Game.All[i].WiiU || _scenes[i] is not { Error: not null, Still: false } failed) return;

        _scenes[i] = new TitleScene(failed.Files);
        _scenes[i]!.Update(_r, shot);
    }

    partial void _DrawMedia(int index, SDL_FRect panel, ref bool rendered, bool scenery, float expansion)
        => rendered = _scenes[index]?.Draw(_r, panel, scenery, expansion, Game.All[index].Id == CRYSTAL_ID) == true;

    partial void _AdvanceTitle(int index)
    {
        _scenes[index]?.Update(_r, false);
        _scenes[index]?.UpdateSettings(_r, false, SETTINGS_HEADING, CONTROLS_HEADING, PREVIEW_LABEL);
        _voice?.Loop();
    }

    private void _GamePrompt(int index, TitlePrompt prompt, float centerY, float size, float limit)
    {
        var area = new SDL_FRect { x = CENTER_X - limit / HALVES, y = centerY - size / HALVES, w = limit, h = size };
        if (_scenes[index]?.DrawPrompt(_r, area, prompt) == true) return;

        var top = prompt == TitlePrompt.PressStart ? PROMPT_TEXT_TOP : LOADING_TOP;
        _Text(CENTER_X, top, size, TitleScene.Caption(prompt), WHITE, limit, Face.BlackItalic);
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

        _ReleasePreview();

        Array.ForEach(Game.Indices, i =>
        {
            _scenes[i]?.Dispose();
            _scenes[i] = null;
            _FinishDecode(i);
            if (_themes[i].Load == null || Game.All[i].WiiU) _themes[i] = (null, null);
        });
        if (_audio == true) SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
        _audio = null;
    }

    partial void _ResetMedia(int index)
    {
        if (_focused != null && _scenes[index]?.Files == _focused) _StopMusic();
        if (index == _previewIndex) _ReleasePreview();
        _scenes[index]?.Dispose();
        _scenes[index] = null;
        _FinishDecode(index);
        _themes[index] = (null, null);
    }
}

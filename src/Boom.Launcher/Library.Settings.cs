using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Boom.Formats;
using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal sealed partial class Library
{
    private const string VIDEO_SETTING = ".video", SEPARATOR = " ";
    internal VideoOptions Video(Game game)
    {
        var options = VideoOptions.Parse(_ReadSetting(game, VIDEO_SETTING)?.Split(SEPARATOR) ?? []);
        return game.WiiU && !MobileHost.Active ? options : options with { DoubleTv = false, DoubleShadows = false };
    }
    internal void SaveVideo(Game game, VideoOptions options)
    {
        var args = new List<string>();
        options.Append(args);
        _SaveSetting(game, VIDEO_SETTING, string.Join(SEPARATOR, args));
    }

    private const string PROMPT_SETTING = "prompts";
    internal PromptStyle Prompts => Enum.TryParse<PromptStyle>(_ReadSetting(PROMPT_SETTING), out var style)
        && Enum.IsDefined(style) ? style : PromptStyle.Auto;
    internal void SavePrompts(PromptStyle value) => _SaveSetting(PROMPT_SETTING, value.ToString());

    private const int NO_BOUNCES = 0;
    private string _awardsPath => Path.GetFullPath(Path.Combine(work, SETTINGS_DIRECTORY, LyricRecord.FILE_NAME));
    internal LyricRecord Achievements => LyricRecord.Read(_awardsPath);
    internal LyricAwards Awards => Achievements.Reward;

    internal bool RecordAwards(LyricProgress?[] slots, bool clear = false) =>
        LyricRecord.Update(_awardsPath, LyricRecord.FromSlots(slots), NO_BOUNCES, clear, out _, out _);

    private string _RecordPath(HandheldSet set) => Path.GetFullPath(Path.Combine(work, SETTINGS_DIRECTORY, set.FileName));

    internal bool RecordHandheld(HandheldSet set, int[] earned, bool clear, out HandheldRecord record) =>
        HandheldRecord.Update(set, _RecordPath(set), earned, clear, out record, out _);

    internal void CheckAwards(Game game, int version)
    {
        if (MobileHost.Active) return;

        var folder = SaveFolder(game, version);
        if (game.WiiU) RecordAwards(LyricProgress.Slots(folder));
        else if (game.Id == MenuPipe.CRYSTAL)
            RecordHandheld(HandheldSet.CRYSTAL, CrystalProgress.Awards(folder).Earned, false, out _);
        else RecordHandheld(HandheldSet.FIRE, FireProgress.Awards(folder).Earned, false, out _);
    }

    internal (LyricAwards Awards, RunSpeed Hub, RunSpeed Stage) Movement
    {
        get
        {
            var awards = Awards;
            RunSpeed Speed(MovementReward reward) =>
                reward.Locked(awards) ? RunSpeed.Off : RunSpeeds.Parse(_ReadSetting(reward.Setting));

            return (awards, Speed(MovementReward.HUB), Speed(MovementReward.STAGE));
        }
    }

    internal void SaveFasterHub(RunSpeed value) => _SaveSetting(MovementReward.HUB.Setting, value.Value());
    internal void SaveFasterStage(RunSpeed value) => _SaveSetting(MovementReward.STAGE.Setting, value.Value());

    private const string NATIVE_60_SETTING = "rol.native-60";
    internal bool Native60 => bool.TryParse(_ReadSetting(NATIVE_60_SETTING), out var enabled) && enabled;
    internal void SaveNative60(bool value) => _SaveSetting(NATIVE_60_SETTING, value.ToString());

    private void _AppendSettings(Game game, int version, ICollection<string> args, bool lan)
    {
        var video = Video(game);
        if (!lan && game.WiiU && version == WiiUContent.BASE_VERSION && Native60)
        {
            args.Add(LiveOptions.NATIVE_60);
            video = video with { Rate = VideoOptions.NATIVE };
        }

        video.Append(args);
        if (lan) return;

        CheckAwards(game, version);
        if (game.WiiU) _AppendLyricOptions(args, version);
        else
        {
            args.Add(RESOLUTION_OPTION);
            args.Add(Resolution(game).ToString());
        }
    }

    private const string LANGUAGE_SETTING = "rol.language";
    internal Wiiu.LyricLanguage Language => Wiiu.LyricLanguages.Parse(_ReadSetting(LANGUAGE_SETTING));
    internal void SaveLanguage(Wiiu.LyricLanguage value) => _SaveSetting(LANGUAGE_SETTING, value.ToString());

    private const string KNUCKLES_SETTING = "rol.knuckles-jump-fix";
    internal bool KnucklesFix => bool.TryParse(_ReadSetting(KNUCKLES_SETTING), out var enabled) && enabled;
    internal void SaveKnucklesFix(bool value) => _SaveSetting(KNUCKLES_SETTING, value.ToString());

    private void _AppendLyricOptions(ICollection<string> args, int version)
    {
        void AppendSpeed(string option, RunSpeed speed)
        {
            if (speed == RunSpeed.Off) return;

            args.Add(option);
            args.Add(speed.Value());
        }

        var movement = Movement;
        var language = Language;
        if (language != Wiiu.LyricLanguage.English)
        {
            args.Add(Wiiu.LyricLanguages.OPTION);
            args.Add(language.ToString());
        }

        AppendSpeed(LiveOptions.HUB, movement.Hub);
        AppendSpeed(LiveOptions.STAGE, movement.Stage);
        if (version == WiiUContent.BASE_VERSION && KnucklesFix) args.Add(Wiiu.Runtime.KNUCKLES_FIX);
        args.Add(LyricProgress.OPTION);
        args.Add(Path.GetFullPath(Path.Combine(work, SETTINGS_DIRECTORY, LyricProgress.SETTING)));
        Wiiu.CrystalLink.Append(args, CrystalTier());
    }

    private const string DLC_SETTING = "rol.dlc";
    internal (string? Folder, string? Ticket) AddOn
    {
        get
        {
            if (_ReadSetting(DLC_SETTING) is not { } json) return default;

            try
            {
                return JsonSerializer.Deserialize<string?[]>(json) is [string folder, var ticket] ? (folder, ticket) : default;
            }
            catch (JsonException) { return default; }
        }
    }
    internal void SaveAddOn(string? folder, string? ticket) =>
        _SaveSetting(DLC_SETTING, JsonSerializer.Serialize(new[] { folder, ticket }));

    private const int DUAL_CORE = 2;
    private const string TIERED_PGO = "DOTNET_TieredPGO", LEGACY_PGO = "COMPlus_TieredPGO", PGO_OFF = "0";
    private static bool LinuxDesktopX64 => OperatingSystem.IsLinux() && !MobileHost.Active &&
        RuntimeInformation.ProcessArchitecture == Architecture.X64;

    internal static void ConfigureGameJit(Game game, ProcessStartInfo info, int processors, bool linuxDesktopX64)
    {
        if (!linuxDesktopX64 || processors != DUAL_CORE || !game.WiiU || RequestsVulkan(info)) return;

        var environment = info.Environment;
        if (environment.ContainsKey(LEGACY_PGO) || environment.ContainsKey(MESA_DRIVER)) return;

        environment.TryAdd(TIERED_PGO, PGO_OFF);
    }

    private const int LEVEL_PROFILE_SECONDS = 30;
    private const string PROFILE_DELAY = "DOTNET_MultiCoreJitProfileWriteDelay";
    private const string LEGACY_PROFILE_DELAY = "COMPlus_MultiCoreJitProfileWriteDelay";
    private const string HEX_SECONDS = "X";

    internal static void ConfigureLevelProfile(Game game, IDictionary<string, string?> environment)
    {
        if (!game.WiiU || !OperatingSystem.IsWindows() || environment.ContainsKey(LEGACY_PROFILE_DELAY)) return;

        environment.TryAdd(PROFILE_DELAY, LEVEL_PROFILE_SECONDS.ToString(HEX_SECONDS, System.Globalization.CultureInfo.InvariantCulture));
    }

    private void _ConfigureEnvironment(Game game, IDictionary<string, string?> environment, bool lan)
    {
        ExtraPages.ClearRoom(environment);
        environment[ControlMap.SETTING] = ControlPath(game);
        environment[DisplayPair.SETTINGS] = _DisplaysPath(game);
        if (lan)
        {
            environment.Remove(LyricRecord.SETTING);
            environment.Remove(LyricAddOn.FOLDER_SETTING);
            environment.Remove(LyricAddOn.TICKET_SETTING);
            environment.Remove(ModLibrary.SETTING);
            return;
        }

        environment[ModLibrary.SETTING] = Mods(game).Root;
        if (game.WiiU) _ConfigureAddOn(environment);
        if (game.WiiU && !MobileHost.Active)
        {
            environment[LyricRecord.SETTING] = _awardsPath;
            environment[LyricRecord.FONT_ROOT] = AppContext.BaseDirectory;
        }

        if (!game.WiiU && !MobileHost.Active)
        {
            var set = game.Id == MenuPipe.CRYSTAL ? HandheldSet.CRYSTAL : HandheldSet.FIRE;
            environment[set.Setting] = _RecordPath(set);
            environment[set.FontRoot] = AppContext.BaseDirectory;
        }

        ConfigureLevelProfile(game, environment);
    }

    private void _ConfigureAddOn(IDictionary<string, string?> environment)
    {
        var (folder, ticket) = AddOn;
        environment[LyricAddOn.FOLDER_SETTING] = folder;
        environment[LyricAddOn.TICKET_SETTING] = ticket;
    }

    internal bool AccurateCompletion => bool.TryParse(_ReadSetting(LyricProgress.SETTING), out var enabled) && enabled;
    internal void SaveAccurateCompletion(bool value) => _SaveSetting(LyricProgress.SETTING, value.ToString());

    private const string QUICK_LINK = "quick-link";
    internal bool QuickLink => bool.TryParse(_ReadSetting(QUICK_LINK), out var quick) && quick;
    internal void SaveQuickLink(bool value) => _SaveSetting(QUICK_LINK, value.ToString());

    private const string WINDOW_SETTING = "fullscreen";
    internal bool Fullscreen => bool.TryParse(_ReadSetting(WINDOW_SETTING), out var enabled) && enabled;
    internal void SaveFullscreen(bool enabled) => _SaveSetting(WINDOW_SETTING, enabled.ToString());

    internal MusicOptions Music => MusicOptions.Parse(_ReadSetting(MusicOptions.MODE), _ReadSetting(MusicOptions.REDUCTION));
    internal void SaveMusicMode(MusicMode value) => _SaveSetting(MusicOptions.MODE, value.ToString());
    internal void SaveReduction(MusicReduction value) => _SaveSetting(MusicOptions.REDUCTION, value.ToString());
    internal bool MuteInBackground => bool.TryParse(_ReadSetting(BackgroundOptions.MUTE), out var mute) && mute;
    internal bool PauseInBackground => bool.TryParse(_ReadSetting(BackgroundOptions.PAUSE), out var pause) && pause;
    internal void SaveMuteInBackground(bool value) => _SaveSetting(BackgroundOptions.MUTE, value.ToString());
    internal void SavePauseInBackground(bool value) => _SaveSetting(BackgroundOptions.PAUSE, value.ToString());

    private string? _ReadSetting(Game game, string extension) => _ReadSetting(game.Id + extension);
    private string? _ReadSetting(string name)
    {
        try { return File.ReadAllText(Path.Combine(work, SETTINGS_DIRECTORY, name)).Trim(); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private void _SaveSetting(Game game, string extension, string value) => _SaveSetting(game.Id + extension, value);
    private void _SaveSetting(string name, string value)
    {
        var path = Path.Combine(work, SETTINGS_DIRECTORY, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + TEMPORARY_EXTENSION, value);
        File.Move(path + TEMPORARY_EXTENSION, path, true);
    }
}

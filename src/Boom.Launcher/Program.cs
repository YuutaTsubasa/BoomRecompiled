using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private const int NO_HANDLE = 0;
    private const string STARTUP_ERROR = "Could not start the game.", SOLUTION_FILE = "BoomRecompiled.slnx";
    private const string WORK_DIRECTORY = "__work__", SCREENSHOT_OPTION = "--screenshot";
    private const int ARGUMENT_SKIP = 1, FAILURE = 1;
    private const string TITLE = "Sonic Boom Recompiled";
    private const int VSYNC_INTERVAL = 1;
    private const string PRELOAD_OPTION = "--no-preload";
    private const string VULKAN_OPTION = "--vulkan-launcher", VULKAN_DRIVER = "vulkan";
    private const int NO_PARENT = 0, SUCCESS = 0;
    private const string WII_FILTER = "Rise of Lyric (WUX)", CTR_FILTER = "Decrypted 3DS image";
    private const string WII_PATTERN = "wux", CTR_PATTERN = "cci;3ds";
    private const string DISC_FILTER = "Wii U disc key (16 bytes)", DISC_PATTERN = "disckey;key;bin";
    private const string COMMON_FILTER = "Wii U common key (16 bytes)", COMMON_PATTERN = "key;bin";
    private const string TERMINATOR = "\0";
    private const int NO_CONTEXT = 0, FILTER_COUNT = 1, PUMP_DELAY_MS = 12;

    private static string? _FindRoot(string start)
    {
        return _FindProject(new DirectoryInfo(start));
    }

    private static string? _FindProject(DirectoryInfo? d)
    {
        if (d == null) return null;

        if (LocalBuild.Package(d.FullName) || File.Exists(Path.Combine(d.FullName, SOLUTION_FILE)) ||
            Directory.Exists(Path.Combine(d.FullName, WORK_DIRECTORY))) return d.FullName;

        return _FindProject(d.Parent);
    }

    private static SDL_Renderer* _CreateRenderer(SDL_Window* window, bool vulkan)
    {
        if (!vulkan) return SDL_CreateRenderer(window, (string?)null);

        var renderer = SDL_CreateRenderer(window, VULKAN_DRIVER);
        if (renderer == null)
        {
            Console.Error.WriteLine($"[launcher] Vulkan unavailable: {SDL_GetError()}");
            renderer = SDL_CreateRenderer(window, (string?)null);
        }

        if (renderer != null) Console.Error.WriteLine($"[launcher] Renderer: {SDL_GetRendererName(renderer)}");

        return renderer;
    }

    internal static int Main(string[] args)
    {
        var message = BeginSession();
        var root = LocalBuild.Available
            ? AppContext.BaseDirectory
            : MobileHost.Active
                ? Directory.GetCurrentDirectory()
                : _FindRoot(AppContext.BaseDirectory) ?? _FindRoot(Environment.CurrentDirectory) ?? AppContext.BaseDirectory;
        var library = new Library(Path.Combine(root, WORK_DIRECTORY));
#if BOOM_PORTABLE
        if (args.FirstOrDefault() is LocalBuild.PREPARE or LocalBuild.RUN or MobileJob.ANDROID or MobileJob.IOS or MobileJob.PERSONALIZE) return PortableHost.Run(library, args);

#endif
        if (args.FirstOrDefault() == TitleWorker.Option) return TitleWorker.Run(library, args);

        var shot = args.SkipWhile(a => a != SCREENSHOT_OPTION).Skip(ARGUMENT_SKIP).FirstOrDefault();

        if (MobileHost.Active)
        {
            const string enabled = "1";
            if (MobileHost.Android) SDL_SetHint(SDL_HINT_ANDROID_TRAP_BACK_BUTTON, enabled);
            SDL_SetHint(SDL_HINT_TOUCH_MOUSE_EVENTS, enabled);
        }

        if (!SDL_Init(BitHelper.PickerDevices())) return FAILURE;

        try
        {
            var window = SDL_CreateWindow(TITLE, Picker.Width, Picker.Height,
                BitHelper.PickerWindow(shot != null));
            if (window == null) return FAILURE;

            if (MobileHost.Android && shot != null) return _CapturePicker(window, root, library, shot, message);

            var renderer = _CreateRenderer(window, args.Contains(VULKAN_OPTION));
            if (renderer == null) return FAILURE;

            SDL_SetRenderVSync(renderer, VSYNC_INTERVAL);
            return _RunPicker(window, renderer, root, library, shot, message, args.Contains(PRELOAD_OPTION));
        }
        finally { SDL_Quit(); }
    }

    private static int _CapturePicker(SDL_Window* window, string root, Library library, string shot, string message)
    {
        int w, h;
        if (!SDL_GetWindowSizeInPixels(window, &w, &h)) return FAILURE;

        var surface = SDL_CreateSurface(w, h, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888);
        if (surface == null) return FAILURE;

        try
        {
            var renderer = SDL_CreateSoftwareRenderer(surface);
            if (renderer == null) return FAILURE;

            try { return _RunPicker(window, renderer, root, library, shot, message, true); }
            finally { SDL_DestroyRenderer(renderer); }
        }
        finally { SDL_DestroySurface(surface); }
    }

    private static int _RunPicker(SDL_Window* window, SDL_Renderer* renderer, string root,
        Library library, string? shot, string message, bool noPreload)
    {
        using var view = new Picker(renderer);
        if (!MobileHost.Active) view.LoadControls(library);
        var parent = OperatingSystem.IsWindows() ? _WindowHandle(window) : NO_PARENT;
        var disabled = MobileHost.Active || noPreload || parent == NO_PARENT && !MenuPipe.UseForLauncher;
        using var preloads = new Preloads(parent, library.Start, disabled);
        using var menu = new Menu(window, renderer, parent, root, library, view, preloads, shot, message);
        menu.RestoreMode();
        menu.LoadPreviews();
        EventPump.RunUntil(menu.Frame);
        return SUCCESS;
    }

    private static GameFiles? _ChooseFiles(SDL_Window* window, Game game, string folder)
    {
        var path = _Choose(window, game.WiiU ? WII_FILTER : CTR_FILTER,
            game.WiiU ? WII_PATTERN : CTR_PATTERN, folder);
        if (path == null) return null;

        var files = GameFiles.FromImage(game, path);
        if (!game.WiiU) return files;

        var besideImage = Path.GetDirectoryName(files.Image)!;
        var disc = files.DiscKey ?? _Choose(window, DISC_FILTER, DISC_PATTERN, besideImage);
        if (disc == null) return null;

        var common = files.CommonKey ?? _Choose(window, COMMON_FILTER, COMMON_PATTERN, besideImage);
        return common == null ? null : new GameFiles(files.Image, disc, common);
    }

    private static volatile bool _choosing;
    private static string? _choice;
    private static bool _failed;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void _Chosen(nint data, byte** paths, int filter)
    {
        _failed = paths == null;
        _choice = paths == null || *paths == null ? null : Marshal.PtrToStringUTF8((nint)paths[0]);
        _choosing = false;
    }

    private static string? _Choose(SDL_Window* window, string label, string pattern, string folder)
    {
        var initial = Directory.Exists(folder) ? folder + Path.DirectorySeparatorChar : null;
        _choosing = true;
        fixed (byte* location = initial == null ? null : Encoding.UTF8.GetBytes(initial + TERMINATOR))
        fixed (byte* name = Encoding.UTF8.GetBytes(label + TERMINATOR), extensions = Encoding.UTF8.GetBytes(pattern + TERMINATOR))
        {
            var filter = new SDL_DialogFileFilter { name = name, pattern = extensions };
            SDL_ShowOpenFileDialog(&_Chosen, NO_CONTEXT, window, &filter, FILTER_COUNT, location, false);
            EventPump.RunUntil(() =>
            {
                if (!_choosing) return true;

                SDL_PumpEvents();
                SDL_Delay(PUMP_DELAY_MS);
                return false;
            });
        }

        _FlushInput();
        if (_failed) throw new InvalidOperationException("Could not open the file picker.");

        return _choice;
    }

    private static void _FlushInput()
    {
        SDL_PumpEvents();
        SDL_FlushEvent((uint)SDL_EventType.SDL_EVENT_KEY_DOWN);
        SDL_FlushEvent((uint)SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN);
        SDL_FlushEvent((uint)SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN);
    }

    private static nint _WindowHandle(SDL_Window* window)
    {
        fixed (byte* key = SDL_PROP_WINDOW_WIN32_HWND_POINTER)
            return SDL_GetPointerProperty(SDL_GetWindowProperties(window), key, NO_HANDLE);
    }

    private static string _Launch(Menu menu, SDL_Window* window, nint parent, Picker view, int selected, ProcessStartInfo info, GameSession? preload)
    {
        if (parent == 0 && !MenuPipe.UseForLauncher) throw new InvalidOperationException("Cannot find the launcher window.");

        if (preload != null)
        {
            using (preload)
                if (_Run(menu, window, preload, view, selected) is { } result) return result;
        }

        view.Loading(selected, false);
        using var session = new GameSession(parent, info);
        return _Run(menu, window, session, view, selected) ?? STARTUP_ERROR;
    }

    private static string? _Run(Menu menu, SDL_Window* window, GameSession session, Picker view, int selected)
    {
        var game = new RunningGame(menu, window, session, view, selected);
        try
        {
            EventPump.RunUntil(game.Finished);
            return game.Result;
        }
        finally
        {
            menu.EndSettings();
            game.RestoreWindow();
            if (game.Hidden)
            {
                SDL_ShowWindow(window);
                SDL_RaiseWindow(window);
            }

            _FlushInput();
        }
    }
}

using Boom.Tests;

if (ShaderTests.RunReadback(args)) return;

Action[] tests =
[
    ArmTests.DiscoverMixedModeCalls,
    ArmTests.ConditionalArmBranches,
    ArmTests.ThumbInstructionWidths,
    ArmTests.ThumbSignedBranchTargets,
    ArmTests.ThumbCallAlignment,
    PowerPcTests.RelativeAndAbsoluteBranches,
    PowerPcTests.ConditionalBranches,
    PowerPcTests.IndirectTransfers,
    CpuTests.ArithmeticFlags,
    CpuTests.ShiftBoundaries,
    CpuTests.RegisterAliasing,
    CpuTests.ConditionRegister,
    TitleTests.StandaloneTitles,
    MenuTests.StickChords,
    MenuTests.SeparateSticks,
    MenuTests.MenuNavigation,
    MenuTests.MenuExit,
    NativePauseTests.NativePause,
    NativePauseTests.TouchRows,
    NativePauseTests.TouchPage,
    MenuTests.SettingsClicks,
    NativePauseTests.HandheldNavigation,
    NativePauseTests.LyricNavigation,
    TitleTests.LyricPlayback,
    TitleTests.InvalidLyricStream,
    DisplayTests.LayoutSelection,
    DisplayTests.Letterboxing,
    DisplayTests.StageHints,
    DisplayTests.SeparateScreens,
    DisplayTests.MonitorAssignments,
    PlatformTests.PerGameDisplays,
    ShaderTests.PicaInterface,
    ShaderTests.Gx2Interface,
    ShaderTests.LcdComposition,
    ShaderTests.DisplayTransfers,
    LcdHistoryTests.TransferLifetime,
    LcdHistoryTests.LatchTiming,
    LcdHistoryTests.IndependentScreens,
    ShaderTests.TexturedDraws,
    ShaderTests.TextureBindings,
    ShaderTests.LightingPayload,
    ShaderTests.ReplayContinuity,
    PlatformTests.GuestMemoryMapping,
    PlatformTests.PerGameRenderer,
    PlatformTests.NativeRenderer,
    PlatformTests.VulkanLayouts,
    PlatformTests.MenuNotifications,
    PlatformTests.CancelBeforeConnect,
    PlatformTests.GpuShutdown,
    FormatTests.StreamBoundaries,
    FormatTests.BackwardCompression
];

Array.ForEach(tests, test =>
{
    test();
    Console.WriteLine($"PASS {test.Method.Name}");
});
Console.WriteLine($"{tests.Length} tests passed.");
if (args.Contains(ShaderTests.VALIDATE_OPTION)) ShaderTests.Validate();

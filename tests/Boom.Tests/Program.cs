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
    PowerPcTests.PartitionedCalls,
    PowerPcTests.NonlocalReturn,
    CpuTests.ArithmeticFlags,
    CpuTests.ShiftBoundaries,
    CpuTests.RegisterAliasing,
    CpuTests.ConditionRegister,
    TitleTests.PickerResizing,
    TitleTests.StandaloneTitles,
    TitleTests.BootArtwork,
    TitleTests.LocalGameImport,
    TitleTests.PortableCompiler,
    IosTransferTests.Run,
    AndroidExportTests.Run,
    ControlTests.Profiles,
    ControlTests.Edits,
    ControlTests.TriggerEdges,
    ControlTests.EmbeddedGamepadFocus,
    PromptTests.PhysicalButtons,
    PromptTests.MenuDefaults,
    MenuTests.PickerShortcut,
    MenuTests.NativeMenuInput,
    MenuTests.StickChords,
    MenuTests.SeparateSticks,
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
    ShaderTests.Gx2ProgramCache,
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
    HostTests.SharedHostPage,
    HostTests.AndroidLauncher,
    HostTests.IosLauncher,
    HostTests.LauncherDisconnect,
    PlatformTests.PerGameRenderer,
    PlatformTests.NativeRenderer,
    PlatformTests.VulkanLayouts,
    PlatformTests.MenuNotifications,
    PlatformTests.SettingsRoundTrips,
    PlatformTests.SettingsSignals,
    PlatformTests.CancelBeforeConnect,
    PlatformTests.EmbeddedPerformanceFocus,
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

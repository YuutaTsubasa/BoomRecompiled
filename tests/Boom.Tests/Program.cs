using Boom.Tests;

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
    DisplayTests.LayoutSelection,
    DisplayTests.Letterboxing,
    PlatformTests.GuestMemoryMapping,
    PlatformTests.PerGameRenderer,
    PlatformTests.MenuNotifications,
    PlatformTests.CancelBeforeConnect,
    FormatTests.StreamBoundaries,
    FormatTests.BackwardCompression
];

Array.ForEach(tests, test =>
{
    test();
    Console.WriteLine($"PASS {test.Method.Name}");
});
Console.WriteLine($"{tests.Length} tests passed.");

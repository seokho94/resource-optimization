using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Startup;
using Nimbus.Testing.Fakes;

namespace Nimbus.Modules.Tests;

/// <summary>사용자 범위(HKCU): 모든 Run 항목을 사용 안 함으로 바꿨다가 원래 바이트로 되돌린다.</summary>
public class StartupAppsUserRoundTripTests : ModuleRoundTripTests<StartupAppsModule>
{
    protected override StartupAppsModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env) => StartupSeeds.SeedUser(env);

    protected override Selection CreateSelection(ScanResult scan) =>
        new([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual);
}

/// <summary>시스템 범위(HKLM 64비트·32비트 Run): 상승 작업자 컨텍스트(Host=Elevated, Scope=Machine)에서 같은 왕복을 한다.</summary>
public class StartupAppsMachineRoundTripTests : ModuleRoundTripTests<StartupAppsModule>
{
    protected override StartupAppsModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env) => StartupSeeds.SeedMachine(env);

    protected override Selection CreateSelection(ScanResult scan) =>
        new([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual);
}

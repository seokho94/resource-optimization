using System.Text;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Core.Policy;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Health;
using Nimbus.Testing.Fakes;
using Xunit;
using PolicyDecision = Nimbus.Engine.Model.PolicyDecision;

namespace Nimbus.Modules.Tests;

internal static class Win10Seeds
{
    public const string Win10Build = "10.0.19045.0";
    public const string Win11Build = "10.0.26300.0";

    public static void Win10(ModuleTestEnvironment env)
    {
        env.OsBuild = Win10Build;
        env.Host = HostKind.Elevated;
        env.Scope = ChangeScope.Machine;
    }

    public static void Dword(ModuleTestEnvironment env, string key, string name, uint value) =>
        env.Registry.Seed("HKLM", "64", key, name, "REG_DWORD", BitConverter.GetBytes(value));

    public static void Cpu(ModuleTestEnvironment env, string name) =>
        env.Registry.Seed("HKLM", "64", @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "REG_SZ",
            Encoding.Unicode.GetBytes(name + "\0"));

    public static void SecureBoot(ModuleTestEnvironment env, uint value) =>
        Dword(env, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", value);

    /// <summary>위험 설정 세 가지를 모두 켠 PC: wuauserv 사용 안 함, Defender 정책 두 값 = 1, Defender 외 백신 없음.</summary>
    public static void AllRisky(ModuleTestEnvironment env)
    {
        env.Services.AddService("wuauserv", false, "Disabled");
        Dword(env, RiskyRestoreRules.DefenderPolicyKey, RiskyRestoreRules.DisableAntiSpywareValue, 1);
        Dword(env, RiskyRestoreRules.RealTimeProtectionKey, RiskyRestoreRules.DisableRealtimeMonitoringValue, 1);
    }
}

/// <summary>F-17 왕복: 위험 설정 세 가지를 복구하고 롤백하면 서비스 시작 유형과 정책 값이 변경 전과 같다.</summary>
public class Win10ReadinessRoundTripTests : ModuleRoundTripTests<Win10ReadinessModule>
{
    protected override Win10ReadinessModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env)
    {
        Win10Seeds.Win10(env);
        Win10Seeds.AllRisky(env);
    }

    protected override Selection CreateSelection(ScanResult scan) =>
        new([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual);
}

public class Win10ReadinessModuleTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static ModuleTestEnvironment Win10Env()
    {
        var env = new ModuleTestEnvironment();
        Win10Seeds.Win10(env);
        return env;
    }

    private static Dictionary<string, RequirementResult> Requirements(ModuleTestEnvironment env, TpmInfo? elevated = null) =>
        new Win10ReadinessModule().CheckRequirements(env.CreateScanContext(), elevated).Requirements.ToDictionary(r => r.Id);

    // ---- 활성 조건 ----

    [Fact]
    public async Task Windows_11_build_makes_the_module_inactive_with_no_items()
    {
        var env = new ModuleTestEnvironment { OsBuild = Win10Seeds.Win11Build };
        Win10Seeds.AllRisky(env);

        var scan = await new Win10ReadinessModule().ScanAsync(env.CreateScanContext(), Ct);

        Assert.False(Win10ReadinessModule.IsActive(env.CreateScanContext()));
        Assert.Equal(ScanStatus.NotApplicable, scan.Status);
        Assert.Empty(scan.Items);
    }

    [Theory]
    [InlineData("10.0.19045.0", true)]
    [InlineData("10.0.21999.0", true)]
    [InlineData("10.0.22000.0", false)]
    [InlineData("26200.0", false)]
    [InlineData("19045.0", true)]
    [InlineData("garbage", false)]
    public void Active_only_below_build_22000(string osBuild, bool expected)
    {
        var env = new ModuleTestEnvironment { OsBuild = osBuild };
        Assert.Equal(expected, Win10ReadinessModule.IsActive(env.CreateScanContext()));
    }

    [Fact]
    public void Descriptor_matches_specification()
    {
        var d = new Win10ReadinessModule().Descriptor;
        Assert.Equal("F-17", d.Id);
        Assert.Equal(ScopeSupport.Both, d.Scopes);
        Assert.Equal(ElevationRequirement.Partial, d.Elevation);
        Assert.Equal(RiskLevel.Low, d.MaxRisk);
        Assert.Equal(RollbackKind.Full, d.Rollback);
        Assert.Equal(HostKind.Ui | HostKind.Elevated, d.AllowedHosts);
        Assert.True(d.LockedOnManagedPc);
    }

    // ---- ① 요건 점검 ----

    [Fact]
    public void Windows_10_fake_yields_six_requirement_verdicts_all_met_on_a_good_pc()
    {
        var env = Win10Env();
        Win10Seeds.SecureBoot(env, 1);
        Win10Seeds.Cpu(env, "Intel(R) Core(TM) i7-8700K CPU @ 3.70GHz");

        var report = new Win10ReadinessModule().CheckRequirements(env.CreateScanContext());

        Assert.Equal(["tpm", "secureBoot", "uefi", "cpu", "ram", "storage"], report.Requirements.Select(r => r.Id));
        Assert.All(report.Requirements, r => Assert.Equal(RequirementVerdict.Met, r.Verdict));
    }

    [Fact]
    public void Windows_10_fake_yields_not_met_for_each_failing_requirement()
    {
        var env = Win10Env();
        env.Readiness.Tpm = new TpmInfo(true, 1);
        env.Readiness.Firmware = FirmwareKind.Bios;
        env.Readiness.MemoryBytes = 2L * 1024 * 1024 * 1024;
        env.Readiness.SystemVolumeBytes = 32_000_000_000L;
        Win10Seeds.Cpu(env, "Intel(R) Core(TM) i5-4590 CPU @ 3.30GHz");

        var r = Requirements(env);

        Assert.All(r.Values, x => Assert.Equal(RequirementVerdict.NotMet, x.Verdict));
        Assert.Equal("tpm.version12", r["tpm"].Detail);
        Assert.Equal("secureBoot.legacyBios", r["secureBoot"].Detail);
    }

    [Fact]
    public void Secure_boot_off_is_not_met_and_missing_value_on_uefi_is_unknown()
    {
        var env = Win10Env();
        Win10Seeds.SecureBoot(env, 0);
        Assert.Equal(RequirementVerdict.NotMet, Requirements(env)["secureBoot"].Verdict);

        var env2 = Win10Env();
        Assert.Equal(RequirementVerdict.Unknown, Requirements(env2)["secureBoot"].Verdict);
    }

    [Fact]
    public void Failed_tpm_query_is_unknown_and_does_not_use_elevation_unless_the_user_provided_it()
    {
        var env = Win10Env();
        env.Readiness.Tpm = null;

        var r = Requirements(env);
        Assert.Equal(RequirementVerdict.Unknown, r["tpm"].Verdict);
        Assert.Equal("tpm.needsElevatedCheck", r["tpm"].Detail);

        // 사용자가 '관리자 권한으로 확인'을 눌러 얻은 결과를 넘기면 그 값을 쓴다.
        Assert.Equal(RequirementVerdict.Met, Requirements(env, new TpmInfo(true, 2))["tpm"].Verdict);
    }

    [Fact]
    public void Cpu_not_on_the_list_is_unknown_with_list_update_message_never_met()
    {
        var env = Win10Env();
        Win10Seeds.Cpu(env, "Intel(R) Xeon(R) CPU E5-2680 v4 @ 2.40GHz");

        var cpu = Requirements(env)["cpu"];

        Assert.Equal(RequirementVerdict.Unknown, cpu.Verdict);
        Assert.Equal("cpu.listUpdateNeeded", cpu.Detail);
    }

    [Fact]
    public void Probe_exceptions_become_unknown_instead_of_failing_the_check()
    {
        var env = Win10Env();
        var ctx = new ScanContext
        {
            Host = HostKind.Ui, Files = env.Files, Registry = env.Registry, Services = env.Services, Tasks = env.Tasks,
            Signatures = env.Inspectors, Processes = env.Inspectors, EventLog = env.Inspectors, Environment = new StubEnvironment("19045.0"),
            Definitions = new StubDefinitions(), Clock = env.Clock, Progress = new Progress<ScanProgress>(), Log = env.Log,
        }; // Readiness를 연결하지 않으면 모든 조회가 NotSupportedException을 던진다.

        var report = new Win10ReadinessModule().CheckRequirements(ctx);

        Assert.All(report.Requirements, r => Assert.Equal(RequirementVerdict.Unknown, r.Verdict));
    }

    [Theory]
    [InlineData("2025-10-13", OsSupportState.Supported)]
    [InlineData("2025-10-14", OsSupportState.Supported)]
    [InlineData("2026-01-01", OsSupportState.EsuPeriod)]
    [InlineData("2026-12-13", OsSupportState.Ended)]
    public void Os_support_state_follows_thresholds(string today, OsSupportState expected)
    {
        var env = Win10Env();
        env.Clock.UtcNow = DateTimeOffset.Parse(today + "T12:00:00Z");

        Assert.Equal(expected, new Win10ReadinessModule().CheckRequirements(env.CreateScanContext()).OsSupport);
    }

    // ---- ② 위험 설정 점검 ----

    [Fact]
    public async Task Risky_settings_become_machine_low_full_items_that_are_not_selected_by_default()
    {
        var env = Win10Env();
        Win10Seeds.AllRisky(env);

        var scan = await new Win10ReadinessModule().ScanAsync(env.CreateScanContext(), Ct);

        Assert.Equal([Win10ReadinessModule.WuauservItemId, Win10ReadinessModule.AntiSpywareItemId, Win10ReadinessModule.RealtimeItemId],
            scan.Items.Select(i => i.TargetId));
        Assert.All(scan.Items, i =>
        {
            Assert.Equal(ChangeScope.Machine, i.Scope);
            Assert.Equal(RiskLevel.Low, i.Risk);
            Assert.Equal(RollbackKind.Full, i.Rollback);
            Assert.False(i.DefaultSelected);
        });
    }

    [Fact]
    public async Task Managed_pc_creates_no_risky_items_and_reports_managed_by_organization()
    {
        var env = Win10Env();
        Win10Seeds.AllRisky(env);
        env.ManagedPc = new ManagedPcState(true, ManagedReason.Domain);

        var scan = await new Win10ReadinessModule().ScanAsync(env.CreateScanContext(), Ct);

        Assert.Empty(scan.Items);
        Assert.Contains(scan.Issues, i => i.Code == Win10ReadinessModule.ManagedPcIssueCode);
    }

    [Fact]
    public async Task Defender_policy_is_not_risky_when_another_antivirus_is_registered()
    {
        var env = Win10Env();
        Win10Seeds.AllRisky(env);
        env.Readiness.Antivirus = [new AntivirusProduct("Contoso AV", false, true)];

        var scan = await new Win10ReadinessModule().ScanAsync(env.CreateScanContext(), Ct);

        Assert.Equal([Win10ReadinessModule.WuauservItemId], scan.Items.Select(i => i.TargetId));
    }

    [Fact]
    public async Task Unknown_antivirus_state_skips_defender_items_conservatively()
    {
        var env = Win10Env();
        Win10Seeds.AllRisky(env);
        env.Readiness.Antivirus = null;

        var scan = await new Win10ReadinessModule().ScanAsync(env.CreateScanContext(), Ct);

        Assert.Equal([Win10ReadinessModule.WuauservItemId], scan.Items.Select(i => i.TargetId));
        Assert.Equal(ScanStatus.Partial, scan.Status);
    }

    [Fact]
    public async Task Healthy_pc_has_no_items()
    {
        var env = Win10Env();
        env.Services.AddService("wuauserv", false, "Manual");
        Win10Seeds.Dword(env, RiskyRestoreRules.DefenderPolicyKey, RiskyRestoreRules.DisableAntiSpywareValue, 0);

        Assert.Empty((await new Win10ReadinessModule().ScanAsync(env.CreateScanContext(), Ct)).Items);
    }

    // ---- ③ 적용·L1 ----

    [Fact]
    public async Task Preview_requests_a_restore_point_attempt_and_allows_only_the_enable_direction()
    {
        var env = Win10Env();
        Win10Seeds.AllRisky(env);
        var module = new Win10ReadinessModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);

        var plan = await module.PreviewAsync(scan, new Selection([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual),
            env.CreatePreviewContext(), Ct);

        Assert.Equal(RestorePointRequirement.Attempt, plan.RestorePoint);
        Assert.Equal(3, plan.Changes.Count);
        Assert.All(plan.Changes, c => Assert.Equal(PolicyDecision.Allowed, c.Policy));
    }

    [Fact]
    public async Task Apply_rejects_disabling_wuauserv_and_writing_one_to_defender_policy()
    {
        var env = Win10Env();
        env.Services.AddService("wuauserv", false, "Manual");
        var module = new Win10ReadinessModule();
        var ctx = env.CreateMutationContext();

        var toDisabled = new PlannedChange("i-1", "F-17", Win10ReadinessModule.RestoreOperation,
            new TargetRef { Type = TargetType.Service, ServiceName = "wuauserv" }, null,
            new TargetState { Exists = true, StartType = "Disabled" }, ChangeScope.Machine, RiskLevel.Low, RollbackKind.Full,
            PolicyDecision.Allowed, "fp", new Dictionary<string, string>());
        var policyOne = new PlannedChange("i-2", "F-17", Win10ReadinessModule.RestoreOperation,
            new TargetRef { Type = TargetType.RegistryValue, Hive = "HKLM", View = "64", Key = RiskyRestoreRules.DefenderPolicyKey, ValueName = RiskyRestoreRules.DisableAntiSpywareValue },
            null, new TargetState { Exists = true, Kind = "REG_DWORD", Data = Convert.ToBase64String(BitConverter.GetBytes(1u)) },
            ChangeScope.Machine, RiskLevel.Low, RollbackKind.Full, PolicyDecision.Allowed, "fp", new Dictionary<string, string>());

        Assert.Equal(ErrorCodes.PolicyLocked, (await module.ApplyAsync(toDisabled, ctx, Ct)).Error?.Code);
        Assert.Equal(ErrorCodes.PolicyLocked, (await module.ApplyAsync(policyOne, ctx, Ct)).Error?.Code);
        Assert.Equal(0, env.WriteCount);
        Assert.Equal("Manual", env.Services.StartTypeOf("wuauserv"));
    }

    [Fact]
    public async Task Tamper_protection_denial_returns_e_protected_and_changes_nothing()
    {
        var env = Win10Env();
        Win10Seeds.AllRisky(env);
        var module = new Win10ReadinessModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);
        var plan = await module.PreviewAsync(scan, new Selection([Win10ReadinessModule.AntiSpywareItemId], new Dictionary<string, string>(), SelectionSource.Manual),
            env.CreatePreviewContext(), Ct);
        env.Faults.Reset();
        env.Faults.DenyAccess = true;

        var applied = await module.ApplyAsync(plan.Changes.Single(), env.CreateMutationContext(), Ct);

        Assert.False(applied.Success);
        Assert.Equal(ErrorCodes.Protected, applied.Error?.Code);
    }

    [Fact]
    public async Task Apply_is_not_allowed_in_the_ui_host()
    {
        var env = Win10Env();
        Win10Seeds.AllRisky(env);
        var module = new Win10ReadinessModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);
        var plan = await module.PreviewAsync(scan, new Selection([Win10ReadinessModule.WuauservItemId], new Dictionary<string, string>(), SelectionSource.Manual),
            env.CreatePreviewContext(), Ct);
        env.Host = HostKind.Ui;

        Assert.Equal(ErrorCodes.NotPermittedInHost, (await module.ApplyAsync(plan.Changes.Single(), env.CreateMutationContext(), Ct)).Error?.Code);
    }

    [Fact]
    public void Risky_restore_rules_allow_only_the_enable_direction()
    {
        var service = new TargetRef { Type = TargetType.Service, ServiceName = "wuauserv" };
        Assert.False(RiskyRestoreRules.Evaluate(service, new TargetState { StartType = "Manual" }).IsDenied);
        Assert.True(RiskyRestoreRules.Evaluate(service, new TargetState { StartType = "Disabled" }).IsDenied);
        Assert.True(RiskyRestoreRules.Evaluate(new TargetRef { Type = TargetType.Service, ServiceName = "WinDefend" }, new TargetState { StartType = "Manual" }).IsDenied);
        Assert.True(RiskyRestoreRules.EvaluateRequested(service, "Disabled").IsDenied);
        Assert.False(RiskyRestoreRules.EvaluateRequested(service, "Manual").IsDenied);
    }
}

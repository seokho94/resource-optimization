using Xunit;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Performance;
using Nimbus.Testing.Fakes;

namespace Nimbus.Modules.Tests;

internal static class PerformanceSeeds
{
    public const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public const string GameBarKey = @"Software\Microsoft\GameBar";

    public static void SetDword(ModuleTestEnvironment env, string key, string name, uint value) =>
        env.Registry.SetValue("HKCU", "64", key, name, "REG_DWORD", BitConverter.GetBytes(value));
}

/// <summary>F-25 균형 프리셋 왕복: 애니메이션·투명 효과를 끄고 롤백하면 SPI 값과 레지스트리 값이 모두 처음과 같다.</summary>
public class VisualEffectsRoundTripTests : ModuleRoundTripTests<VisualEffectsModule>
{
    protected override VisualEffectsModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env) =>
        PerformanceSeeds.SetDword(env, PerformanceSeeds.PersonalizeKey, "EnableTransparency", 1);
}

/// <summary>투명 효과 값이 없던 PC(기본 켬)에서도 성능 우선 프리셋 왕복 후 값이 다시 없어진다.</summary>
public class VisualEffectsPerformancePresetRoundTripTests : ModuleRoundTripTests<VisualEffectsModule>
{
    protected override VisualEffectsModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env) { }

    protected override Selection CreateSelection(ScanResult scan) =>
        new([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string> { [VisualEffectsModule.PresetOption] = "performance" },
            SelectionSource.Manual);
}

/// <summary>F-26 왕복: 자동 게임 모드가 꺼진 PC에서 켜고 롤백하면 원래 값(0)으로 돌아온다.</summary>
public class GameModeRoundTripTests : ModuleRoundTripTests<GameModeModule>
{
    protected override GameModeModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env) =>
        PerformanceSeeds.SetDword(env, PerformanceSeeds.GameBarKey, "AutoGameModeEnabled", 0);
}

public class VisualEffectsModuleTests
{
    private static readonly string[] NonFontSettingIds = ["clientAreaAnimation", "animation", "dropShadow", "dragFullWindows", "uiEffects", "transparency"];

    [Fact]
    public void Every_preset_defines_only_known_settings_and_never_font_smoothing()
    {
        foreach (var preset in Enum.GetValues<VisualEffectsPreset>())
        {
            var definition = VisualEffectsPresets.Definition(preset);
            Assert.Equal(NonFontSettingIds.Order(), definition.Keys.Order());
            Assert.DoesNotContain(definition.Keys, k => k.Contains("font", StringComparison.OrdinalIgnoreCase)
                || k.Contains("smooth", StringComparison.OrdinalIgnoreCase));
        }

        Assert.DoesNotContain(VisualEffectsPresets.Settings, s => s.Id.Contains("font", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(6, Enum.GetValues<SystemParameterKind>().Length + 1); // SPI 5개 + 투명 효과 1개. 글꼴 다듬기 항목은 열거형에도 없다.
    }

    [Fact]
    public void Balanced_turns_off_animation_and_transparency_but_keeps_shadows()
    {
        var d = VisualEffectsPresets.Definition(VisualEffectsPreset.Balanced);
        Assert.False(d["clientAreaAnimation"]);
        Assert.False(d["animation"]);
        Assert.False(d["transparency"]);
        Assert.True(d["dropShadow"]);
        Assert.True(d["dragFullWindows"]);
    }

    [Fact]
    public void Performance_also_turns_off_shadow_and_drag_full_windows()
    {
        var d = VisualEffectsPresets.Definition(VisualEffectsPreset.Performance);
        Assert.False(d["dropShadow"]);
        Assert.False(d["dragFullWindows"]);
        Assert.True(d["uiEffects"]);
    }

    [Fact]
    public async Task Default_preset_restores_all_on_and_makes_one_change_per_differing_setting()
    {
        var env = new ModuleTestEnvironment();
        env.SystemParameters.Seed(SystemParameterKind.Animation, false).Seed(SystemParameterKind.DropShadow, false);
        PerformanceSeeds.SetDword(env, PerformanceSeeds.PersonalizeKey, "EnableTransparency", 0);
        var module = new VisualEffectsModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var selection = new Selection([.. scan.Items.Select(i => i.TargetId)],
            new Dictionary<string, string> { [VisualEffectsModule.PresetOption] = "default" }, SelectionSource.Manual);

        var plan = await module.PreviewAsync(scan, selection, env.CreatePreviewContext(), CancellationToken.None);

        Assert.Equal(3, plan.Changes.Count);
        Assert.Equal(3, plan.Excluded.Count);
        var ctx = env.CreateMutationContext();
        foreach (var change in plan.Changes) Assert.True((await module.ApplyAsync(change, ctx, CancellationToken.None)).Success);
        Assert.True(env.SystemParameters.Get(SystemParameterKind.Animation));
        Assert.True(env.SystemParameters.Get(SystemParameterKind.DropShadow));
    }

    [Fact]
    public async Task Remote_session_adds_badge_to_every_item()
    {
        var env = new ModuleTestEnvironment();
        env.SystemParameters.RemoteSession = true;
        var scan = await new VisualEffectsModule().ScanAsync(env.CreateScanContext(), CancellationToken.None);
        Assert.All(scan.Items, i => Assert.Contains(VisualEffectsModule.RemoteSessionBadge, i.Badges));
    }

    [Fact]
    public async Task Local_session_has_no_badge()
    {
        var env = new ModuleTestEnvironment();
        var scan = await new VisualEffectsModule().ScanAsync(env.CreateScanContext(), CancellationToken.None);
        Assert.All(scan.Items, i => Assert.Empty(i.Badges));
    }

    [Fact]
    public async Task Missing_transparency_value_counts_as_on_and_is_deleted_again_on_rollback()
    {
        var env = new ModuleTestEnvironment();
        var module = new VisualEffectsModule();
        var scanCtx = env.CreateScanContext();
        var scan = await module.ScanAsync(scanCtx, CancellationToken.None);
        var item = Assert.Single(scan.Items, i => i.TargetId == "transparency");
        Assert.False(item.Current!.Exists);

        var plan = await module.PreviewAsync(scan, new Selection(["transparency"], new Dictionary<string, string>(), SelectionSource.Manual),
            env.CreatePreviewContext(), CancellationToken.None);
        var change = Assert.Single(plan.Changes);
        var ctx = env.CreateMutationContext();
        var before = await module.CaptureAsync(change, ctx, CancellationToken.None);
        await module.ApplyAsync(change, ctx, CancellationToken.None);
        Assert.True(env.Registry.GetValue("HKCU", "64", PerformanceSeeds.PersonalizeKey, "EnableTransparency").Exists);

        var token = new RollbackToken(env.SessionId, change.ItemId, module.Descriptor.Id, change.Scope, TargetKeys.Of(change.Target),
            before.Sha256, change.Rollback, env.Clock.UtcNow);
        var rb = await module.RollbackAsync(new RollbackRequest(token, before, null, ConflictResolution.StopOnConflict, "rb"), ctx, CancellationToken.None);
        Assert.Equal(RollbackStatus.RolledBack, rb.Status);
        Assert.False(env.Registry.GetValue("HKCU", "64", PerformanceSeeds.PersonalizeKey, "EnableTransparency").Exists);
    }

    [Fact]
    public async Task Apply_writes_through_system_parameters_only_for_spi_items()
    {
        var env = new ModuleTestEnvironment();
        var module = new VisualEffectsModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var selection = new Selection([.. scan.Items.Select(i => i.TargetId)],
            new Dictionary<string, string> { [VisualEffectsModule.PresetOption] = "performance" }, SelectionSource.Manual);
        var plan = await module.PreviewAsync(scan, selection, env.CreatePreviewContext(), CancellationToken.None);
        var ctx = env.CreateMutationContext();
        foreach (var change in plan.Changes) await module.ApplyAsync(change, ctx, CancellationToken.None);

        Assert.Equal(["set:ClientAreaAnimation=0", "set:Animation=0", "set:DropShadow=0", "set:DragFullWindows=0"], env.SystemParameters.WriteLog);
        Assert.Single(env.Registry.WriteLog);
    }

    [Fact]
    public void Real_policy_evaluator_allows_user_visual_effect_targets_only()
    {
        var evaluator = new RegistryPolicyEvaluator();
        var spi = new TargetRef { Type = TargetType.SystemParameter, Key = VisualEffectsModule.PolicyKey, ValueName = "animation" };
        Assert.Equal(PolicyDecision.Allowed, evaluator.Evaluate(spi, ChangeScope.User, RiskLevel.Low).Decision);
        Assert.Equal(PolicyDecision.Denied, evaluator.Evaluate(spi, ChangeScope.Machine, RiskLevel.Low).Decision);
        var other = spi with { Key = "FontSmoothing" };
        Assert.Equal(PolicyDecision.Denied, evaluator.Evaluate(other, ChangeScope.User, RiskLevel.Low).Decision);
    }
}

public class GameModeModuleTests
{
    private const string KeyPath = PerformanceSeeds.GameBarKey;

    private static async Task<(PlannedChange Change, BackupRecord Before, RollbackRequest Request, MutationContext Ctx)> ApplyAsync(
        ModuleTestEnvironment env, GameModeModule module, string enabledOption)
    {
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var selection = new Selection([GameModeModule.ItemId],
            new Dictionary<string, string> { [GameModeModule.EnabledOption] = enabledOption }, SelectionSource.Manual);
        var plan = await module.PreviewAsync(scan, selection, env.CreatePreviewContext(), CancellationToken.None);
        var change = Assert.Single(plan.Changes);
        var ctx = env.CreateMutationContext();
        var before = await module.CaptureAsync(change, ctx, CancellationToken.None);
        Assert.True((await module.ApplyAsync(change, ctx, CancellationToken.None)).Success);
        var token = new RollbackToken(env.SessionId, change.ItemId, module.Descriptor.Id, change.Scope, TargetKeys.Of(change.Target),
            before.Sha256, change.Rollback, env.Clock.UtcNow);
        return (change, before, new RollbackRequest(token, before, null, ConflictResolution.StopOnConflict, "rb"), ctx);
    }

    [Fact]
    public async Task Missing_value_is_interpreted_as_on_and_not_selected_by_default()
    {
        var env = new ModuleTestEnvironment();
        var scan = await new GameModeModule().ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var item = Assert.Single(scan.Items);
        Assert.False(item.Current!.Exists);
        Assert.False(item.DefaultSelected);
        Assert.Equal("1", item.Details!["enabled"]);
    }

    [Fact]
    public async Task Value_that_did_not_exist_is_deleted_again_after_apply_and_rollback()
    {
        var env = new ModuleTestEnvironment();
        var module = new GameModeModule();
        var before = env.Snapshot();

        var (_, _, request, ctx) = await ApplyAsync(env, module, "0");
        var written = env.Registry.GetValue("HKCU", "64", KeyPath, "AutoGameModeEnabled");
        Assert.True(written.Exists);
        Assert.Equal(BitConverter.GetBytes(0u), written.Bytes);

        var rb = await module.RollbackAsync(request, ctx, CancellationToken.None);
        Assert.Equal(RollbackStatus.RolledBack, rb.Status);
        Assert.False(env.Registry.GetValue("HKCU", "64", KeyPath, "AutoGameModeEnabled").Exists);
        Assert.Equal(before, env.Snapshot());
    }

    [Fact]
    public async Task Existing_value_is_restored_to_original_on_rollback()
    {
        var env = new ModuleTestEnvironment();
        PerformanceSeeds.SetDword(env, KeyPath, "AutoGameModeEnabled", 0);
        var module = new GameModeModule();

        var (_, _, request, ctx) = await ApplyAsync(env, module, "1");
        Assert.Equal(BitConverter.GetBytes(1u), env.Registry.GetValue("HKCU", "64", KeyPath, "AutoGameModeEnabled").Bytes);

        await module.RollbackAsync(request, ctx, CancellationToken.None);
        Assert.Equal(BitConverter.GetBytes(0u), env.Registry.GetValue("HKCU", "64", KeyPath, "AutoGameModeEnabled").Bytes);
    }

    [Fact]
    public async Task Turning_on_when_value_is_missing_changes_nothing()
    {
        var env = new ModuleTestEnvironment();
        var module = new GameModeModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var plan = await module.PreviewAsync(scan, new Selection([GameModeModule.ItemId], new Dictionary<string, string>(), SelectionSource.Manual),
            env.CreatePreviewContext(), CancellationToken.None);
        Assert.Empty(plan.Changes);
        Assert.Single(plan.Excluded);
    }

    [Fact]
    public async Task Real_policy_evaluator_allows_the_gamebar_value()
    {
        var env = new ModuleTestEnvironment();
        var module = new GameModeModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var verdict = new RegistryPolicyEvaluator().Evaluate(scan.Items[0].Target, ChangeScope.User, RiskLevel.Low);
        Assert.Equal(PolicyDecision.Allowed, verdict.Decision);
    }
}

/// <summary>F-24 S3 왕복: 균형 조정 → 고성능 전환 후 롤백하면 이전 활성 GUID가 복구된다.</summary>
public class PowerModeSchemeRoundTripTests : ModuleRoundTripTests<PowerModeModule>
{
    protected override PowerModeModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env) => env.Power.ActiveScheme = FakePowerSettings.PowerSaver;

    protected override Selection CreateSelection(ScanResult scan) =>
        new([PowerModeModule.ItemId], new Dictionary<string, string> { [PowerModeModule.ModeOption] = "highPerformance" }, SelectionSource.Manual);
}

/// <summary>F-24 Modern Standby 왕복: 오버레이를 바꾼 뒤 롤백하면 이전 오버레이가 복구된다.</summary>
public class PowerModeOverlayRoundTripTests : ModuleRoundTripTests<PowerModeModule>
{
    protected override PowerModeModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env)
    {
        env.Power.ModernStandby = true;
        env.Power.Overlay = PowerModeModule.OverlayGuids["powerSaver"];
    }

    protected override Selection CreateSelection(ScanResult scan) =>
        new([PowerModeModule.ItemId], new Dictionary<string, string> { [PowerModeModule.ModeOption] = "highPerformance" }, SelectionSource.Manual);
}

public class PowerModeModuleTests
{
    private static async Task<(ChangeSet Plan, PlannedChange Change)> PlanAsync(PowerModeModule module, ModuleTestEnvironment env, string mode)
    {
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var selection = new Selection([PowerModeModule.ItemId], new Dictionary<string, string> { [PowerModeModule.ModeOption] = mode }, SelectionSource.Manual);
        var plan = await module.PreviewAsync(scan, selection, env.CreatePreviewContext(), CancellationToken.None);
        return (plan, plan.Changes.Single());
    }

    [Fact]
    public void Descriptor_is_user_scope_without_elevation()
    {
        var d = new PowerModeModule().Descriptor;
        Assert.Equal(ScopeSupport.User, d.Scopes);
        Assert.Equal(ElevationRequirement.None, d.Elevation);
        Assert.Equal(HostKind.Ui, d.AllowedHosts);
        Assert.Null(d.Validate());
    }

    [Fact]
    public async Task Modern_standby_never_creates_duplicates_or_writes_scheme_values()
    {
        var env = new ModuleTestEnvironment();
        env.Power.ModernStandby = true;
        var module = new PowerModeModule();
        var (_, change) = await PlanAsync(module, env, "highPerformance");
        var ctx = env.CreateMutationContext();
        var backup = await module.CaptureAsync(change, ctx, CancellationToken.None);
        await module.ApplyAsync(change, ctx, CancellationToken.None);
        await module.VerifyAsync(change, backup, ctx, CancellationToken.None);

        // 구성표 전환조차 하지 않고 오버레이만 바꾼다. 생성·복제·PowerWrite*ValueIndex는 인터페이스에 없다.
        Assert.DoesNotContain("SetActiveScheme", env.Power.CallLog);
        Assert.Contains("TrySetOverlay", env.Power.CallLog);
        Assert.Single(env.Power.WriteLog);
        Assert.StartsWith("overlay=", env.Power.WriteLog[0]);
    }

    [Fact]
    public void Module_source_has_no_scheme_creation_or_value_write_calls()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Nimbus.slnx"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var source = File.ReadAllText(Path.Combine(dir!, "src", "Modules", "Nimbus.Modules.Performance", "PowerModeModule.cs"));
        string[] banned = ["PowerDuplicateScheme", "PowerCreate", "PowerWriteACValueIndex", "PowerWriteDCValueIndex", "PowerWriteSettings", "PowerDeleteScheme"];
        Assert.DoesNotContain(banned, b => source.Contains(b, StringComparison.Ordinal));
        Assert.DoesNotContain(typeof(Nimbus.Core.Platform.IPowerSettings).GetMethods(), m => m.Name.Contains("Duplicate") || m.Name.Contains("Create") || m.Name.Contains("Write"));
    }

    [Fact]
    public async Task S3_switches_only_among_default_schemes()
    {
        var env = new ModuleTestEnvironment();
        var module = new PowerModeModule();
        var (_, change) = await PlanAsync(module, env, "highPerformance");
        var outcome = await module.ApplyAsync(change, env.CreateMutationContext(), CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal(PowerModeModule.SchemeGuids["highPerformance"], env.Power.ActiveScheme);
        Assert.Single(env.Power.WriteLog);
    }

    [Fact]
    public async Task Missing_scheme_is_not_applied()
    {
        var env = new ModuleTestEnvironment();
        env.Power.Schemes.Remove(FakePowerSettings.HighPerformance);
        var module = new PowerModeModule();
        var (_, change) = await PlanAsync(module, env, "highPerformance");
        var outcome = await module.ApplyAsync(change, env.CreateMutationContext(), CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.TargetGone, outcome.Error!.Code);
        Assert.Empty(env.Power.WriteLog);
    }

    [Fact]
    public async Task Overlay_failure_returns_settings_app_guidance_and_changes_nothing()
    {
        var env = new ModuleTestEnvironment();
        env.Power.ModernStandby = true;
        env.Power.OverlayWriteFails = true;
        var module = new PowerModeModule();
        var (_, change) = await PlanAsync(module, env, "highPerformance");
        var outcome = await module.ApplyAsync(change, env.CreateMutationContext(), CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(PowerModeModule.SettingsFallbackUri, outcome.Error!.DetailCode);
        Assert.Empty(env.Power.WriteLog);
    }

    [Fact]
    public async Task Overlay_api_unavailable_is_reported_by_scan_with_fallback_uri()
    {
        var env = new ModuleTestEnvironment();
        env.Power.ModernStandby = true;
        env.Power.Overlay = null;
        var scan = await new PowerModeModule().ScanAsync(env.CreateScanContext(), CancellationToken.None);

        Assert.Contains(scan.Issues, i => i.Code == "F24.OverlayUnavailable");
        Assert.Equal(PowerModeModule.SettingsFallbackUri, scan.Items.Single().Details!["settingsUri"]);
    }

    [Fact]
    public async Task Vendor_power_app_gets_a_badge()
    {
        var env = new ModuleTestEnvironment();
        var module = new PowerModeModule();
        var plain = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        Assert.DoesNotContain(PowerModeModule.VendorAppBadge, plain.Items.Single().Badges);

        env.Inspectors.RunningImages.Add(PowerModeModule.DefaultVendorProcesses[0]);
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        Assert.Contains(PowerModeModule.VendorAppBadge, scan.Items.Single().Badges);
    }

    [Fact]
    public async Task Apply_is_refused_from_elevated_host()
    {
        var env = new ModuleTestEnvironment { Host = HostKind.Elevated };
        var module = new PowerModeModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var change = new PlannedChange("i-0001", "F-24", PowerModeModule.SetOperation, scan.Items[0].Target, scan.Items[0].Current,
            scan.Items[0].Proposed, ChangeScope.User, RiskLevel.Low, RollbackKind.Full, PolicyDecision.Allowed, "x", new Dictionary<string, string>());
        var outcome = await module.ApplyAsync(change, env.CreateMutationContext(), CancellationToken.None);
        Assert.Equal(ErrorCodes.NotPermittedInHost, outcome.Error!.Code);
    }
}

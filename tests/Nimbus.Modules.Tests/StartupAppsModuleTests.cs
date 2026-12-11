using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Startup;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Modules.Tests;

public class StartupAppsModuleTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private readonly StartupAppsModule _module = new();

    private static async Task<(ScanResult Scan, ChangeSet Plan)> PlanAsync(StartupAppsModule m, ModuleTestEnvironment env, params string[] ids)
    {
        var scan = await m.ScanAsync(env.CreateScanContext(), Ct);
        var plan = await m.PreviewAsync(scan, new Selection(ids, new Dictionary<string, string>(), SelectionSource.Manual), env.CreatePreviewContext(), Ct);
        return (scan, plan);
    }

    [Fact]
    public async Task Scan_lists_run_values_of_all_locations_with_scope_and_current_state()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);
        StartupSeeds.SeedMachine(env);

        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);

        Assert.Equal(ScanStatus.Completed, scan.Status);
        Assert.Equal(["RunMachine32:Fabrikam", "RunMachine64:Contoso", "RunUser:Alpha", "RunUser:Beta"], scan.Items.Select(i => i.TargetId).Order().ToArray());
        Assert.Equal(ChangeScope.User, scan.Items.Single(i => i.TargetId == "RunUser:Beta").Scope);
        Assert.Equal(ChangeScope.Machine, scan.Items.Single(i => i.TargetId == "RunMachine32:Fabrikam").Scope);
        Assert.False(scan.Items.Single(i => i.TargetId == "RunUser:Beta").Current!.Exists);
        Assert.All(scan.Items, i => Assert.False(i.DefaultSelected));
    }

    [Fact]
    public async Task Preview_targets_only_the_approved_value_never_the_run_value()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);

        var (_, plan) = await PlanAsync(_module, env, "RunUser:Alpha");

        var change = Assert.Single(plan.Changes);
        Assert.Equal(StartupSeeds.ApprovedRunKey, change.Target.Key);
        Assert.Equal("Alpha", change.Target.ValueName);
        Assert.False(plan.RequiresElevation);
        Assert.Equal(TargetType.RegistryValue, change.Target.Type);
    }

    [Fact]
    public async Task Apply_writes_disabled_bytes_with_timestamp_and_leaves_run_value_untouched()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);
        var (_, plan) = await PlanAsync(_module, env, "RunUser:Beta");
        var runBefore = env.Registry.GetValue("HKCU", "64", StartupSeeds.RunUserKey, "Beta");

        var outcome = await _module.ApplyAsync(plan.Changes[0], env.CreateMutationContext(), Ct);

        Assert.True(outcome.Success);
        var written = env.Registry.GetValue("HKCU", "64", StartupSeeds.ApprovedRunKey, "Beta");
        Assert.Equal("REG_BINARY", written.Kind);
        Assert.Equal(12, written.Bytes!.Length);
        Assert.Equal(3, written.Bytes[0]);
        Assert.Equal(env.Clock.UtcNow.UtcDateTime.ToFileTimeUtc(), BitConverter.ToInt64(written.Bytes, 4));
        Assert.Equal(runBefore.Bytes, env.Registry.GetValue("HKCU", "64", StartupSeeds.RunUserKey, "Beta").Bytes);
        Assert.Single(env.Registry.WriteLog);
        Assert.StartsWith("set:HKCU|64|SOFTWARE\\MICROSOFT\\WINDOWS\\CURRENTVERSION\\EXPLORER\\STARTUPAPPROVED\\RUN|BETA", env.Registry.WriteLog[0]);
    }

    [Fact]
    public async Task Apply_fails_when_value_changed_since_scan_and_writes_nothing()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);
        var (_, plan) = await PlanAsync(_module, env, "RunUser:Alpha");
        env.Registry.Seed("HKCU", "64", StartupSeeds.ApprovedRunKey, "Alpha", "REG_BINARY", [4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

        var outcome = await _module.ApplyAsync(plan.Changes[0], env.CreateMutationContext(), Ct);

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.TargetChanged, outcome.Error!.Code);
        Assert.Empty(env.Registry.WriteLog);
    }

    [Fact]
    public async Task Apply_reports_target_gone_when_run_value_was_removed()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);
        var (_, plan) = await PlanAsync(_module, env, "RunUser:Alpha");
        env.Registry.DeleteValue("HKCU", "64", StartupSeeds.RunUserKey, "Alpha");
        env.Registry.WriteLog.Clear();

        var outcome = await _module.ApplyAsync(plan.Changes[0], env.CreateMutationContext(), Ct);

        Assert.Equal(ErrorCodes.TargetGone, outcome.Error!.Code);
        Assert.Empty(env.Registry.WriteLog);
    }

    [Fact]
    public async Task Machine_item_is_refused_in_ui_host_and_user_item_in_machine_context()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);
        StartupSeeds.SeedMachine(env);
        env.Host = HostKind.Ui;
        env.Scope = ChangeScope.User;
        var (_, plan) = await PlanAsync(_module, env, "RunMachine64:Contoso", "RunUser:Alpha");
        var machine = plan.Changes.Single(c => c.Scope == ChangeScope.Machine);
        var user = plan.Changes.Single(c => c.Scope == ChangeScope.User);
        Assert.True(plan.RequiresElevation);

        var viaUi = await _module.ApplyAsync(machine, env.CreateMutationContext(), Ct);
        env.Host = HostKind.Elevated;
        env.Scope = ChangeScope.Machine;
        var viaElevated = await _module.ApplyAsync(user, env.CreateMutationContext(), Ct);

        Assert.Equal(ErrorCodes.NotPermittedInHost, viaUi.Error!.Code);
        Assert.Equal(ErrorCodes.NotPermittedInHost, viaElevated.Error!.Code);
        Assert.Empty(env.Registry.WriteLog);
    }

    [Fact]
    public async Task Preview_excludes_policy_denied_and_managed_pc_items()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);
        var selection = new Selection(["RunUser:Alpha"], new Dictionary<string, string>(), SelectionSource.Manual);
        var baseline = env.CreatePreviewContext();

        var managedPlan = await _module.PreviewAsync(scan, selection, new PreviewContext
        {
            Policy = new PolicyContext { Evaluator = baseline.Policy.Evaluator, ManagedPc = new ManagedPcState(true), Edition = baseline.Policy.Edition },
            Settings = baseline.Settings,
            Clock = baseline.Clock,
        }, Ct);
        Assert.Empty(managedPlan.Changes);
        Assert.Equal("C8.ManagedPc", Assert.Single(managedPlan.Excluded).ReasonCode);

        var denied = await _module.PreviewAsync(scan, selection, new PreviewContext
        {
            Policy = new PolicyContext { Evaluator = new DenyAll(), ManagedPc = new ManagedPcState(false), Edition = baseline.Policy.Edition },
            Settings = baseline.Settings,
            Clock = baseline.Clock,
        }, Ct);
        Assert.Empty(denied.Changes);
        Assert.Equal("L2.Test", Assert.Single(denied.Excluded).ReasonCode);
    }

    [Fact]
    public async Task Real_policy_evaluator_allows_startup_approved_in_both_hives()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);
        StartupSeeds.SeedMachine(env);
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);
        var preview = new PreviewContext
        {
            Policy = new PolicyContext { Evaluator = new RegistryPolicyEvaluator(), ManagedPc = new ManagedPcState(false), Edition = new EditionInfo("Pro", false, false) },
            Settings = new UserSettings([], 7),
            Clock = env.Clock,
        };

        var plan = await _module.PreviewAsync(scan, new Selection([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual), preview, Ct);

        Assert.Equal(4, plan.Changes.Count);
        Assert.Empty(plan.Excluded);

        // Run 키 자체는 HKLM에서 L2 허용 목록 밖이므로 정책이 막는다(모듈이 쓰는 대상은 StartupApproved뿐).
        var runKeyTarget = plan.Changes.First(c => c.Scope == ChangeScope.Machine).Target with { Key = StartupSeeds.RunMachine64Key };
        Assert.Equal(PolicyDecision.Denied, new RegistryPolicyEvaluator().Evaluate(runKeyTarget, ChangeScope.Machine, Nimbus.Core.History.RiskLevel.Low).Decision);
    }

    [Fact]
    public async Task Rollback_stops_on_conflict_when_value_changed_after_apply()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);
        var (_, plan) = await PlanAsync(_module, env, "RunUser:Alpha");
        var ctx = env.CreateMutationContext();
        var change = plan.Changes[0];
        var before = await _module.CaptureAsync(change, ctx, Ct);
        var applied = await _module.ApplyAsync(change, ctx, Ct);
        env.Registry.Seed("HKCU", "64", StartupSeeds.ApprovedRunKey, "Alpha", "REG_BINARY", [7, 0, 0, 0, 9, 9, 9, 9, 9, 9, 9, 9]);

        var token = new RollbackToken(env.SessionId, change.ItemId, "F-06", change.Scope, TargetKeys.Of(change.Target), before.Sha256, change.Rollback, env.Clock.UtcNow);
        var rb = await _module.RollbackAsync(new RollbackRequest(token, before, applied.After, ConflictResolution.StopOnConflict, "rb"), ctx, Ct);
        Assert.Equal(RollbackStatus.Conflict, rb.Status);
        Assert.Equal(7, env.Registry.GetValue("HKCU", "64", StartupSeeds.ApprovedRunKey, "Alpha").Bytes![0]);

        var forced = await _module.RollbackAsync(new RollbackRequest(token, before, applied.After, ConflictResolution.OverwriteConfirmedByUser, "rb"), ctx, Ct);
        Assert.Equal(RollbackStatus.RolledBack, forced.Status);
        Assert.Equal(StartupSeeds.EnabledVariant, env.Registry.GetValue("HKCU", "64", StartupSeeds.ApprovedRunKey, "Alpha").Bytes);
    }

    [Fact]
    public async Task Rollback_rejects_tampered_token_and_unknown_target()
    {
        var env = new ModuleTestEnvironment();
        StartupSeeds.SeedUser(env);
        var (_, plan) = await PlanAsync(_module, env, "RunUser:Alpha");
        var ctx = env.CreateMutationContext();
        var change = plan.Changes[0];
        var before = await _module.CaptureAsync(change, ctx, Ct);
        await _module.ApplyAsync(change, ctx, Ct);
        env.Registry.WriteLog.Clear();

        var badHash = new RollbackToken(env.SessionId, change.ItemId, "F-06", change.Scope, TargetKeys.Of(change.Target), "00", change.Rollback, env.Clock.UtcNow);
        Assert.Equal(ErrorCodes.TokenMismatch,
            (await _module.RollbackAsync(new RollbackRequest(badHash, before, null, ConflictResolution.StopOnConflict, "rb"), ctx, Ct)).Error!.Code);

        // 토큰의 대상이 F-06이 다루는 StartupApproved 위치가 아니면 쓰지 않는다.
        var elsewhere = change.Target with { Key = @"Software\Unrelated", ValueName = "Other" };
        var evil = new RollbackToken(env.SessionId, change.ItemId, "F-06", change.Scope, TargetKeys.Of(elsewhere), before.Sha256, change.Rollback, env.Clock.UtcNow);
        Assert.Equal(ErrorCodes.TokenMismatch,
            (await _module.RollbackAsync(new RollbackRequest(evil, before, null, ConflictResolution.StopOnConflict, "rb"), ctx, Ct)).Error!.Code);
        Assert.Empty(env.Registry.WriteLog);
    }

    [Fact]
    public void Disabled_detection_follows_low_bit_of_first_byte()
    {
        TargetState S(params byte[] b) => new() { Exists = true, Kind = "REG_BINARY", Data = Convert.ToBase64String(b) };
        Assert.False(StartupAppsModule.IsDisabled(S(2, 0, 0, 0)));
        Assert.False(StartupAppsModule.IsDisabled(S(6, 0, 0, 0)));
        Assert.True(StartupAppsModule.IsDisabled(S(3, 0, 0, 0)));
        Assert.True(StartupAppsModule.IsDisabled(S(7, 0, 0, 0)));
        Assert.False(StartupAppsModule.IsDisabled(new TargetState { Exists = false }));
    }

    private sealed class DenyAll : IPolicyEvaluator
    {
        public PolicyVerdict Evaluate(TargetRef target, ChangeScope scope, Nimbus.Core.History.RiskLevel risk) => new(PolicyDecision.Denied, "L2.Test");
    }
}

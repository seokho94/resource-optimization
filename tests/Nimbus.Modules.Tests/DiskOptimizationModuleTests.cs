using Nimbus.Core.History;
using L1Rules = Nimbus.Core.Policy.L1Rules;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Performance;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Modules.Tests;

public class DiskOptimizationModuleTests
{
    private const string SchedulePath = @"\Microsoft\Windows\Defrag\ScheduledDefrag";

    private static ModuleTestEnvironment Env(bool elevated = true)
    {
        var env = new ModuleTestEnvironment
        {
            Host = elevated ? HostKind.Elevated : HostKind.Ui,
            Scope = ChangeScope.Machine,
        };
        env.Volumes.Add("C:", "NTFS", VolumeMediaKind.Ssd).Add("D:", "NTFS", VolumeMediaKind.Hdd).Add("E:", "ReFS", VolumeMediaKind.Ssd);
        env.Tasks.Add(SchedulePath, "<Task/>", enabled: false);
        return env;
    }

    private static async Task<(ScanResult Scan, ChangeSet Plan)> PlanAsync(DiskOptimizationModule module, ModuleTestEnvironment env, params string[] ids)
    {
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var plan = await module.PreviewAsync(scan, new Selection(ids, new Dictionary<string, string>(), SelectionSource.Manual),
            env.CreatePreviewContext(), CancellationToken.None);
        return (scan, plan);
    }

    [Fact]
    public async Task Ssd_volume_builds_exactly_the_volume_O_U_arguments()
    {
        var env = Env();
        var module = new DiskOptimizationModule();
        var (_, plan) = await PlanAsync(module, env, "volume:C:");
        var change = Assert.Single(plan.Changes);

        var outcome = await module.ApplyAsync(change, env.CreateMutationContext(), CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal(["C:", "/O", "/U"], Assert.Single(env.Defrag.Runs));
        Assert.Empty(env.Tasks.Writes);
    }

    [Fact]
    public void Defrag_command_accepts_only_a_drive_letter_and_never_exposes_other_options()
    {
        Assert.Equal(["D:", "/O", "/U"], DefragCommand.Create("D:")!.Arguments);
        Assert.All(new[] { null, "", "C", "C:\\", "c:", "CC:", "C: /D", @"\\?\C:" }, v => Assert.Null(DefragCommand.Create(v)));
        Assert.DoesNotContain(DefragCommand.Create("C:")!.Arguments, a => L1Rules.IsDeniedDefragArgument(a));
        Assert.True(L1Rules.IsDeniedDefragArgument("/d"));
    }

    [Fact]
    public async Task ReFs_volume_is_reported_as_not_applicable_and_never_optimized()
    {
        var env = Env();
        var module = new DiskOptimizationModule();
        var (scan, plan) = await PlanAsync(module, env, "volume:E:");

        var item = scan.Items.Single(i => i.TargetId == "volume:E:");
        Assert.Contains(DiskOptimizationModule.NotApplicableBadge, item.Badges);
        Assert.Empty(plan.Changes);
        Assert.Equal(DiskOptimizationModule.NotApplicableReason, Assert.Single(plan.Excluded).ReasonCode);
        Assert.Empty(env.Defrag.Runs);
    }

    [Fact]
    public async Task Apply_rechecks_that_the_volume_is_still_ntfs()
    {
        var env = Env();
        var module = new DiskOptimizationModule();
        var (_, plan) = await PlanAsync(module, env, "volume:C:");
        var swapped = new ModuleTestEnvironment { Host = HostKind.Elevated, Scope = ChangeScope.Machine };
        swapped.Volumes.Add("C:", "ReFS", VolumeMediaKind.Ssd);

        var outcome = await module.ApplyAsync(plan.Changes[0], swapped.CreateMutationContext(), CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Empty(swapped.Defrag.Runs);
    }

    [Fact]
    public async Task Nonzero_exit_code_is_reported_as_external_tool_error_with_the_code()
    {
        var env = Env();
        env.Defrag.ExitCode = 5;
        var module = new DiskOptimizationModule();
        var (_, plan) = await PlanAsync(module, env, "volume:D:");

        var outcome = await module.ApplyAsync(plan.Changes[0], env.CreateMutationContext(), CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.ExternalTool, outcome.Error!.Code);
        Assert.Equal("ExitCode.5", outcome.Error.DetailCode);
    }

    [Fact]
    public async Task Timeout_is_not_success_and_says_it_may_still_run()
    {
        var env = Env();
        env.Defrag.TimedOut = true;
        var module = new DiskOptimizationModule();
        var (_, plan) = await PlanAsync(module, env, "volume:C:");

        var outcome = await module.ApplyAsync(plan.Changes[0], env.CreateMutationContext(), CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.Timeout, outcome.Error!.Code);
        Assert.Equal(DiskOptimizationModule.StillRunningDetail, outcome.Error.DetailCode);
    }

    [Fact]
    public async Task Apply_is_refused_in_the_ui_host()
    {
        var env = Env();
        var module = new DiskOptimizationModule();
        var (_, plan) = await PlanAsync(module, env, "volume:C:");
        env.Host = HostKind.Ui;

        var outcome = await module.ApplyAsync(plan.Changes[0], env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ErrorCodes.NotPermittedInHost, outcome.Error!.Code);
        Assert.Empty(env.Defrag.Runs);
    }

    [Fact]
    public async Task Scan_in_ui_host_reads_media_trim_last_optimized_and_battery_without_writing()
    {
        var env = Env(elevated: false);
        env.PowerStatus.OnBattery = true;
        var optimized = new DateTimeOffset(2026, 11, 1, 3, 0, 0, TimeSpan.Zero);
        env.Registry.Seed("HKLM", "64", DiskOptimizationCollector.LastOptimizedKey, "C:", "REG_QWORD", BitConverter.GetBytes(optimized.ToFileTime()));
        env.Registry.Seed("HKLM", "64", DiskOptimizationCollector.FileSystemKey, DiskOptimizationCollector.TrimValue, "REG_DWORD", BitConverter.GetBytes(0u));
        env.Registry.WriteLog.Clear();

        var scan = await new DiskOptimizationModule().ScanAsync(env.CreateScanContext(), CancellationToken.None);

        var c = scan.Items.Single(i => i.TargetId == "volume:C:");
        Assert.Equal("Ssd", c.Details![DiskOptimizationModule.DetailMedia]);
        Assert.Equal("1", c.Details[DiskOptimizationModule.DetailTrimEnabled]);
        Assert.Equal(optimized.ToString("O"), c.Details[DiskOptimizationModule.DetailLastOptimized]);
        Assert.Contains(DiskOptimizationModule.OnBatteryBadge, c.Badges);
        var d = scan.Items.Single(i => i.TargetId == "volume:D:");
        Assert.Equal("unknown", d.Details![DiskOptimizationModule.DetailLastOptimized]);
        Assert.Equal("Hdd", d.Details[DiskOptimizationModule.DetailMedia]);
        Assert.Equal(0, env.WriteCount);
    }

    [Fact]
    public void Collector_reports_trim_disabled_and_schedule_state()
    {
        var env = Env(elevated: false);
        env.Registry.Seed("HKLM", "64", DiskOptimizationCollector.FileSystemKey, DiskOptimizationCollector.TrimValue, "REG_DWORD", BitConverter.GetBytes(1u));

        var snapshot = DiskOptimizationCollector.Collect(env.CreateScanContext());

        Assert.False(snapshot.TrimEnabled);
        Assert.Equal(new ScheduledDefragStatus(true, false), snapshot.ScheduledDefrag);
        Assert.Null(snapshot.OnBattery);
        Assert.False(snapshot.Volumes.Single(v => v.Volume == "E:").Applicable);
    }

    [Fact]
    public async Task Schedule_enable_then_rollback_restores_the_original_disabled_state()
    {
        var env = Env();
        var module = new DiskOptimizationModule();
        var (_, plan) = await PlanAsync(module, env, DiskOptimizationModule.ScheduleId);
        var change = Assert.Single(plan.Changes);
        var ctx = env.CreateMutationContext();

        var backup = await module.CaptureAsync(change, ctx, CancellationToken.None);
        var applied = await module.ApplyAsync(change, ctx, CancellationToken.None);
        Assert.True(applied.Success);
        Assert.True(env.Tasks.IsEnabled(SchedulePath));

        var token = new RollbackToken("s-1", change.ItemId, "F-23", change.Scope, TargetKeys.Of(change.Target), backup.Sha256, RollbackKind.Full,
            DateTimeOffset.UtcNow);
        var rollback = await module.RollbackAsync(
            new RollbackRequest(token, backup, applied.After, ConflictResolution.StopOnConflict, "rb-1"), ctx, CancellationToken.None);

        Assert.Equal(RollbackStatus.RolledBack, rollback.Status);
        Assert.False(env.Tasks.IsEnabled(SchedulePath));
    }

    [Fact]
    public async Task Already_enabled_schedule_has_nothing_to_change()
    {
        var env = Env();
        env.Tasks.SetEnabled(SchedulePath, true);
        var (_, plan) = await PlanAsync(new DiskOptimizationModule(), env, DiskOptimizationModule.ScheduleId);

        Assert.Empty(plan.Changes);
        Assert.Equal(DiskOptimizationModule.AlreadyEnabledReason, Assert.Single(plan.Excluded).ReasonCode);
    }

    [Fact]
    public async Task A_change_that_disables_the_schedule_is_refused_by_the_module()
    {
        var env = Env();
        env.Tasks.SetEnabled(SchedulePath, true);
        env.Tasks.Writes.Clear();
        var module = new DiskOptimizationModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var forged = new PlannedChange("i-0001", "F-23", DiskOptimizationModule.EnableScheduleOperation,
            scan.Items.Single(i => i.TargetId == "defrag.schedule").Target,
            new TargetState { Exists = true, Enabled = true }, new TargetState { Exists = true, Enabled = false }, ChangeScope.Machine, RiskLevel.Low,
            RollbackKind.Full, PolicyDecision.Allowed, "x", new Dictionary<string, string>());

        var outcome = await module.ApplyAsync(forged, env.CreateMutationContext(), CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Empty(env.Tasks.Writes);
    }
}

public class DiskOptimizationPolicyTests
{
    [Fact]
    public void Only_enabling_ScheduledDefrag_is_allowed_among_microsoft_tasks()
    {
        const string path = @"\Microsoft\Windows\Defrag\ScheduledDefrag";
        Assert.False(Nimbus.Core.Policy.PolicyEvaluator.EvaluateScheduledTaskChange(path, true).IsDenied);
        Assert.True(Nimbus.Core.Policy.PolicyEvaluator.EvaluateScheduledTaskChange(path, false).IsDenied);
        Assert.True(Nimbus.Core.Policy.PolicyEvaluator.EvaluateScheduledTaskChange(@"\Microsoft\Windows\Defrag\Other", true).IsDenied);
        Assert.True(Nimbus.Core.Policy.PolicyEvaluator.EvaluateScheduledTaskChange(@"\Microsoft\Windows\Defrag\..\ScheduledDefrag", true).IsDenied);
    }
}

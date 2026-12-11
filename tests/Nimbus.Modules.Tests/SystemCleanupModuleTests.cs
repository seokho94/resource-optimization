using Nimbus.Core.History;
using Nimbus.Core.Paths;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Cleanup;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Modules.Tests;

/// <summary>시스템 범위 정리: F-02 시스템 TEMP·WER(상승 작업자 전용)와 F-03 업데이트 캐시·배달 최적화·DISM.</summary>
public class SystemCleanupModuleTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly DateTime Now = FixedClock.DefaultNow.UtcDateTime;
    private static readonly DateTime Old = Now.AddDays(-30);
    private static readonly DateTime Fresh = Now.AddHours(-1);

    private static readonly UpdateCacheOptions FastOptions = new(
        TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(5), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30));

    private const string RebootPendingKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending";

    private static ModuleTestEnvironment Elevated() => new() { Host = HostKind.Elevated, Scope = ChangeScope.Machine };

    // ---- F-02 시스템 범위 ----

    private static CleanupRulesFile SystemRules() => new(1, "cleanup-rules", "test", DateTimeOffset.UnixEpoch, "1.0.0",
    [
        new CleanupRule("temp.system", 1, "F-02", "g", "machine", "WindowsTemp", [""], new RuleFilters(168, MaxDepth: 16), "low", true, false,
            new RuleText(new RuleLocalizedText("t", "t"), new RuleLocalizedText("t", "t"))),
        new CleanupRule("wer.machine", 1, "F-02", "g", "machine", "WerMachine", [""], new RuleFilters(168, MaxDepth: 8), "low", true, false,
            new RuleText(new RuleLocalizedText("w", "w"), new RuleLocalizedText("w", "w"))),
    ]);

    private static async Task<ChangeSet> PlanAsync(IOptimizationModule m, ModuleTestEnvironment env, params string[] ids)
    {
        var scan = await m.ScanAsync(env.CreateScanContext(), Ct);
        return await m.PreviewAsync(scan, new Selection(ids, new Dictionary<string, string>(), SelectionSource.Manual), env.CreatePreviewContext(), Ct);
    }

    [Fact]
    public async Task Elevated_host_deletes_old_system_temp_and_wer_files_and_keeps_recent_ones()
    {
        var env = Elevated();
        env.Files.AddFile("WindowsTemp", "a.tmp", 100, Old).AddFile("WindowsTemp", "new.tmp", 9, Fresh)
            .AddFile("WerMachine", "Report\\r.wer", 50, Old);
        var module = new TempCleanupModule(SystemRules);

        var plan = await PlanAsync(module, env, "temp.system", "wer.machine");
        Assert.All(plan.Changes, c => Assert.Equal(ChangeScope.Machine, c.Scope));
        foreach (var change in plan.Changes)
        {
            Assert.True((await module.ApplyAsync(change, env.CreateMutationContext(), Ct)).Success);
        }

        Assert.False(env.Files.Exists("WindowsTemp", "a.tmp"));
        Assert.True(env.Files.Exists("WindowsTemp", "new.tmp"));
        Assert.False(env.Files.Exists("WerMachine", "Report\\r.wer"));
    }

    [Fact]
    public async Task Ui_process_never_deletes_system_scope_items_even_with_a_valid_plan()
    {
        var env = new ModuleTestEnvironment { Host = HostKind.Ui, Scope = ChangeScope.Machine };
        env.Files.AddFile("WindowsTemp", "a.tmp", 100, Old);
        var module = new TempCleanupModule(SystemRules);
        var plan = await PlanAsync(module, env, "temp.system");
        var change = Assert.Single(plan.Changes);

        var outcome = await module.ApplyAsync(change, env.CreateMutationContext(), Ct);

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.NotPermittedInHost, outcome.Error!.Code);
        Assert.True(env.Files.Exists("WindowsTemp", "a.tmp"));
        Assert.Empty(env.Files.WriteLog);
    }

    [Fact]
    public async Task Elevated_host_refuses_user_scope_items_and_user_host_sees_machine_items_only_as_estimates()
    {
        var env = Elevated();
        env.Files.AddFile("UserTemp", "u.tmp", 1, Old);
        var module = new TempCleanupModule(() => new CleanupRulesFile(1, "cleanup-rules", "t", DateTimeOffset.UnixEpoch, "1.0.0",
        [
            .. SystemRules().Rules,
            new CleanupRule("temp.user", 1, "F-02", "g", "user", "UserTemp", [""], new RuleFilters(24), "low", true, true,
                new RuleText(new RuleLocalizedText("u", "u"), new RuleLocalizedText("u", "u"))),
        ]));

        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);

        Assert.DoesNotContain(scan.Items, i => i.Scope == ChangeScope.User); // 작업자는 사용자 범위 대상을 만들지 않는다.

        var forged = new PlannedChange("i-1", "F-02", FileCleanupModuleBase.DeleteOperation,
            new TargetRef { Type = TargetType.FileSet, Key = "UserTemp", ValueName = "temp.user" }, null, null,
            ChangeScope.User, RiskLevel.Low, RollbackKind.None, PolicyDecision.Allowed, "x", new Dictionary<string, string>());
        Assert.Equal(ErrorCodes.NotPermittedInHost, (await module.ApplyAsync(forged, env.CreateMutationContext(), Ct)).Error!.Code);
        Assert.True(env.Files.Exists("UserTemp", "u.tmp"));

        var ui = new ModuleTestEnvironment { Host = HostKind.Ui };
        var uiScan = await module.ScanAsync(ui.CreateScanContext(), Ct);
        Assert.Contains(uiScan.Items, i => i.Scope == ChangeScope.Machine);
    }

    [Fact]
    public void Real_policy_evaluator_accepts_cleanup_targets_only_in_their_own_scope()
    {
        var policy = new RegistryPolicyEvaluator();
        var temp = new TargetRef { Type = TargetType.FileSet, Key = nameof(AllowedRootId.WindowsTemp), ValueName = "temp.system" };
        var user = new TargetRef { Type = TargetType.FileSet, Key = nameof(AllowedRootId.UserTemp), ValueName = "temp.user" };

        Assert.Equal(PolicyDecision.Allowed, policy.Evaluate(temp, ChangeScope.Machine, RiskLevel.Low).Decision);
        Assert.Equal(PolicyDecision.Denied, policy.Evaluate(temp, ChangeScope.User, RiskLevel.Low).Decision);
        Assert.Equal(PolicyDecision.Allowed, policy.Evaluate(user, ChangeScope.User, RiskLevel.Low).Decision);
        Assert.Equal(PolicyDecision.Denied, policy.Evaluate(new TargetRef { Type = TargetType.FileSet, Key = "SystemRoot" }, ChangeScope.Machine, RiskLevel.Low).Decision);
    }

    // ---- F-03 ----

    private static ModuleTestEnvironment UpdateEnv(bool wuauservRunning = true, bool bitsRunning = false)
    {
        var env = Elevated();
        env.Files.AddFile("UpdateDownload", "a.cab", 1000, Fresh).AddFile("UpdateDownload", "sub\\b.psf", 500, Old);
        env.Services.AddService("wuauserv", wuauservRunning, "Manual").AddService("bits", bitsRunning, "Automatic");
        return env;
    }

    private static UpdateCacheModule Module() => new(FastOptions);

    private static async Task<(PlannedChange Change, ApplyOutcome Outcome)> ApplyOneAsync(UpdateCacheModule m, ModuleTestEnvironment env, string id)
    {
        var plan = await PlanAsync(m, env, id);
        var change = Assert.Single(plan.Changes);
        return (change, await m.ApplyAsync(change, env.CreateMutationContext(), Ct));
    }

    [Fact]
    public void Descriptor_is_machine_only_required_elevation_and_never_scheduled()
    {
        var d = Module().Descriptor;
        Assert.Equal(ScopeSupport.Machine, d.Scopes);
        Assert.Equal(ElevationRequirement.Required, d.Elevation);
        Assert.False(d.IsAllowedOn(HostKind.Scheduled));
        Assert.True(d.LockedOnManagedPc);
        Assert.Null(d.Validate());
    }

    [Fact]
    public async Task Download_cleanup_stops_services_then_deletes_then_restarts_only_the_ones_that_were_running()
    {
        var env = UpdateEnv(wuauservRunning: true, bitsRunning: false);

        var (_, outcome) = await ApplyOneAsync(Module(), env, UpdateCacheModule.DownloadId);

        Assert.True(outcome.Success);
        Assert.Equal(2, outcome.ProcessedCount);
        Assert.Equal(1500, outcome.FreedBytesEstimate);
        Assert.Equal(["stop:wuauserv", "delete:UpdateDownload:a.cab", "delete:UpdateDownload:sub\\b.psf", "start:wuauserv"], env.Events);
        Assert.True(env.Services.IsRunning("wuauserv"));
        Assert.False(env.Services.IsRunning("bits"));
        Assert.Equal("Manual", env.Services.StartTypeOf("wuauserv")); // 시작 유형은 바꾸지 않는다.
        Assert.Empty(env.RecoveryFlags.Flags);                         // 끝나면 복구 플래그를 지운다.
    }

    [Fact]
    public async Task Recovery_flag_is_written_before_any_service_is_stopped()
    {
        var env = UpdateEnv();
        var module = Module();
        var plan = await PlanAsync(module, env, UpdateCacheModule.DownloadId);
        string? flagAtStop = null;
        var observing = new ObservingServices(env.Services, () => flagAtStop ??= string.Join(",", env.RecoveryFlags.Flags.Keys));

        var outcome = await module.ApplyAsync(plan.Changes[0], WithServices(env, observing), Ct);

        Assert.True(outcome.Success);
        Assert.Equal("pending-s-1.json", flagAtStop);
    }

    [Fact]
    public async Task Services_are_restarted_when_deletion_throws()
    {
        var env = UpdateEnv(wuauservRunning: true, bitsRunning: true);
        env.Faults.FailAllWrites = true;
        var module = Module();
        var plan = await PlanAsync(module, env, UpdateCacheModule.DownloadId);

        await Assert.ThrowsAsync<InjectedFaultException>(() => module.ApplyAsync(plan.Changes[0], env.CreateMutationContext(), Ct));

        Assert.True(env.Services.IsRunning("wuauserv"));
        Assert.True(env.Services.IsRunning("bits"));
        Assert.Empty(env.RecoveryFlags.Flags);
    }

    [Fact]
    public async Task Services_are_restarted_when_the_operation_is_cancelled()
    {
        var env = UpdateEnv(wuauservRunning: true, bitsRunning: true);
        env.Services.NeverStops.Add("bits"); // bits를 기다리는 동안 취소
        var module = new UpdateCacheModule(FastOptions with { ServiceStopTimeout = TimeSpan.FromSeconds(30) });
        var plan = await PlanAsync(module, env, UpdateCacheModule.DownloadId);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => module.ApplyAsync(plan.Changes[0], env.CreateMutationContext(), cts.Token));

        Assert.True(env.Services.IsRunning("wuauserv"));
        Assert.Contains("start:wuauserv", env.Events);
        Assert.DoesNotContain(env.Events, e => e.StartsWith("delete:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Stop_timeout_skips_deletion_reports_failure_and_still_restarts_services()
    {
        var env = UpdateEnv(wuauservRunning: true, bitsRunning: true);
        env.Services.NeverStops.Add("bits");

        var (_, outcome) = await ApplyOneAsync(Module(), env, UpdateCacheModule.DownloadId);

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.Timeout, outcome.Error!.Code);
        Assert.Equal(UpdateCacheModule.ServiceStopFailedDetail, outcome.Error.DetailCode);
        Assert.True(env.Files.Exists("UpdateDownload", "a.cab"));
        Assert.True(env.Services.IsRunning("wuauserv")); // 먼저 멈춘 서비스도 되살린다.
        Assert.True(env.Services.IsRunning("bits"));
        Assert.Empty(env.RecoveryFlags.Flags);
    }

    [Fact]
    public async Task Stop_exception_skips_deletion_and_restores_services()
    {
        var env = UpdateEnv(wuauservRunning: true, bitsRunning: true);
        env.Services.ThrowOnStop.Add("bits");

        var (_, outcome) = await ApplyOneAsync(Module(), env, UpdateCacheModule.DownloadId);

        Assert.False(outcome.Success);
        Assert.Equal(UpdateCacheModule.ServiceStopFailedDetail, outcome.Error!.DetailCode);
        Assert.Empty(env.Files.WriteLog);
        Assert.True(env.Services.IsRunning("wuauserv"));
        Assert.True(env.Services.IsRunning("bits"));
    }

    [Fact]
    public async Task Restart_failure_is_reported_and_keeps_the_recovery_flag_for_the_next_run()
    {
        var env = UpdateEnv(wuauservRunning: true);
        env.Services.ThrowOnStart.Add("wuauserv");

        var (_, outcome) = await ApplyOneAsync(Module(), env, UpdateCacheModule.DownloadId);

        Assert.False(outcome.Success);
        Assert.Equal(UpdateCacheModule.ServiceRestartFailedDetail, outcome.Error!.DetailCode);
        Assert.Equal(2, outcome.ProcessedCount); // 삭제는 끝났다.
        Assert.Single(env.RecoveryFlags.Flags);
        Assert.Contains(env.Log.Entries, e => e.EventId == "cleanup.update.restartFailed");
    }

    [Fact]
    public async Task Services_are_not_touched_when_the_recovery_flag_cannot_be_written()
    {
        var env = UpdateEnv();
        var module = Module();
        var plan = await PlanAsync(module, env, UpdateCacheModule.DownloadId);

        var outcome = await module.ApplyAsync(plan.Changes[0], WithFlags(env, new ThrowingFlags()), Ct);

        Assert.False(outcome.Success);
        Assert.Equal(UpdateCacheModule.RecoveryFlagFailedDetail, outcome.Error!.DetailCode);
        Assert.Empty(env.Services.Calls);
        Assert.Empty(env.Files.WriteLog);
    }

    [Fact]
    public async Task Download_cleanup_without_running_services_does_not_use_the_service_controller()
    {
        var env = UpdateEnv(wuauservRunning: false, bitsRunning: false);

        var (_, outcome) = await ApplyOneAsync(Module(), env, UpdateCacheModule.DownloadId);

        Assert.True(outcome.Success);
        Assert.Empty(env.Services.Calls);
        Assert.Empty(env.RecoveryFlags.Flags);
    }

    [Fact]
    public async Task Reboot_pending_makes_every_item_unselectable_and_apply_refuses()
    {
        var env = UpdateEnv();
        env.Registry.SeedKey("HKLM", "64", RebootPendingKey);
        var module = Module();

        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);
        Assert.All(scan.Items, i => { Assert.False(i.DefaultSelected); Assert.Contains(UpdateCacheModule.RebootPendingBadge, i.Badges); });

        var plan = await PlanAsync(module, env, UpdateCacheModule.DownloadId, UpdateCacheModule.ComponentStoreId);
        Assert.Empty(plan.Changes);
        Assert.All(plan.Excluded, e => Assert.Equal(UpdateCacheModule.SkippedRebootPending, e.ReasonCode));

        // 계획 뒤에 재부팅 대기가 생긴 경우: 적용이 다시 확인한다.
        var env2 = UpdateEnv();
        var plan2 = await PlanAsync(module, env2, UpdateCacheModule.DownloadId);
        env2.Registry.SeedKey("HKLM", "64", RebootPendingKey);
        var outcome = await module.ApplyAsync(plan2.Changes[0], env2.CreateMutationContext(), Ct);
        Assert.Equal(ErrorCodes.Precondition, outcome.Error!.Code);
        Assert.Empty(env2.Services.Calls);
        Assert.Empty(env2.Files.WriteLog);
    }

    [Fact]
    public async Task Ui_process_cannot_apply_any_update_cache_item()
    {
        foreach (var id in new[] { UpdateCacheModule.DownloadId, UpdateCacheModule.DeliveryOptimizationId, UpdateCacheModule.ComponentStoreId })
        {
            var env = UpdateEnv();
            var module = Module();
            var plan = await PlanAsync(module, env, id);
            var change = Assert.Single(plan.Changes);

            foreach (var ui in new[] { HostKind.Ui, HostKind.Scheduled })
            {
                env.Host = ui;
                var outcome = await module.ApplyAsync(change, env.CreateMutationContext(), Ct);
                Assert.Equal(ErrorCodes.NotPermittedInHost, outcome.Error!.Code);
            }

            // 범위를 사용자로 바꿔치기해도 상승 작업자는 받지 않는다.
            env.Host = HostKind.Elevated;
            env.Scope = ChangeScope.User;
            Assert.Equal(ErrorCodes.NotPermittedInHost, (await module.ApplyAsync(change, env.CreateMutationContext(), Ct)).Error!.Code);

            Assert.Empty(env.Files.WriteLog);
            Assert.Empty(env.Services.Calls);
            Assert.Empty(env.Tools.Runs);
        }
    }

    [Fact]
    public async Task Forged_targets_and_operations_are_refused()
    {
        var env = UpdateEnv();
        var module = Module();
        var plan = await PlanAsync(module, env, UpdateCacheModule.DownloadId);
        var real = plan.Changes[0];

        var forged = new[]
        {
            real with { Target = real.Target with { Key = "UserTemp" } },
            real with { Operation = UpdateCacheModule.StartComponentCleanupOperation },
            real with { Target = new TargetRef { Type = TargetType.SystemParameter, Key = "ResetAll", ValueName = "x" }, Operation = "Anything" },
            real with { ModuleId = "F-02" },
        };

        foreach (var change in forged)
        {
            Assert.Equal(ErrorCodes.NotPermittedInHost, (await module.ApplyAsync(change, env.CreateMutationContext(), Ct)).Error!.Code);
        }

        Assert.Empty(env.Files.WriteLog);
        Assert.Empty(env.Tools.Runs);
    }

    [Fact]
    public async Task Delivery_optimization_runs_the_fixed_tool_with_a_ten_minute_limit_and_reports_nonzero_exit_as_external_tool_failure()
    {
        var env = UpdateEnv();
        var (_, ok) = await ApplyOneAsync(new UpdateCacheModule(), env, UpdateCacheModule.DeliveryOptimizationId);
        Assert.True(ok.Success);
        Assert.Equal((ExternalTool.DeliveryOptimizationClear, TimeSpan.FromMinutes(10)), Assert.Single(env.Tools.Runs));
        Assert.Empty(env.Services.Calls);

        var failing = UpdateEnv();
        failing.Tools.Returns(ExternalTool.DeliveryOptimizationClear, 1);
        var (_, bad) = await ApplyOneAsync(Module(), failing, UpdateCacheModule.DeliveryOptimizationId);
        Assert.False(bad.Success);
        Assert.Equal(ErrorCodes.ExternalTool, bad.Error!.Code);
    }

    [Fact]
    public async Task Dism_runs_analysis_first_and_cleans_only_when_recommended_with_a_thirty_minute_limit()
    {
        var env = UpdateEnv();
        env.Tools.Returns(ExternalTool.DismAnalyzeComponentStore, 0, "Component Store Cleanup Recommended : Yes\r\n");

        var (_, outcome) = await ApplyOneAsync(new UpdateCacheModule(), env, UpdateCacheModule.ComponentStoreId);

        Assert.True(outcome.Success);
        Assert.Equal(["run:DismAnalyzeComponentStore", "run:DismStartComponentCleanup"], env.Events);
        Assert.Equal(TimeSpan.FromMinutes(30), env.Tools.Runs[1].Timeout);
        Assert.Equal(2, env.Progress.Count); // 분석·정리 단계 진행 표시

        var notNeeded = UpdateEnv();
        notNeeded.Tools.Returns(ExternalTool.DismAnalyzeComponentStore, 0, "Component Store Cleanup Recommended : No");
        var (_, skipped) = await ApplyOneAsync(Module(), notNeeded, UpdateCacheModule.ComponentStoreId);
        Assert.True(skipped.Success);
        Assert.Equal(0, skipped.ProcessedCount);
        Assert.Equal([ExternalTool.DismAnalyzeComponentStore], notNeeded.Tools.Runs.Select(r => r.Tool));
    }

    [Fact]
    public async Task Dism_cleanup_timeout_is_reported_as_failure_not_success()
    {
        var env = UpdateEnv();
        env.Tools.Returns(ExternalTool.DismAnalyzeComponentStore, 0, "Component Store Cleanup Recommended : Yes")
            .TimesOut(ExternalTool.DismStartComponentCleanup);

        var (_, outcome) = await ApplyOneAsync(Module(), env, UpdateCacheModule.ComponentStoreId);

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.Timeout, outcome.Error!.Code);
        Assert.Equal(UpdateCacheModule.StillRunningDetail, outcome.Error.DetailCode);
        Assert.Equal(0, outcome.ProcessedCount);
    }

    [Fact]
    public async Task Dism_analysis_timeout_failure_and_start_failure_are_failures_and_cleanup_never_starts()
    {
        foreach (var setup in new Action<FakeToolRunner>[]
        {
            t => t.TimesOut(ExternalTool.DismAnalyzeComponentStore),
            t => t.Returns(ExternalTool.DismAnalyzeComponentStore, 5),
            t => t.Throws(ExternalTool.DismAnalyzeComponentStore),
        })
        {
            var env = UpdateEnv();
            setup(env.Tools);
            var (_, outcome) = await ApplyOneAsync(Module(), env, UpdateCacheModule.ComponentStoreId);
            Assert.False(outcome.Success);
            Assert.DoesNotContain(env.Tools.Runs, r => r.Tool == ExternalTool.DismStartComponentCleanup);
        }
    }

    [Fact]
    public async Task Dism_cleanup_exit_code_3010_succeeds_and_asks_for_reboot_while_other_codes_fail()
    {
        var env = UpdateEnv();
        env.Tools.Returns(ExternalTool.DismAnalyzeComponentStore, 0, "Component Store Cleanup Recommended : Yes")
            .Returns(ExternalTool.DismStartComponentCleanup, 3010);
        var (_, reboot) = await ApplyOneAsync(Module(), env, UpdateCacheModule.ComponentStoreId);
        Assert.True(reboot.Success);
        Assert.True(reboot.RebootRequired);

        var failing = UpdateEnv();
        failing.Tools.Returns(ExternalTool.DismAnalyzeComponentStore, 0, "Component Store Cleanup Recommended : Yes")
            .Returns(ExternalTool.DismStartComponentCleanup, 1);
        var (_, bad) = await ApplyOneAsync(Module(), failing, UpdateCacheModule.ComponentStoreId);
        Assert.False(bad.Success);
        Assert.Equal(ErrorCodes.ExternalTool, bad.Error!.Code);
    }

    [Fact]
    public async Task Scan_never_runs_external_tools_or_changes_services()
    {
        var env = UpdateEnv();
        var scan = await Module().ScanAsync(env.CreateScanContext(), Ct);

        Assert.Equal(3, scan.Items.Count);
        Assert.Empty(env.Tools.Runs);
        Assert.Empty(env.Services.Calls);
        Assert.Equal(1500, scan.Items.Single(i => i.TargetId == UpdateCacheModule.DownloadId).EstimatedBytes);
        Assert.False(scan.Items.Single(i => i.TargetId == UpdateCacheModule.ComponentStoreId).DefaultSelected);
        Assert.All(scan.Items, i => Assert.Equal(ChangeScope.Machine, i.Scope));
    }

    [Theory]
    [InlineData("Component Store Cleanup Recommended : Yes", true)]
    [InlineData("  Component Store Cleanup Recommended : yes  \r\n", true)]
    [InlineData("Component Store Cleanup Recommended : No", false)]
    [InlineData("Something else : Yes", false)]
    [InlineData("", false)]
    public void Cleanup_recommendation_is_read_from_the_english_analysis_output(string output, bool expected) =>
        Assert.Equal(expected, UpdateCacheModule.CleanupRecommended(output));

    // ---- 도우미 ----

    private static MutationContext WithServices(ModuleTestEnvironment env, IServiceController controller)
    {
        var b = env.CreateMutationContext();
        return Rebuild(b, services: b.Services, controller: controller);
    }

    private static MutationContext WithFlags(ModuleTestEnvironment env, IRecoveryFlagStore flags)
    {
        var b = env.CreateMutationContext();
        return Rebuild(b, flags: flags);
    }

    private static MutationContext Rebuild(MutationContext b, IServiceReader? services = null, IServiceController? controller = null, IRecoveryFlagStore? flags = null) => new()
    {
        Host = b.Host, Files = b.Files, Registry = b.Registry, Services = services ?? b.Services, Tasks = b.Tasks, Signatures = b.Signatures,
        Processes = b.Processes, EventLog = b.EventLog, Environment = b.Environment, Definitions = b.Definitions, Clock = b.Clock,
        Progress = b.Progress, Log = b.Log, SessionId = b.SessionId, Scope = b.Scope, FileWriter = b.FileWriter,
        RegistryWriter = b.RegistryWriter, ServiceController = controller ?? b.ServiceController, TaskWriter = b.TaskWriter,
        RecoveryFlags = flags ?? b.RecoveryFlags, Artifacts = b.Artifacts, ToolRunner = b.ToolRunner,
    };

    private sealed class ObservingServices(StubServices inner, Action onStop) : IServiceController
    {
        public void ChangeStartType(string serviceName, string startType) => inner.ChangeStartType(serviceName, startType);
        public void Start(string serviceName) => inner.Start(serviceName);

        public void Stop(string serviceName)
        {
            onStop();
            inner.Stop(serviceName);
        }
    }

    private sealed class ThrowingFlags : IRecoveryFlagStore
    {
        public void Write(string name, string content) => throw new IOException("disk full");
        public void Delete(string name) { }
    }
}

using System.Runtime.InteropServices;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Startup;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Modules.Tests;

/// <summary>F-07: 로그온 트리거 작업 수집, 시스템 작업 제외, 비활성화와 롤백.</summary>
public class ScheduledTasksModuleTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private readonly ScheduledTasksModule _module = new();

    private static string Xml(string trigger, string userId = "S-1-5-21-test") => $"""
        <Task xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Author>Contoso</Author></RegistrationInfo>
          <Triggers>{trigger}</Triggers>
          <Principals><Principal id="Author"><UserId>{userId}</UserId></Principal></Principals>
          <Actions><Exec><Command>C:\Contoso\agent.exe</Command></Exec></Actions>
        </Task>
        """;

    private const string Logon = "<LogonTrigger><Enabled>true</Enabled></LogonTrigger>";
    private const string Daily = "<CalendarTrigger><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger>";

    private static ModuleTestEnvironment Seeded()
    {
        var env = new ModuleTestEnvironment();
        env.Tasks.Add(@"\ContosoUpdater", Xml(Logon));
        env.Tasks.Add(@"\ContosoDaily", Xml(Daily));
        env.Tasks.Add(@"\Microsoft\Windows\Shell\LogonThing", Xml(Logon));
        env.Tasks.Add(@"\Nimbus\Scheduled", Xml(Logon));
        env.Tasks.Add(@"\HiddenLogon", Xml(Logon), hidden: true);
        env.Tasks.Add(@"\OffTrigger", Xml("<LogonTrigger><Enabled>false</Enabled></LogonTrigger>"));
        env.Tasks.Add(@"\Broken", "<Task");
        env.Tasks.Add(@"\AdminTask", Xml(Logon, "S-1-5-18"), enabled: false);
        return env;
    }

    private static async Task<ChangeSet> PlanAsync(ScheduledTasksModule m, ScanResult scan, ModuleTestEnvironment env, params string[] ids) =>
        await m.PreviewAsync(scan, new Selection(ids, new Dictionary<string, string>(), SelectionSource.Manual), env.CreatePreviewContext(), Ct);

    [Fact]
    public async Task Scan_lists_only_logon_trigger_tasks_and_excludes_system_and_own_tasks()
    {
        var env = Seeded();

        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);

        Assert.Equal(ScanStatus.Completed, scan.Status);
        Assert.Equal([@"\AdminTask", @"\ContosoUpdater"], scan.Items.Select(i => i.TargetId).Order().ToArray());
        Assert.All(scan.Items, i => Assert.Equal(TargetType.ScheduledTask, i.Target.Type));
        Assert.All(scan.Items, i => Assert.False(i.DefaultSelected));
        Assert.Equal(@"C:\Contoso\agent.exe", scan.Items.Single(i => i.TargetId == @"\ContosoUpdater").Details![ScheduledTasksModule.DetailCommand]);
    }

    [Fact]
    public async Task Scan_marks_disabled_tasks_and_splits_scope_by_principal()
    {
        var env = Seeded();
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);

        var admin = scan.Items.Single(i => i.TargetId == @"\AdminTask");
        Assert.Contains("disabled", admin.Badges);
        Assert.Null(admin.Proposed);
        Assert.Equal(ChangeScope.Machine, admin.Scope);
        Assert.Equal(ChangeScope.User, scan.Items.Single(i => i.TargetId == @"\ContosoUpdater").Scope);
    }

    [Fact]
    public async Task Scan_reports_partial_when_scheduler_is_unavailable()
    {
        var env = new ModuleTestEnvironment();
        var inner = env.CreateScanContext();
        var ctx = new ScanContext
        {
            Host = inner.Host, Files = inner.Files, Registry = inner.Registry, Services = inner.Services,
            Tasks = new ThrowingTasks(), Signatures = inner.Signatures, Processes = inner.Processes, EventLog = inner.EventLog,
            Environment = inner.Environment, Definitions = inner.Definitions, Clock = inner.Clock, Progress = inner.Progress, Log = inner.Log,
        };
        var scan = await _module.ScanAsync(ctx, Ct);
        Assert.Equal(ScanStatus.Partial, scan.Status);
        Assert.Empty(scan.Items);
    }
    private sealed class ThrowingTasks : ITaskSchedulerReader
    {
        public IReadOnlyList<TaskInfo> Enumerate(bool includeHidden) => throw new COMException("denied", unchecked((int)0x80070005));
        public string? GetXml(string taskPath) => null;
    }

    [Fact]
    public async Task Preview_excludes_system_task_even_if_selected_by_hand()
    {
        var env = Seeded();
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);
        var fake = scan.Items.Single(i => i.TargetId == @"\ContosoUpdater") with
        {
            TargetId = @"\Microsoft\Windows\X",
            Target = new TargetRef { Type = TargetType.ScheduledTask, TaskPath = @"\Microsoft\Windows\X" },
        };
        var forged = scan with { Items = [.. scan.Items, fake] };

        var plan = await PlanAsync(_module, forged, env, @"\Microsoft\Windows\X", @"\AdminTask");

        Assert.Empty(plan.Changes);
        Assert.Equal(2, plan.Excluded.Count);
    }

    [Fact]
    public async Task Apply_disables_task_without_touching_its_definition()
    {
        var env = Seeded();
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);
        var plan = await PlanAsync(_module, scan, env, @"\ContosoUpdater");
        var change = Assert.Single(plan.Changes);
        var xmlBefore = env.Tasks.GetXml(@"\ContosoUpdater");

        var outcome = await _module.ApplyAsync(change, env.CreateMutationContext(), Ct);

        Assert.True(outcome.Success);
        Assert.False(env.Tasks.IsEnabled(@"\ContosoUpdater"));
        Assert.Equal([@"\ContosoUpdater|False"], env.Tasks.Writes);
        Assert.Equal(xmlBefore, env.Tasks.GetXml(@"\ContosoUpdater"));
        var verify = await _module.VerifyAsync(change, await _module.CaptureAsync(change, env.CreateMutationContext(), Ct), env.CreateMutationContext(), Ct);
        Assert.Equal(VerifyStatus.Matched, verify.Status);
    }

    [Fact]
    public async Task Apply_is_idempotent_when_already_disabled()
    {
        var env = Seeded();
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);
        var change = Assert.Single((await PlanAsync(_module, scan, env, @"\ContosoUpdater")).Changes);
        env.Tasks.SetEnabled(@"\ContosoUpdater", false);
        env.Tasks.Writes.Clear();

        var outcome = await _module.ApplyAsync(change, env.CreateMutationContext(), Ct);

        Assert.True(outcome.Success);
        Assert.Empty(env.Tasks.Writes);
    }

    [Fact]
    public async Task Apply_fails_with_target_changed_when_definition_was_edited_after_scan()
    {
        var env = Seeded();
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);
        var change = Assert.Single((await PlanAsync(_module, scan, env, @"\ContosoUpdater")).Changes);
        var edited = new ModuleTestEnvironment();
        edited.Tasks.Add(@"\ContosoUpdater", Xml(Logon) + "<!-- edited -->");

        var outcome = await _module.ApplyAsync(change, edited.CreateMutationContext(), Ct);

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.TargetChanged, outcome.Error!.Code);
        Assert.Empty(edited.Tasks.Writes);
    }

    [Fact]
    public async Task Apply_maps_access_denied_and_machine_scope_requires_elevated_host()
    {
        var env = Seeded();
        env.Tasks.FailWith = new UnauthorizedAccessException();
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);
        var change = Assert.Single((await PlanAsync(_module, scan, env, @"\ContosoUpdater")).Changes);
        var denied = await _module.ApplyAsync(change, env.CreateMutationContext(), Ct);
        Assert.Equal(ErrorCodes.AccessDenied, denied.Error!.Code);

        // 시스템 범위 항목은 상승 호스트가 아니면 처리하지 않는다.
        var machine = change with { Scope = ChangeScope.Machine };
        var wrongHost = await _module.ApplyAsync(machine, env.CreateMutationContext(), Ct);
        Assert.Equal(ErrorCodes.NotPermittedInHost, wrongHost.Error!.Code);
    }

    [Fact]
    public async Task Rollback_restores_enabled_state_and_is_idempotent()
    {
        var env = Seeded();
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);
        var change = Assert.Single((await PlanAsync(_module, scan, env, @"\ContosoUpdater")).Changes);
        var ctx = env.CreateMutationContext();
        var backup = await _module.CaptureAsync(change, ctx, Ct);
        var applied = await _module.ApplyAsync(change, ctx, Ct);
        var token = new RollbackToken("s-1", change.ItemId, _module.Descriptor.Id, change.Scope, TargetKeys.Of(change.Target),
            backup.Sha256, RollbackKind.Full, env.Clock.UtcNow);
        var request = new RollbackRequest(token, backup, applied.After, ConflictResolution.StopOnConflict, "r-1");

        var first = await _module.RollbackAsync(request, ctx, Ct);
        Assert.Equal(RollbackStatus.RolledBack, first.Status);
        Assert.True(env.Tasks.IsEnabled(@"\ContosoUpdater"));

        var second = await _module.RollbackAsync(request, ctx, Ct);
        Assert.Equal(RollbackStatus.AlreadyAtBefore, second.Status);
    }

    [Fact]
    public async Task Rollback_stops_on_conflict_when_user_changed_state_meanwhile()
    {
        var env = Seeded();
        var scan = await _module.ScanAsync(env.CreateScanContext(), Ct);
        var change = Assert.Single((await PlanAsync(_module, scan, env, @"\ContosoUpdater")).Changes);
        var ctx = env.CreateMutationContext();
        var backup = await _module.CaptureAsync(change, ctx, Ct);
        await _module.ApplyAsync(change, ctx, Ct);
        var token = new RollbackToken("s-1", change.ItemId, _module.Descriptor.Id, change.Scope, TargetKeys.Of(change.Target),
            backup.Sha256, RollbackKind.Full, env.Clock.UtcNow);
        // 롤백 직전 사용자가 직접 다시 켠 것으로 가정: 현재 상태가 '변경 후'와 다르다.
        env.Tasks.SetEnabled(@"\ContosoUpdater", true);
        var request = new RollbackRequest(token, backup, new TargetState { Exists = true, Enabled = false }, ConflictResolution.StopOnConflict, "r-1");

        var outcome = await _module.RollbackAsync(request, ctx, Ct);

        Assert.Equal(RollbackStatus.AlreadyAtBefore, outcome.Status); // 이미 변경 전 상태이므로 쓰지 않는다.
    }

    [Fact]
    public async Task Rollback_rejects_token_for_protected_or_foreign_target()
    {
        var env = Seeded();
        var ctx = env.CreateMutationContext();
        var state = new TargetState { Exists = true, Enabled = true };
        var backup = new BackupRecord(state, [], env.Clock.UtcNow, BackupHash.Compute(state));
        var target = new TargetRef { Type = TargetType.ScheduledTask, TaskPath = @"\Microsoft\Windows\Shell\LogonThing" };
        var token = new RollbackToken("s-1", "i-1", "F-07", ChangeScope.User, TargetKeys.Of(target), backup.Sha256, RollbackKind.Full, env.Clock.UtcNow);

        var outcome = await _module.RollbackAsync(new RollbackRequest(token, backup, null, ConflictResolution.StopOnConflict, "r-1"), ctx, Ct);

        Assert.Equal(RollbackStatus.Failed, outcome.Status);
        Assert.Equal(ErrorCodes.TokenMismatch, outcome.Error!.Code);
        Assert.Empty(env.Tasks.Writes);
    }
}


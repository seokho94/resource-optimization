using Nimbus.Engine.Model;
using Nimbus.Modules.Startup;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.Services;

/// <summary>S-08 예약 작업 탭 한 줄. <see cref="CanToggle"/>이 false이면 이미 꺼진 작업이다.</summary>
public sealed record ScheduledTaskEntry(
    string TargetId,
    string Name,
    string Path,
    string? Command,
    bool IsEnabled,
    bool CanToggle,
    bool NeedsAdmin);

/// <summary>로그온 시 시작되는 예약 작업 조회·변경·실행 취소 통로(F-07). 테스트에서는 가짜로 바꾼다.</summary>
public interface IScheduledTasksService
{
    Task<IReadOnlyList<ScheduledTaskEntry>> LoadAsync(CancellationToken ct);

    Task<StartupChangeResult> DisableAsync(ScheduledTaskEntry entry, CancellationToken ct);

    Task<bool> UndoAsync(StartupUndoHandle handle, CancellationToken ct);
}

/// <summary>모듈이 연결되지 않은 구성에서 쓰는 빈 구현.</summary>
public sealed class EmptyScheduledTasksService : IScheduledTasksService
{
    public Task<IReadOnlyList<ScheduledTaskEntry>> LoadAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ScheduledTaskEntry>>([]);

    public Task<StartupChangeResult> DisableAsync(ScheduledTaskEntry entry, CancellationToken ct) =>
        Task.FromResult(new StartupChangeResult(false, null, "E_UNSUPPORTED"));

    public Task<bool> UndoAsync(StartupUndoHandle handle, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>오케스트레이터로 F-07 모듈을 스캔·적용한다. 실행 취소는 세션 롤백(<paramref name="rollback"/>)에 맡긴다.</summary>
public sealed class OrchestratorScheduledTasksService(
    IModuleOrchestrator orchestrator,
    Func<StartupUndoHandle, CancellationToken, Task<bool>> rollback) : IScheduledTasksService
{
    public const string ModuleId = "F-07";

    private ModuleScanOutcome? _lastScan;

    public async Task<IReadOnlyList<ScheduledTaskEntry>> LoadAsync(CancellationToken ct)
    {
        var outcomes = await orchestrator.ScanAsync(null, ct).ConfigureAwait(false);
        _lastScan = outcomes.FirstOrDefault(o => o.Descriptor.Id == ModuleId);
        return _lastScan?.Scan is null ? [] : [.. _lastScan.Scan.Items.Select(ToEntry)];
    }

    public async Task<StartupChangeResult> DisableAsync(ScheduledTaskEntry entry, CancellationToken ct)
    {
        if (_lastScan?.Scan is null)
            return new StartupChangeResult(false, null, "E_NO_SCAN");

        var selection = new Selection([entry.TargetId], new Dictionary<string, string>(), SelectionSource.Manual);
        var plan = await orchestrator.PreviewAsync([_lastScan], new Dictionary<string, Selection> { [ModuleId] = selection }, null, ct).ConfigureAwait(false);
        if (plan.ChangeCount == 0)
            return new StartupChangeResult(false, null, "E_EXCLUDED");

        var report = await orchestrator.ApplyAsync(plan, Nimbus.Core.History.SessionTrigger.Manual, null, ct).ConfigureAwait(false);
        if (entry.NeedsAdmin)
        {
            var machine = report.Machine;
            bool ok = machine.Status == MachineApplyStatus.Completed && machine.Ok && machine.SessionId is not null;
            return ok
                ? new StartupChangeResult(true, new StartupUndoHandle(entry.TargetId, machine.SessionId!, true), null)
                : new StartupChangeResult(false, null, machine.ErrorCode ?? machine.Status.ToString());
        }

        var session = report.UserSessions.FirstOrDefault();
        return session is not null && report.UserFailed == 0 && report.UserSucceeded > 0
            ? new StartupChangeResult(true, new StartupUndoHandle(entry.TargetId, session.SessionId, false), null)
            : new StartupChangeResult(false, null, "E_APPLY_FAILED");
    }

    public Task<bool> UndoAsync(StartupUndoHandle handle, CancellationToken ct) => rollback(handle, ct);

    private static ScheduledTaskEntry ToEntry(ScanItem item)
    {
        string? Get(string key) => item.Details is not null && item.Details.TryGetValue(key, out var v) ? v : null;

        var disabled = item.Badges.Contains("disabled");
        return new ScheduledTaskEntry(
            item.TargetId,
            item.DisplayNameLiteral ?? item.TargetId,
            Get(ScheduledTasksModule.DetailPath) ?? item.TargetId,
            Get(ScheduledTasksModule.DetailCommand),
            !disabled,
            CanToggle: !disabled,
            NeedsAdmin: item.Scope == Nimbus.Engine.Abstractions.ChangeScope.Machine);
    }
}

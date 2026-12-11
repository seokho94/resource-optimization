using Nimbus.Engine.Model;
using Nimbus.Modules.Startup;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.Services;

/// <summary>시작 영향 등급. 정렬은 이 순서(큰 값이 영향 큼)를 쓴다.</summary>
public enum StartupImpactLevel
{
    NotMeasured = 0,
    Low = 1,
    Medium = 2,
    High = 3,
}

/// <summary>S-08 목록 한 줄. <see cref="CanToggle"/>이 false이면 이 앱에서 상태를 바꿀 수 없다(이미 꺼진 항목, 표시 전용 항목).</summary>
public sealed record StartupEntry(
    string TargetId,
    string Name,
    string? Publisher,
    string? Path,
    string Location,
    StartupImpactLevel Impact,
    bool IsEnabled,
    bool CanToggle,
    bool NeedsAdmin);

/// <summary>비활성화 한 번의 실행 취소에 필요한 정보(이력 세션).</summary>
public sealed record StartupUndoHandle(string TargetId, string SessionId, bool IsMachine);

public sealed record StartupChangeResult(bool Succeeded, StartupUndoHandle? Undo, string? ErrorCode);

/// <summary>시작 프로그램 목록 조회·변경·실행 취소 통로(F-06). 테스트에서는 가짜로 바꾼다.</summary>
public interface IStartupAppsService
{
    Task<IReadOnlyList<StartupEntry>> LoadAsync(CancellationToken ct);

    Task<StartupChangeResult> DisableAsync(StartupEntry entry, CancellationToken ct);

    Task<bool> UndoAsync(StartupUndoHandle handle, CancellationToken ct);
}

/// <summary>모듈이 연결되지 않은 구성에서 쓰는 빈 구현.</summary>
public sealed class EmptyStartupAppsService : IStartupAppsService
{
    public Task<IReadOnlyList<StartupEntry>> LoadAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<StartupEntry>>([]);

    public Task<StartupChangeResult> DisableAsync(StartupEntry entry, CancellationToken ct) =>
        Task.FromResult(new StartupChangeResult(false, null, "E_UNSUPPORTED"));

    public Task<bool> UndoAsync(StartupUndoHandle handle, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>
/// 오케스트레이터로 F-06 모듈을 스캔·적용한다. 실행 취소는 세션 롤백(<paramref name="rollback"/>)에 맡긴다.
/// </summary>
public sealed class OrchestratorStartupAppsService(
    IModuleOrchestrator orchestrator,
    Func<StartupUndoHandle, CancellationToken, Task<bool>> rollback) : IStartupAppsService
{
    public const string ModuleId = "F-06";

    private ModuleScanOutcome? _lastScan;

    public async Task<IReadOnlyList<StartupEntry>> LoadAsync(CancellationToken ct)
    {
        var outcomes = await orchestrator.ScanAsync(null, ct).ConfigureAwait(false);
        _lastScan = outcomes.FirstOrDefault(o => o.Descriptor.Id == ModuleId);
        if (_lastScan?.Scan is null)
            return [];

        return [.. _lastScan.Scan.Items.Select(ToEntry)];
    }

    public async Task<StartupChangeResult> DisableAsync(StartupEntry entry, CancellationToken ct)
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

    private static StartupEntry ToEntry(ScanItem item)
    {
        var details = item.Details;
        string? Get(string key) => details is not null && details.TryGetValue(key, out var v) ? v : null;

        var disabled = item.Badges.Contains("disabled");
        var settingsOnly = item.Badges.Contains("settingsOnly");
        var impact = Get(StartupDetails.Impact) switch
        {
            StartupDetails.High => StartupImpactLevel.High,
            StartupDetails.Medium => StartupImpactLevel.Medium,
            StartupDetails.Low => StartupImpactLevel.Low,
            _ => StartupImpactLevel.NotMeasured,
        };
        return new StartupEntry(
            item.TargetId,
            item.DisplayNameLiteral ?? item.TargetId,
            Get(StartupDetails.Publisher),
            Get(StartupDetails.Path),
            Get(StartupDetails.Source) ?? string.Empty,
            impact,
            !disabled,
            CanToggle: !disabled && !settingsOnly,
            NeedsAdmin: item.Scope == Nimbus.Engine.Abstractions.ChangeScope.Machine);
    }
}

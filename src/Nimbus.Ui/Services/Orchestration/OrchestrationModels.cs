using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Ui.Services.Orchestration;

public enum OrchestrationStage { Scan, Plan, Apply }

/// <summary>진행률 알림. <see cref="Completed"/>/<see cref="Total"/>은 단계 안의 모듈 수 기준이다.</summary>
public sealed record OrchestrationProgress(OrchestrationStage Stage, string? ModuleId, int Completed, int Total, string? Message = null);

/// <summary>
/// 모듈 하나의 스캔 결과. 스캔이 실패하거나 시간 초과면 <see cref="Scan"/>이 null이고 <see cref="ErrorCode"/>가 채워진다(C11: 모듈 오류는 격리).
/// <see cref="Paused"/>는 로컬 안전 스위치(safety.json)로 꺼진 모듈이다(스캔하지 않음, 목록에 '일시 중지됨' 표시).
/// </summary>
public sealed record ModuleScanOutcome(ModuleDescriptor Descriptor, ScanResult? Scan, string? ErrorCode, bool Paused = false);

/// <summary>미리보기 결과. 적용은 이 계획대로만 실행한다.</summary>
public sealed record ModulePlan(ModuleDescriptor Descriptor, ScanResult Scan, ChangeSet ChangeSet)
{
    public IReadOnlyList<PlannedChange> UserChanges { get; } = [.. ChangeSet.Changes.Where(c => c.Scope == ChangeScope.User)];
    public IReadOnlyList<PlannedChange> MachineChanges { get; } = [.. ChangeSet.Changes.Where(c => c.Scope == ChangeScope.Machine)];
}

public sealed record ApplyPlan(IReadOnlyList<ModulePlan> Modules)
{
    public int ChangeCount => Modules.Sum(m => m.ChangeSet.Changes.Count);
}

public enum MachineApplyStatus
{
    /// <summary>시스템 범위 항목이 없어 보내지 않았다.</summary>
    NotNeeded,
    Completed,
    /// <summary>사용자가 UAC를 취소했다.</summary>
    ElevationDeclined,
    /// <summary>작업자를 시작하거나 연결하지 못했다.</summary>
    Unavailable,
    /// <summary>취소 요청으로 보내지 않았다.</summary>
    Cancelled,
}

/// <param name="Ok">작업자가 모든 항목을 성공으로 응답했다. 항목별 상세와 이력은 작업자의 시스템 범위 이력에 남는다.</param>
public sealed record MachineApplyReport(MachineApplyStatus Status, string? SessionId, int ItemCount, bool Ok, string? ErrorCode);

public sealed record ApplyReport(
    IReadOnlyList<SessionRecord> UserSessions,
    MachineApplyReport Machine,
    bool Cancelled)
{
    public int UserSucceeded => UserSessions.Sum(s => s.Result?.Succeeded ?? 0);
    public int UserFailed => UserSessions.Sum(s => (s.Result?.Failed ?? 0) + (s.Result?.NeedsAttention ?? 0));
    public int UserSkipped => UserSessions.Sum(s => s.Result?.Skipped ?? 0);
}

/// <summary>UI 흐름(S-03~S-06)이 쓰는 오케스트레이터 통로. 테스트는 가짜 모듈을 올린 실제 구현을 쓴다.</summary>
public interface IModuleOrchestrator
{
    Task<IReadOnlyList<ModuleScanOutcome>> ScanAsync(IProgress<OrchestrationProgress>? progress, CancellationToken ct);

    Task<ApplyPlan> PreviewAsync(
        IReadOnlyList<ModuleScanOutcome> scans, IReadOnlyDictionary<string, Selection> selections,
        IProgress<OrchestrationProgress>? progress, CancellationToken ct);

    Task<ApplyReport> ApplyAsync(ApplyPlan plan, SessionTrigger trigger, IProgress<OrchestrationProgress>? progress, CancellationToken ct);
}

/// <summary>모듈이 아직 연결되지 않은 구성(초기·테스트)에서 쓰는 빈 구현. 스캔 결과가 없다.</summary>
public sealed class EmptyModuleOrchestrator : IModuleOrchestrator
{
    public Task<IReadOnlyList<ModuleScanOutcome>> ScanAsync(IProgress<OrchestrationProgress>? progress, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ModuleScanOutcome>>([]);

    public Task<ApplyPlan> PreviewAsync(
        IReadOnlyList<ModuleScanOutcome> scans, IReadOnlyDictionary<string, Selection> selections,
        IProgress<OrchestrationProgress>? progress, CancellationToken ct) =>
        Task.FromResult(new ApplyPlan([]));

    public Task<ApplyReport> ApplyAsync(ApplyPlan plan, SessionTrigger trigger, IProgress<OrchestrationProgress>? progress, CancellationToken ct) =>
        Task.FromResult(new ApplyReport([], new MachineApplyReport(MachineApplyStatus.NotNeeded, null, 0, true, null), false));
}

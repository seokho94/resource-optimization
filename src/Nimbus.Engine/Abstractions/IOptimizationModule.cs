// 설계 근거: docs/design/modules.md 1.2절(IOptimizationModule), 1.4절(모듈 구현 규칙 M-1~M-8).
// 단계: Scan → Plan(Preview) → Capture → Apply → Verify → Rollback. ReadStateAsync는 읽기 전용 보조 단계다(0.3절).
using Nimbus.Engine.Model;

namespace Nimbus.Engine.Abstractions;

public interface IOptimizationModule
{
    ModuleDescriptor Descriptor { get; }

    string Id => Descriptor.Id;
    ModuleCategory Category => Descriptor.Category;
    ElevationRequirement RequiresElevation => Descriptor.Elevation;
    Nimbus.Core.History.RiskLevel RiskLevel => Descriptor.MaxRisk;

    /// <summary>Scan. 읽기 전용. ScanContext에는 쓰기 객체가 없다(P-4, C1).</summary>
    Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct);

    /// <summary>Plan. 순수 함수. PreviewContext에는 OS 접근 객체가 없다. 정책 평가·위험도·planHash 계산만 한다.</summary>
    ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct);

    /// <summary>대상 하나의 현재 상태를 읽는다(읽기 전용). 롤백 충돌 확인·외부 변경 감지·중단 세션 판정용.</summary>
    Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct);

    /// <summary>Capture. 변경 전 값을 캡처한다. 상태를 바꾸지 않는다. 저널 flush 후에만 Apply가 호출된다(C5).</summary>
    Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct);

    /// <summary>Apply. 멱등(M-3). 예상 가능한 실패는 예외가 아니라 ApplyOutcome으로 반환한다(M-4).</summary>
    Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct);

    /// <summary>Verify. 값을 다시 읽어 기대값과 비교한다. 삭제형은 처리 건수로 확인한다.</summary>
    Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct);

    /// <summary>Rollback. request.Before만 기준으로 삼는다(M-8). RollbackKind.None 모듈은 NotRollbackable을 즉시 반환한다.</summary>
    Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct);
}

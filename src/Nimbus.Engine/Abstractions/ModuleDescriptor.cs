// 설계 근거: docs/design/modules.md 1.1절(모듈 기술자와 열거형).
// 위험도·롤백 종류·항목 상태는 Nimbus.Core.History의 같은 이름 열거형을 그대로 쓴다.
using Nimbus.Core.History;

namespace Nimbus.Engine.Abstractions;

public enum ModuleCategory { Cleanup, Startup, Services, Privacy, AppUpdate, Storage, Health, Performance }

/// <summary>feature-spec '불필요/일부/필요'.</summary>
public enum ElevationRequirement { None, Partial, Required }

/// <summary>항목 단위 범위. Machine이면 Nimbus.Elevated에서 실행한다.</summary>
public enum ChangeScope { User, Machine }

[Flags]
public enum ScopeSupport { User = 1, Machine = 2, Both = User | Machine }

[Flags]
public enum HostKind { Ui = 1, Elevated = 2, Scheduled = 4, Service = 8 }

/// <summary>모듈의 정적 선언. 기능 ID·위험도·필요 권한·범위·호스트 제약을 담는다.</summary>
/// <param name="Id">"F-06" — 이력·IPC·정의 파일에서 쓰는 안정 ID.</param>
/// <param name="Key">"startup.approved" — 로그·리소스 키 접두어.</param>
/// <param name="MaxRisk">모듈이 만들 수 있는 항목 중 최고 위험도.</param>
/// <param name="Rollback">대표 롤백 종류(항목별 값은 ScanItem.Rollback).</param>
/// <param name="Schedulable">F-19 예약 실행 허용 여부. true이면 MaxRisk는 Low여야 한다.</param>
/// <param name="LockedOnManagedPc">C8: 관리되는 PC에서 변경 항목 잠금.</param>
/// <param name="ScanTimeout">스캔 제한 시간(기본 60초).</param>
/// <param name="ExecutionOrder">F-01 적용 순서: 정크 100 → 프라이버시 200 → 시작 프로그램 300 → 기타 400.</param>
public sealed record ModuleDescriptor(
    string Id,
    string Key,
    ModuleCategory Category,
    ScopeSupport Scopes,
    ElevationRequirement Elevation,
    RiskLevel MaxRisk,
    RollbackKind Rollback,
    HostKind AllowedHosts,
    bool Schedulable,
    bool LockedOnManagedPc,
    TimeSpan ScanTimeout,
    int ExecutionOrder)
{
    public static readonly TimeSpan DefaultScanTimeout = TimeSpan.FromSeconds(60);

    /// <summary>기술자 불변식 위반 사유. 문제가 없으면 null. (소스 생성기 검사의 런타임 대응)</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Id)) return "Id가 비어 있다.";
        if (string.IsNullOrWhiteSpace(Key)) return "Key가 비어 있다.";
        if (AllowedHosts == 0) return "AllowedHosts가 비어 있다.";
        if (Scopes == 0) return "Scopes가 비어 있다.";
        if (ScanTimeout <= TimeSpan.Zero) return "ScanTimeout은 양수여야 한다.";
        if (Schedulable && MaxRisk != RiskLevel.Low) return "Schedulable 모듈의 MaxRisk는 Low여야 한다(F-19).";
        return null;
    }

    public bool IsAllowedOn(HostKind host) => (AllowedHosts & host) != 0;
}

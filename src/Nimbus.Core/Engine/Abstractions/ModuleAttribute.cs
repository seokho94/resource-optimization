// 설계 근거: docs/design/architecture.md AD-2(정적 모듈 등록), docs/design/modules.md 1.1절.
// Nimbus.Engine.Generators 소스 생성기가 이 특성을 읽어 ModuleDescriptor 생성 코드와 모듈 카탈로그를 만든다.
// 생성기는 이 어셈블리를 참조하지 않고 전체 이름("Nimbus.Engine.Abstractions.ModuleAttribute")과
// 인자 이름으로 읽는다. 기본값을 바꾸면 생성기(ModuleAttributeReader)의 기본값도 같이 바꾼다.
using Nimbus.Core.History;

namespace Nimbus.Engine.Abstractions;

/// <summary>IOptimizationModule 구현 클래스를 컴파일 시점에 모듈 레지스트리에 등록한다. 클래스에는 public 기본 생성자가 있어야 한다.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ModuleAttribute(
    string id,
    string key,
    ModuleCategory category,
    ElevationRequirement elevation,
    RiskLevel maxRisk,
    RollbackKind rollback,
    int executionOrder) : Attribute
{
    public string Id { get; } = id;
    public string Key { get; } = key;
    public ModuleCategory Category { get; } = category;
    public ElevationRequirement Elevation { get; } = elevation;
    public RiskLevel MaxRisk { get; } = maxRisk;
    public RollbackKind Rollback { get; } = rollback;
    public int ExecutionOrder { get; } = executionOrder;

    public ScopeSupport Scopes { get; init; } = ScopeSupport.Both;

    /// <summary>기본값은 UI와 상승 호스트. 예약 실행(Scheduled)은 명시해야 하며 Schedulable이어야 한다.</summary>
    public HostKind AllowedHosts { get; init; } = HostKind.Ui | HostKind.Elevated;

    public bool Schedulable { get; init; }
    public bool LockedOnManagedPc { get; init; }

    /// <summary>특성 인자로는 TimeSpan을 쓸 수 없어 초 단위로 받는다.</summary>
    public int ScanTimeoutSeconds { get; init; } = 60;
}

// 설계 근거: security-and-release.md 6.2·6.3절(킬 스위치·규칙 철회)을 서버 없이 로컬 파일(safety.json)로 옮긴 것(ADR-001).
using Nimbus.Core.History;
using Nimbus.Engine.Model;

namespace Nimbus.Core.Safety;

/// <summary>
/// 꺼진 모듈·철회된 정리 규칙을 알려 주는 안전 스위치. '끄는 방향'만 표현한다(켜기·허용 확대 없음).
/// UI·상승 작업자·예약 정리기가 스캔과 적용 직전에 확인한다.
/// </summary>
public interface ISafetyGate
{
    /// <summary>
    /// 스위치 상태를 믿을 수 있는지. 파일이 없으면(아무것도 끄지 않음) true, 파일이 있는데 읽을 수 없고 이전에 읽은 정상 상태도 없으면 false.
    /// 예약 정리기는 false면 실행하지 않는다.
    /// </summary>
    bool IsReadable { get; }

    bool IsModuleDisabled(string moduleId);

    bool IsRuleRevoked(string ruleId);

    /// <summary>파일을 다시 읽는다. 손상·sequence 역행이면 이전 상태를 유지한다.</summary>
    void Refresh();
}

/// <summary>아무것도 끄지 않는 게이트(구성하지 않았을 때·테스트 기본값).</summary>
public sealed class NullSafetyGate : ISafetyGate
{
    public static readonly NullSafetyGate Instance = new();

    public bool IsReadable => true;

    public bool IsModuleDisabled(string moduleId) => false;

    public bool IsRuleRevoked(string ruleId) => false;

    public void Refresh()
    {
    }
}

public static class SafetyGateExtensions
{
    /// <summary>정리 규칙 항목의 규칙 ID(대상 참조의 ValueName). 파일 집합이 아닌 항목은 null.</summary>
    public static string? RuleIdOf(ScanItem item) => item.Target.Type == TargetType.FileSet ? item.Target.ValueName : null;

    public static bool IsItemRevoked(this ISafetyGate gate, ScanItem item) =>
        RuleIdOf(item) is { } id && gate.IsRuleRevoked(id);

    public static bool IsChangeRevoked(this ISafetyGate gate, PlannedChange change) =>
        change.Target.Type == TargetType.FileSet && change.Target.ValueName is { } id && gate.IsRuleRevoked(id);

    /// <summary>철회된 규칙의 항목을 뺀 스캔 결과. 철회가 없으면 같은 객체를 돌려준다.</summary>
    public static ScanResult WithoutRevoked(this ISafetyGate gate, ScanResult scan)
    {
        if (!scan.Items.Any(gate.IsItemRevoked))
            return scan;
        return scan with { Items = [.. scan.Items.Where(i => !gate.IsItemRevoked(i))] };
    }
}

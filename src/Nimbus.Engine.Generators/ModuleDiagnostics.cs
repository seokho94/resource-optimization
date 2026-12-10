using Microsoft.CodeAnalysis;

namespace Nimbus.Engine.Generators;

internal static class ModuleDiagnostics
{
    private const string Category = "Nimbus.Module";

    public static readonly DiagnosticDescriptor DuplicateId = new(
        "NIMBUS001", "중복 기능 ID",
        "기능 ID '{0}'가 {1}에도 등록되어 있다", Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor NotAModule = new(
        "NIMBUS002", "IOptimizationModule 미구현",
        "[Module] 클래스 '{0}'는 Nimbus.Engine.Abstractions.IOptimizationModule을 구현해야 한다", Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor NoDefaultCtor = new(
        "NIMBUS003", "public 기본 생성자 없음",
        "[Module] 클래스 '{0}'에는 public 기본 생성자가 있어야 한다", Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor SchedulableNotLow = new(
        "NIMBUS004", "예약 실행 모듈의 위험도",
        "Schedulable 모듈 '{0}'의 MaxRisk는 Low여야 한다(F-19)", Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor NotConcrete = new(
        "NIMBUS005", "등록할 수 없는 클래스 형태",
        "[Module] 클래스 '{0}'는 추상·제네릭·중첩 클래스일 수 없다", Category, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor InvalidArguments = new(
        "NIMBUS006", "잘못된 [Module] 인자",
        "[Module] 클래스 '{0}': {1}", Category, DiagnosticSeverity.Error, true);
}

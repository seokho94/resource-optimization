namespace Nimbus.Core.Platform;

/// <summary>SystemParametersInfo로 읽고 쓰는 시각 효과 항목. 글꼴 다듬기는 의도적으로 없다(modules.md 3.8절).</summary>
public enum SystemParameterKind
{
    ClientAreaAnimation,
    Animation,
    DropShadow,
    DragFullWindows,
    UiEffects,
}

/// <summary>시각 효과 시스템 매개변수. 쓰기는 즉시 반영되며 설정 파일에도 저장된다(UPDATEINIFILE | SENDCHANGE).</summary>
public interface ISystemParameters
{
    bool Get(SystemParameterKind kind);

    void Set(SystemParameterKind kind, bool enabled);

    /// <summary>원격 데스크톱 세션이면 true(SM_REMOTESESSION).</summary>
    bool IsRemoteSession();
}

/// <summary>구현을 연결하지 않은 호스트용. 호출하면 예외를 던진다.</summary>
public sealed class UnsupportedSystemParameters : ISystemParameters
{
    public static readonly UnsupportedSystemParameters Instance = new();

    public bool Get(SystemParameterKind kind) => throw new NotSupportedException("시스템 매개변수 접근이 연결되지 않았습니다.");

    public void Set(SystemParameterKind kind, bool enabled) => throw new NotSupportedException("시스템 매개변수 접근이 연결되지 않았습니다.");

    public bool IsRemoteSession() => throw new NotSupportedException("시스템 매개변수 접근이 연결되지 않았습니다.");
}

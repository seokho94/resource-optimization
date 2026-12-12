namespace Nimbus.Core.Platform;

/// <summary>
/// 전원 구성표·오버레이 접근(modules.md 3.8절 F-24). 구성표 생성·복제·PowerWrite*ValueIndex 계열은 일부러 이 인터페이스에 없다.
/// 오버레이 API(powrprof)는 비공개라 실패할 수 있어 실패를 값으로 돌려준다.
/// </summary>
public interface IPowerSettings
{
    /// <summary>Modern Standby(CallNtPowerInformation SystemPowerCapabilities.AoAc) 기기면 true.</summary>
    bool IsModernStandby();

    Guid GetActiveScheme();

    void SetActiveScheme(Guid scheme);

    /// <summary>PowerEnumerate(ACCESS_SCHEME)로 나열한 구성표 GUID.</summary>
    IReadOnlyList<Guid> EnumerateSchemes();

    /// <summary>현재 오버레이. API를 쓸 수 없으면 null. 기본(권장) 오버레이는 <see cref="Guid.Empty"/>.</summary>
    Guid? GetOverlay();

    /// <summary>오버레이 전환. API가 없거나 실패하면 false.</summary>
    bool TrySetOverlay(Guid overlay);
}

/// <summary>구현을 연결하지 않은 호스트용. 호출하면 예외를 던진다.</summary>
public sealed class UnsupportedPowerSettings : IPowerSettings
{
    public static readonly UnsupportedPowerSettings Instance = new();

    private static NotSupportedException Unsupported() => new("전원 설정 접근이 연결되지 않았습니다.");

    public bool IsModernStandby() => throw Unsupported();

    public Guid GetActiveScheme() => throw Unsupported();

    public void SetActiveScheme(Guid scheme) => throw Unsupported();

    public IReadOnlyList<Guid> EnumerateSchemes() => throw Unsupported();

    public Guid? GetOverlay() => throw Unsupported();

    public bool TrySetOverlay(Guid overlay) => throw Unsupported();
}

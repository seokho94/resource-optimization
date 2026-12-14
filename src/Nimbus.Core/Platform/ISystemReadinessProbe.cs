namespace Nimbus.Core.Platform;

public enum FirmwareKind { Unknown, Bios, Uefi }

/// <summary>TPM 조회 결과. <paramref name="Present"/>가 false면 TPM이 없다고 확정된 것이다(조회 실패와 다르다).</summary>
/// <param name="Version">TPM 사양 주 버전(1 = 1.2, 2 = 2.0). 없으면 0.</param>
public sealed record TpmInfo(bool Present, int Version)
{
    public bool IsVersion20 => Present && Version == 2;
}

/// <summary>Windows 보안 센터(WSC)에 등록된 백신 제품.</summary>
public sealed record AntivirusProduct(string Name, bool IsMicrosoftDefender, bool RealTimeProtectionOn);

/// <summary>
/// Windows 11 요건·위험 설정 점검에 필요한 시스템 조회(modules.md 3.7절 F-17). 모두 읽기 전용이며 관리자 권한이 필요 없다.
/// 조회에 실패하면 예외 대신 null(또는 <see cref="FirmwareKind.Unknown"/>)을 돌려주어 '확인 불가'로 표시하게 한다.
/// </summary>
public interface ISystemReadinessProbe
{
    /// <summary><c>Tbsi_GetDeviceInfo</c>. 조회에 실패하면 null, TPM이 없으면 <c>Present = false</c>.</summary>
    TpmInfo? QueryTpm();

    /// <summary><c>GetFirmwareType</c>.</summary>
    FirmwareKind GetFirmwareType();

    /// <summary><c>GetPhysicallyInstalledSystemMemory</c>(바이트). 실패하면 null.</summary>
    long? GetInstalledMemoryBytes();

    /// <summary>시스템 볼륨 전체 크기(바이트). 실패하면 null.</summary>
    long? GetSystemVolumeBytes();

    /// <summary><c>IWSCProductList</c>(백신). WSC를 쓸 수 없으면 null.</summary>
    IReadOnlyList<AntivirusProduct>? QueryAntivirusProducts();
}

/// <summary>구현을 연결하지 않은 호스트용. 호출하면 예외를 던진다.</summary>
public sealed class UnsupportedReadinessProbe : ISystemReadinessProbe
{
    public static readonly UnsupportedReadinessProbe Instance = new();

    private static NotSupportedException Unsupported() => new("시스템 요건 조회가 연결되지 않았습니다.");

    public TpmInfo? QueryTpm() => throw Unsupported();

    public FirmwareKind GetFirmwareType() => throw Unsupported();

    public long? GetInstalledMemoryBytes() => throw Unsupported();

    public long? GetSystemVolumeBytes() => throw Unsupported();

    public IReadOnlyList<AntivirusProduct>? QueryAntivirusProducts() => throw Unsupported();
}

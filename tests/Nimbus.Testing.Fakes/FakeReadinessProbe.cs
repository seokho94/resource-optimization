using Nimbus.Core.Platform;

namespace Nimbus.Testing.Fakes;

/// <summary>Windows 11 요건·백신 조회 페이크(F-17). 기본값은 요건을 모두 충족하는 PC다.</summary>
public sealed class FakeReadinessProbe : ISystemReadinessProbe
{
    /// <summary>null이면 TPM 조회 실패.</summary>
    public TpmInfo? Tpm { get; set; } = new(true, 2);

    public FirmwareKind Firmware { get; set; } = FirmwareKind.Uefi;
    public long? MemoryBytes { get; set; } = 8L * 1024 * 1024 * 1024;
    public long? SystemVolumeBytes { get; set; } = 256_000_000_000L;

    /// <summary>null이면 WSC를 읽을 수 없다. 기본은 Defender만 등록된 PC.</summary>
    public List<AntivirusProduct>? Antivirus { get; set; } = [new AntivirusProduct("Windows Defender", true, true)];

    public List<string> CallLog { get; } = [];

    public TpmInfo? QueryTpm()
    {
        CallLog.Add(nameof(QueryTpm));
        return Tpm;
    }

    public FirmwareKind GetFirmwareType() => Firmware;

    public long? GetInstalledMemoryBytes() => MemoryBytes;

    public long? GetSystemVolumeBytes() => SystemVolumeBytes;

    public IReadOnlyList<AntivirusProduct>? QueryAntivirusProducts() => Antivirus;
}

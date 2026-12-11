namespace Nimbus.Core.Licensing;

/// <summary>라이선스 확인 추상화(architecture 9장 B-7). 외부 배포 시 이 인터페이스의 구현만 교체한다.</summary>
public interface ILicenseProvider
{
    Task<LicenseStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>기능 키(예: "F-12")를 현재 라이선스에서 쓸 수 있는지 돌려준다.</summary>
    Task<bool> IsFeatureAllowedAsync(string featureKey, CancellationToken cancellationToken = default);
}

namespace Nimbus.Core.Licensing;

/// <summary>개인용 로컬 구현: 항상 Pro(만료 없음)이며 모든 기능을 허용한다. 네트워크·장치 식별자를 쓰지 않는다.</summary>
public sealed class LocalLicenseProvider : ILicenseProvider
{
    private static readonly LicenseStatus Status = new(LicenseEdition.Pro, LicenseSource.Local, null);

    public Task<LicenseStatus> GetStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(Status);

    public Task<bool> IsFeatureAllowedAsync(string featureKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(featureKey);
        return Task.FromResult(true);
    }
}

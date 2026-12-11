using Nimbus.Modules.AppUpdate;

namespace Nimbus.Ui.Services;

/// <summary>WinGet COM 조회가 아직 연결되지 않은 구성에서 쓰는 카탈로그. 항상 '쓸 수 없음'이라 안내 상태가 보인다.</summary>
public sealed class UnavailableWinGetCatalog : IWinGetCatalog
{
    public bool IsAvailable => false;

    public IReadOnlyList<InstalledPackage> GetUpgradablePackages() => [];
}

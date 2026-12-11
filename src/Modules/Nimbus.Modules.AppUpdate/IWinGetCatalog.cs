// 설계 근거: docs/design/modules.md 3.5절(F-12). 앱은 업데이트를 실행하지 않고 대상과 방법만 보여 준다.
// 이 인터페이스는 읽기 전용 조회만 노출한다. 설치·업그레이드 API는 의도적으로 두지 않는다.
namespace Nimbus.Modules.AppUpdate;

/// <summary>설치된 패키지 중 업데이트가 있는 항목 하나(WinGet COM의 CatalogPackage에서 읽은 값).</summary>
public sealed record InstalledPackage(
    string Name,
    string Id,
    string InstalledVersion,
    string AvailableVersion,
    string Source);

/// <summary>WinGet 패키지 조회. 실제 구현은 UI 프로세스에서 Microsoft.Management.Deployment를 읽기 전용으로 호출한다.</summary>
public interface IWinGetCatalog
{
    /// <summary>COM 서버(앱 설치 관리자)를 쓸 수 있는지.</summary>
    bool IsAvailable { get; }

    /// <summary>IsUpdateAvailable인 설치 패키지만 돌려준다.</summary>
    IReadOnlyList<InstalledPackage> GetUpgradablePackages();
}

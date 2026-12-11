namespace Nimbus.Modules.AppUpdate;

public enum AppUpdateStatus { Available, UpToDate, Unavailable }

/// <summary>업데이트 대상 하나와 사용자가 직접 실행할 방법.</summary>
public sealed record AppUpdateItem(
    string Name,
    string Id,
    string InstalledVersion,
    string AvailableVersion,
    string Source,
    string UpgradeCommand,
    bool OpenStore);

public sealed record AppUpdateReport(
    AppUpdateStatus Status,
    IReadOnlyList<AppUpdateItem> Items,
    string? UpgradeAllCommand,
    string? FallbackGuide);

/// <summary>업데이트 대상을 찾아 명령·안내를 만든다. 아무것도 설치하거나 실행하지 않는다.</summary>
public sealed class AppUpdateGuide(IWinGetCatalog catalog)
{
    public const string UpgradeAll = "winget upgrade --all";
    public const string StoreUri = "ms-windows-store://downloadsandupdates";
    public const string AppInstallerUri = "ms-windows-store://pdp/?productid=9NBLGGH4NNS1";
    public const string FallbackText =
        "앱 설치 관리자(WinGet)를 쓸 수 없습니다. Microsoft Store에서 '앱 설치 관리자'를 설치하거나 업데이트한 뒤 다시 확인하세요.";

    public static string UpgradeCommandFor(string id) => $"winget upgrade --id {id} -e";

    public AppUpdateReport Check()
    {
        IReadOnlyList<InstalledPackage> packages;
        try
        {
            if (!catalog.IsAvailable)
            {
                return Unavailable();
            }

            packages = catalog.GetUpgradablePackages();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // COM 활성화 실패·서버 끊김(RPC_E_DISCONNECTED 등)은 안내 상태로 대체한다.
            return Unavailable();
        }

        var items = packages
            .Select(p => new AppUpdateItem(
                p.Name, p.Id, p.InstalledVersion, p.AvailableVersion, p.Source,
                UpgradeCommandFor(p.Id),
                string.Equals(p.Source, "msstore", StringComparison.OrdinalIgnoreCase)))
            .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        return items.Length == 0
            ? new AppUpdateReport(AppUpdateStatus.UpToDate, items, null, null)
            : new AppUpdateReport(AppUpdateStatus.Available, items, UpgradeAll, null);
    }

    private static AppUpdateReport Unavailable() =>
        new(AppUpdateStatus.Unavailable, [], null, FallbackText);
}

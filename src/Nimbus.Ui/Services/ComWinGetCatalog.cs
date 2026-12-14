using System.Runtime.InteropServices;
using Microsoft.Management.Deployment;
using Nimbus.Modules.AppUpdate;
using WinRT;

namespace Nimbus.Ui.Services;

/// <summary>
/// WinGet COM(Microsoft.Management.Deployment, 앱 설치 관리자의 out-of-proc 서버)로 설치된 패키지와 업데이트 버전을 읽는다.
/// 읽기 전용: 조회 API만 호출하고 설치·업그레이드 API는 쓰지 않는다. 활성화 방식은 docs/guides/app-update.md 참고.
/// </summary>
public sealed partial class ComWinGetCatalog : IWinGetCatalog
{
    // 릴리스(프로덕션) CLSID/IID — winget-cli ComClsids.h, 투영 어셈블리의 GuidAttribute.
    private static readonly Guid ClsidPackageManager = new("C53A4F16-787E-42A4-B304-29EFFB4BF597");
    private static readonly Guid ClsidFindPackagesOptions = new("572DED96-9C60-4526-8F92-EE7D91D38C1A");
    private static readonly Guid ClsidCreateCompositeOptions = new("526534B8-7E46-47C8-8416-B1685C327D37");
    private static readonly Guid IidPackageManager = new("B375E3B9-F2E0-5C93-87A7-B67497F7E593");
    private static readonly Guid IidFindPackagesOptions = new("A5270EDD-7DA7-57A3-BACE-F2593553561F");
    private static readonly Guid IidCreateCompositeOptions = new("21ABAA76-089D-51C5-A745-C85EEFE70116");
    private const uint ClsctxLocalServer = 0x4;

    private readonly PackageManager _manager;

    private ComWinGetCatalog(PackageManager manager) => _manager = manager;

    public bool IsAvailable => true;

    /// <summary>COM 서버를 활성화한다. 앱 설치 관리자가 없거나 활성화에 실패하면 null.</summary>
    public static ComWinGetCatalog? TryCreate()
    {
        try
        {
            return new ComWinGetCatalog(Activate<PackageManager>(ClsidPackageManager, IidPackageManager));
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    public IReadOnlyList<InstalledPackage> GetUpgradablePackages()
    {
        var options = Activate<CreateCompositePackageCatalogOptions>(ClsidCreateCompositeOptions, IidCreateCompositeOptions);
        options.Catalogs.Add(_manager.GetPredefinedPackageCatalog(PredefinedPackageCatalog.OpenWindowsCatalog));
        options.Catalogs.Add(_manager.GetPredefinedPackageCatalog(PredefinedPackageCatalog.MicrosoftStore));
        // 설치된 패키지 기준으로, 원격 카탈로그에서 새 버전만 대조한다.
        options.CompositeSearchBehavior = CompositeSearchBehavior.LocalCatalogs;

        var connect = _manager.CreateCompositePackageCatalog(options).ConnectAsync().AsTask().GetAwaiter().GetResult();
        if (connect.Status != ConnectResultStatus.Ok)
        {
            throw new COMException($"카탈로그 연결 실패: {connect.Status}");
        }

        var find = Activate<FindPackagesOptions>(ClsidFindPackagesOptions, IidFindPackagesOptions);
        var found = connect.PackageCatalog.FindPackagesAsync(find).AsTask().GetAwaiter().GetResult();
        if (found.Status != FindPackagesResultStatus.Ok)
        {
            throw new COMException($"패키지 조회 실패: {found.Status}");
        }

        var list = new List<InstalledPackage>();
        foreach (var match in found.Matches)
        {
            CatalogPackage package = match.CatalogPackage;
            if (!package.IsUpdateAvailable || package.InstalledVersion is null || package.DefaultInstallVersion is null)
            {
                continue;
            }

            list.Add(new InstalledPackage(
                package.Name,
                package.Id,
                package.InstalledVersion.Version,
                package.DefaultInstallVersion.Version,
                package.DefaultInstallVersion.PackageCatalog.Info.Name));
        }

        return list;
    }

    private static T Activate<T>(Guid clsid, Guid iid)
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(in clsid, 0, ClsctxLocalServer, in iid, out nint abi));
        return MarshalInterface<T>.FromAbi(abi);
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid rclsid, nint pUnkOuter, uint dwClsContext, in Guid riid, out nint ppv);
}

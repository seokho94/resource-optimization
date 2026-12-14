using System.IO;
using System.Text.Json;
using Nimbus.Modules.AppUpdate;

namespace Nimbus.Ui.Services;

/// <summary>COM 구현을 먼저 시도하고, 만들 수 없으면 대체 안내(UnavailableWinGetCatalog)로 돌아간다.</summary>
public static class WinGetCatalogFactory
{
    public static IWinGetCatalog Create(Func<IWinGetCatalog?> comFactory, string cachePath)
    {
        IWinGetCatalog? com;
        try
        {
            com = comFactory();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            com = null;
        }

        return com is null ? new UnavailableWinGetCatalog() : new CachingWinGetCatalog(com, cachePath);
    }

    /// <summary>%LocalAppData%\Nimbus\cache\winget.json</summary>
    public static string DefaultCachePath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nimbus", "cache", "winget.json");
}

/// <summary>cache\winget.json 내용(modules.md 3.5.2).</summary>
public sealed record WinGetCacheFile(DateTimeOffset CheckedAt, IReadOnlyList<InstalledPackage> Packages);

/// <summary>조회 결과를 cache\winget.json에 저장하는 데코레이터. 홈 updates 타일은 이 파일을 읽는다.</summary>
public sealed class CachingWinGetCatalog(IWinGetCatalog inner, string cachePath, TimeProvider? time = null) : IWinGetCatalog
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public bool IsAvailable => inner.IsAvailable;

    public IReadOnlyList<InstalledPackage> GetUpgradablePackages()
    {
        var packages = inner.GetUpgradablePackages();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            File.WriteAllText(cachePath, JsonSerializer.Serialize(new WinGetCacheFile((time ?? TimeProvider.System).GetUtcNow(), packages), Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 캐시는 표시용이다. 저장 실패가 조회 결과를 막지 않는다.
        }

        return packages;
    }

    /// <summary>캐시를 읽는다. 없거나 깨졌으면 null('확인 안 됨').</summary>
    public static WinGetCacheFile? TryRead(string cachePath)
    {
        try
        {
            return JsonSerializer.Deserialize<WinGetCacheFile>(File.ReadAllText(cachePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}

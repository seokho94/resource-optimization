using System.IO;
using System.Runtime.InteropServices;
using Nimbus.Modules.AppUpdate;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>F-12 WinGet COM 카탈로그: COM 우선 시도 후 대체, 대체 안내 화면, cache\winget.json 저장.</summary>
public sealed class WinGetCatalogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-wg-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private sealed class FakeCatalog(params InstalledPackage[] packages) : IWinGetCatalog
    {
        public bool IsAvailable => true;

        public IReadOnlyList<InstalledPackage> GetUpgradablePackages() => packages;
    }

    private static readonly InstalledPackage Git = new("Git", "Git.Git", "2.45.0", "2.46.0", "winget");

    [Fact]
    public void Factory_uses_the_com_catalog_first()
    {
        var com = new FakeCatalog(Git);
        var catalog = WinGetCatalogFactory.Create(() => com, Path.Combine(_root, "winget.json"));

        Assert.IsType<CachingWinGetCatalog>(catalog);
        Assert.True(catalog.IsAvailable);
        Assert.Equal([Git], catalog.GetUpgradablePackages());
    }

    [Fact]
    public void Factory_falls_back_to_unavailable_when_com_cannot_be_created()
    {
        Assert.IsType<UnavailableWinGetCatalog>(WinGetCatalogFactory.Create(() => null, Path.Combine(_root, "winget.json")));
        Assert.IsType<UnavailableWinGetCatalog>(
            WinGetCatalogFactory.Create(() => throw new COMException("REGDB_E_CLASSNOTREG"), Path.Combine(_root, "winget.json")));
    }

    [Fact]
    public async Task Updates_view_model_shows_fallback_guide_when_com_activation_fails()
    {
        var catalog = WinGetCatalogFactory.Create(() => throw new COMException("fail"), Path.Combine(_root, "winget.json"));
        var vm = new UpdatesViewModel(LocalizationService.Instance, new AppUpdateGuide(catalog), new NoClipboard(), new NoLauncher());

        await vm.LoadAsync();

        Assert.True(vm.IsUnavailable);
        Assert.Empty(vm.Items);
    }

    [Fact]
    public void Query_result_is_saved_to_cache_winget_json()
    {
        string path = Path.Combine(_root, "cache", "winget.json");
        var time = new FixedTime(new DateTimeOffset(2026, 12, 13, 1, 2, 3, TimeSpan.Zero));

        new CachingWinGetCatalog(new FakeCatalog(Git), path, time).GetUpgradablePackages();

        var cache = CachingWinGetCatalog.TryRead(path);
        Assert.NotNull(cache);
        Assert.Equal(time.GetUtcNow(), cache.CheckedAt);
        Assert.Equal([Git], cache.Packages);
    }

    [Fact]
    public void Missing_or_corrupt_cache_reads_as_null()
    {
        string path = Path.Combine(_root, "winget.json");
        Assert.Null(CachingWinGetCatalog.TryRead(path));
        Directory.CreateDirectory(_root);
        File.WriteAllText(path, "{ not json");
        Assert.Null(CachingWinGetCatalog.TryRead(path));
    }

    [Fact]
    public void Real_com_activation_never_throws_even_without_app_installer()
    {
        // 앱 설치 관리자가 없는 PC에서는 null, 있으면 인스턴스. 어느 쪽이든 예외는 없어야 한다.
        var ex = Record.Exception(() => ComWinGetCatalog.TryCreate());
        Assert.Null(ex);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class NoClipboard : IClipboardService
    {
        public void SetText(string text) { }
    }

    private sealed class NoLauncher : ILinkLauncher
    {
        public void Open(string uri) { }
    }
}

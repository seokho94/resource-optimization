using System.Resources;
using Nimbus.Modules.AppUpdate;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>S-10: 업데이트 목록(현재/새 버전), 명령 복사 문자열, Store 열기, 실행 명령 부재를 확인한다.</summary>
public sealed class UpdatesViewModelTests
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private sealed class FakeCatalog(bool available, params InstalledPackage[] packages) : IWinGetCatalog
    {
        public bool IsAvailable => available;

        public IReadOnlyList<InstalledPackage> GetUpgradablePackages() => packages;
    }

    private sealed class FakeClipboard : IClipboardService
    {
        public List<string> Texts { get; } = [];

        public void SetText(string text) => Texts.Add(text);
    }

    private sealed class FakeLauncher : ILinkLauncher
    {
        public List<string> Opened { get; } = [];

        public void Open(string uri) => Opened.Add(uri);
    }

    private static (UpdatesViewModel Vm, FakeClipboard Clipboard, FakeLauncher Links) Create(IWinGetCatalog catalog)
    {
        var clipboard = new FakeClipboard();
        var links = new FakeLauncher();
        var vm = new UpdatesViewModel(new LocalizationService(Resources, LocalizationService.English), new AppUpdateGuide(catalog), clipboard, links);
        return (vm, clipboard, links);
    }

    private static readonly InstalledPackage[] Packages =
    [
        new("Zeta", "Vendor.Zeta", "1.0", "2.0", "winget"),
        new("Alpha", "Vendor.Alpha", "3.1", "3.2", "winget"),
        new("Photos", "9NBLGGH4NNS1", "5", "6", "msstore"),
    ];

    [Fact]
    public async Task Lists_apps_with_current_and_new_versions()
    {
        var (vm, _, _) = Create(new FakeCatalog(true, Packages));

        await vm.LoadAsync();

        Assert.Equal(["Alpha", "Photos", "Zeta"], vm.Items.Select(i => i.Name));
        Assert.Equal("3.1", vm.Items[0].InstalledVersion);
        Assert.Equal("3.2", vm.Items[0].AvailableVersion);
        Assert.True(vm.HasUpdates);
    }

    [Fact]
    public async Task Copy_puts_the_exact_command_on_the_clipboard()
    {
        var (vm, clipboard, _) = Create(new FakeCatalog(true, Packages));
        await vm.LoadAsync();

        vm.Items[0].CopyCommand.Execute(null);
        vm.Items[2].CopyCommand.Execute(null);

        Assert.Equal(["winget upgrade --id Vendor.Alpha -e", "winget upgrade --id Vendor.Zeta -e"], clipboard.Texts);
    }

    [Fact]
    public async Task Copy_all_puts_winget_upgrade_all_on_the_clipboard()
    {
        var (vm, clipboard, _) = Create(new FakeCatalog(true, Packages));
        await vm.LoadAsync();

        Assert.True(vm.CopyAllCommand.CanExecute(null));
        vm.CopyAllCommand.Execute(null);

        Assert.Equal(["winget upgrade --all"], clipboard.Texts);
    }

    [Fact]
    public async Task Store_button_opens_the_store_link_only_for_store_apps()
    {
        var (vm, _, links) = Create(new FakeCatalog(true, Packages));
        await vm.LoadAsync();

        Assert.False(vm.Items[0].ShowStoreButton);
        Assert.False(vm.Items[0].OpenStoreCommand.CanExecute(null));
        Assert.True(vm.Items[1].ShowStoreButton);
        vm.Items[1].OpenStoreCommand.Execute(null);

        Assert.Equal([AppUpdateGuide.StoreUri], links.Opened);
    }

    [Fact]
    public async Task Unavailable_catalog_shows_the_guide_and_the_app_installer_link()
    {
        var (vm, clipboard, links) = Create(new FakeCatalog(false));

        await vm.LoadAsync();

        Assert.False(vm.HasUpdates);
        Assert.True(vm.IsUnavailable);
        Assert.Equal(AppUpdateGuide.FallbackText, vm.StatusText);
        Assert.False(vm.CopyAllCommand.CanExecute(null));
        vm.OpenAppInstallerCommand.Execute(null);
        Assert.Equal([AppUpdateGuide.AppInstallerUri], links.Opened);
        Assert.Empty(clipboard.Texts);
    }

    [Fact]
    public void Updates_screen_has_no_install_or_run_command()
    {
        static string[] Commands(Type t) => [.. t.GetProperties()
            .Where(p => typeof(System.Windows.Input.ICommand).IsAssignableFrom(p.PropertyType)).Select(p => p.Name).Order()];

        // 복사·링크 열기·다시 확인만 있다. 설치/업데이트를 실행하는 명령은 없다.
        Assert.Equal(["CopyAllCommand", "OpenAppInstallerCommand", "OpenStoreCommand", "RefreshCommand"], Commands(typeof(UpdatesViewModel)));
        Assert.Equal(["CopyCommand", "OpenStoreCommand"], Commands(typeof(UpdateItemViewModel)));
    }
}

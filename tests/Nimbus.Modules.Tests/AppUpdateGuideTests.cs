using Nimbus.Modules.AppUpdate;
using Xunit;

namespace Nimbus.Modules.Tests;

public class AppUpdateGuideTests
{
    private sealed class FakeCatalog(bool available, params InstalledPackage[] packages) : IWinGetCatalog
    {
        public bool Throw { get; init; }
        public bool IsAvailable => available;
        public IReadOnlyList<InstalledPackage> GetUpgradablePackages() =>
            Throw ? throw new InvalidOperationException("COM") : packages;
    }

    [Fact]
    public void Builds_items_with_per_app_commands()
    {
        var catalog = new FakeCatalog(true,
            new InstalledPackage("Zeta", "Vendor.Zeta", "1.0", "2.0", "winget"),
            new InstalledPackage("Alpha", "Vendor.Alpha", "3.1", "3.2", "winget"));

        var report = new AppUpdateGuide(catalog).Check();

        Assert.Equal(AppUpdateStatus.Available, report.Status);
        Assert.Equal(["Alpha", "Zeta"], report.Items.Select(i => i.Name));
        Assert.Equal("winget upgrade --id Vendor.Alpha -e", report.Items[0].UpgradeCommand);
        Assert.Equal("winget upgrade --all", report.UpgradeAllCommand);
        Assert.All(report.Items, i => Assert.False(i.OpenStore));
    }

    [Fact]
    public void Store_apps_are_flagged_to_open_store()
    {
        var report = new AppUpdateGuide(new FakeCatalog(true, new InstalledPackage("App", "9NABC", "1", "2", "msstore"))).Check();
        Assert.True(report.Items[0].OpenStore);
    }

    [Fact]
    public void No_updates_is_up_to_date()
    {
        var report = new AppUpdateGuide(new FakeCatalog(true)).Check();
        Assert.Equal(AppUpdateStatus.UpToDate, report.Status);
        Assert.Null(report.UpgradeAllCommand);
    }

    [Fact]
    public void Unavailable_com_falls_back_to_guidance()
    {
        var report = new AppUpdateGuide(new FakeCatalog(false)).Check();
        Assert.Equal(AppUpdateStatus.Unavailable, report.Status);
        Assert.Empty(report.Items);
        Assert.Equal(AppUpdateGuide.FallbackText, report.FallbackGuide);
    }

    [Fact]
    public void Com_failure_falls_back_to_guidance()
    {
        var report = new AppUpdateGuide(new FakeCatalog(true) { Throw = true }).Check();
        Assert.Equal(AppUpdateStatus.Unavailable, report.Status);
    }
}

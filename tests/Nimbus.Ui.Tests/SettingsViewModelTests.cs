using System.Resources;
using Nimbus.Core.Licensing;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private sealed class RecordingTheme : IThemeApplier
    {
        public AppTheme? Last { get; private set; }

        public void Apply(AppTheme theme) => Last = theme;
    }

    private sealed class FixedLicense(LicenseStatus status) : ILicenseProvider
    {
        public Task<LicenseStatus> GetStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(status);

        public Task<bool> IsFeatureAllowedAsync(string featureKey, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private static ShellViewModel Create(IUserSettingsStore store, IThemeApplier? theme = null, ILicenseProvider? license = null) =>
        new(new LocalizationService(Resources, LocalizationService.Korean), theme ?? new NoopThemeApplier(), store,
            licenseProvider: license);

    [Fact]
    public void Settings_persist_across_restart_in_real_file()
    {
        var path = Path.Combine(_dir, "settings.json");
        var first = Create(new JsonUserSettingsStore(path));
        first.SelectedLanguage = first.Languages.First(l => l.Culture.Name == "en-US");
        first.SelectedTheme = first.Themes.First(t => t.Value == AppTheme.Dark);
        first.UseRecycleBin = false;
        first.CreateRestorePoint = false;

        var theme = new RecordingTheme();
        var second = Create(new JsonUserSettingsStore(path), theme);

        Assert.Equal("en-US", second.SelectedLanguage.Culture.Name);
        Assert.Equal(AppTheme.Dark, second.SelectedTheme.Value);
        Assert.Equal(AppTheme.Dark, theme.Last);
        Assert.False(second.UseRecycleBin);
        Assert.False(second.CreateRestorePoint);
    }

    [Fact]
    public void Defaults_use_recycle_bin_and_restore_point()
    {
        var shell = Create(new MemorySettingsStore());
        Assert.True(shell.UseRecycleBin);
        Assert.True(shell.CreateRestorePoint);
        Assert.Equal(AppTheme.System, shell.SelectedTheme.Value);
    }

    [Fact]
    public void License_row_shows_provider_status()
    {
        var pro = Create(new MemorySettingsStore(), license: new FixedLicense(new(LicenseEdition.Pro, LicenseSource.Local, null)));
        Assert.Equal("개인용 (Pro)", pro.LicenseText);

        var free = Create(new MemorySettingsStore(), license: new FixedLicense(new(LicenseEdition.Free, LicenseSource.Local, null)));
        Assert.Equal("무료", free.LicenseText);
    }

    [Fact]
    public void Default_license_provider_is_personal_pro()
    {
        Assert.Equal("개인용 (Pro)", Create(new MemorySettingsStore()).LicenseText);
    }
}

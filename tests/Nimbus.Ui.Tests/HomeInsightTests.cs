using System.Resources;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Modules.Health;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>홈 확장(F-17 카드·디스크 타일)을 가짜 수집 원본으로 확인한다. Windows 10 판정은 페이크 환경이다.</summary>
public sealed class HomeInsightTests
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private sealed class FakeStatus : IHomeStatusSource
    {
        public HealthSnapshot? CaptureHealth() => null;

        public SessionRecord? LastApplySession() => null;
    }

    private sealed class FakeInsights(Func<bool, Task<Win10CardInfo?>> win10, Func<Task<DiskTileInfo?>> disk) : IHomeInsightSource
    {
        public Task<Win10CardInfo?> CaptureWin10Async(bool useElevatedTpm, CancellationToken ct) => win10(useElevatedTpm);

        public Task<DiskTileInfo?> CaptureDiskAsync(CancellationToken ct) => disk();
    }

    private sealed class FakeRestorer : IRiskySettingRestorer
    {
        public List<string> Restored { get; } = [];

        public Task<bool> RestoreAsync(string targetId, CancellationToken ct)
        {
            Restored.Add(targetId);
            return Task.FromResult(true);
        }
    }

    private sealed class NoopTheme : IThemeApplier
    {
        public void Apply(AppTheme theme) { }
    }

    private static Win10CardInfo Win10(bool managed = false, params RiskySettingInfo[] risky) => new(
        new ReadinessReport(
        [
            new("tpm", RequirementVerdict.Unknown, "tpm.needsElevatedCheck"),
            new("secureBoot", RequirementVerdict.NotMet, "secureBoot.off"),
            new("uefi", RequirementVerdict.Met),
            new("cpu", RequirementVerdict.Met),
            new("ram", RequirementVerdict.Met),
            new("storage", RequirementVerdict.Unknown),
        ], OsSupportState.Ended, new DateOnly(2025, 10, 14), new DateOnly(2026, 10, 13)),
        managed, risky);

    private static DiskTileInfo Disk(bool needsAction = false) =>
        new("C:", VolumeMediaKind.Ssd, DateTimeOffset.UtcNow.AddDays(-3), true, true, needsAction);

    private static Task<Win10CardInfo?> NotWin10() => Task.FromResult<Win10CardInfo?>(null);

    private static Task<Win10CardInfo?> IsWin10(Win10CardInfo info) => Task.FromResult<Win10CardInfo?>(info);

    private static Task<DiskTileInfo?> DiskOk(bool needsAction = false) => Task.FromResult<DiskTileInfo?>(Disk(needsAction));

    private static HomeViewModel Create(
        IHomeInsightSource insights, IRiskySettingRestorer? restorer = null, Action? openPerformance = null, TimeSpan? timeout = null) =>
        new(new LocalizationService(Resources, LocalizationService.Korean), new FakeStatus(), () => { }, insights, restorer, openPerformance,
            null, timeout);

    [Fact]
    public async Task Windows11_hides_the_win10_card()
    {
        var home = Create(new FakeInsights(_ => NotWin10(), () => DiskOk()));
        await home.InsightsTask;
        Assert.False(home.IsWin10CardVisible);
        Assert.Empty(home.Requirements);
    }

    [Fact]
    public async Task Windows10_shows_six_requirement_verdicts_and_support_text()
    {
        var home = Create(new FakeInsights(_ => IsWin10(Win10()), () => DiskOk()));
        await home.InsightsTask;

        Assert.True(home.IsWin10CardVisible);
        Assert.Equal(6, home.Requirements.Count);
        Assert.Equal("충족", home.Requirements.Single(r => r.Id == "uefi").VerdictText);
        Assert.Equal("미충족", home.Requirements.Single(r => r.Id == "secureBoot").VerdictText);
        Assert.Equal("확인 불가", home.Requirements.Single(r => r.Id == "tpm").VerdictText);
        Assert.True(home.Requirements.Single(r => r.Id == "tpm").ShowBiosGuide);
        Assert.True(home.Requirements.Single(r => r.Id == "tpm").ShowElevatedCheck);
        Assert.True(home.Requirements.Single(r => r.Id == "storage").ShowBiosGuide);
        Assert.False(home.Requirements.Single(r => r.Id == "storage").ShowElevatedCheck);
        Assert.False(home.Requirements.Single(r => r.Id == "uefi").ShowBiosGuide);
        Assert.Contains("2025", home.SupportText);
        Assert.Contains("2026", home.SupportText);
    }

    [Fact]
    public async Task Elevated_tpm_check_requests_the_elevated_query()
    {
        var calls = new List<bool>();
        var home = Create(new FakeInsights(e => { calls.Add(e); return IsWin10(Win10()); }, () => DiskOk()));
        await home.InsightsTask;

        home.CheckTpmElevatedCommand.Execute(null);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal([false, true], calls);
    }

    [Fact]
    public async Task Managed_pc_shows_organization_message_and_no_restore_offer()
    {
        var home = Create(new FakeInsights(
            _ => IsWin10(Win10(true, new RiskySettingInfo(Win10ReadinessModule.WuauservItemId, "x"))), () => DiskOk()));
        await home.InsightsTask;

        Assert.True(home.IsManaged);
        Assert.Equal("조직에서 업데이트를 관리합니다", home.ManagedText);
        Assert.False(home.HasRiskySettings);
    }

    [Fact]
    public async Task Restore_runs_only_after_user_confirmation()
    {
        var restorer = new FakeRestorer();
        var home = Create(new FakeInsights(
            _ => IsWin10(Win10(false, new RiskySettingInfo(Win10ReadinessModule.WuauservItemId, "x"))), () => DiskOk()), restorer);
        await home.InsightsTask;
        var item = Assert.Single(home.RiskySettings);

        home.RequestRestoreCommand.Execute(item);
        Assert.Empty(restorer.Restored);
        Assert.True(home.HasPendingRestore);
        Assert.Contains("보안 설정을 다시 끈 상태로 되돌립니다", home.RollbackWarningText);

        home.CancelRestoreCommand.Execute(null);
        home.ConfirmRestoreCommand.Execute(null);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Empty(restorer.Restored);

        home.RequestRestoreCommand.Execute(item);
        home.ConfirmRestoreCommand.Execute(null);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal([Win10ReadinessModule.WuauservItemId], restorer.Restored);
        Assert.False(home.HasPendingRestore);
    }

    [Fact]
    public async Task Disk_collector_failure_does_not_affect_other_tiles()
    {
        var home = Create(new FakeInsights(_ => IsWin10(Win10()), () => throw new InvalidOperationException("boom")));
        await home.InsightsTask;

        Assert.True(home.IsDiskFailed);
        Assert.False(home.HasDiskTile);
        Assert.Equal("정보를 가져오지 못함", home.FetchFailedText);
        Assert.True(home.IsWin10Ready);
        Assert.Equal(6, home.Requirements.Count);
    }

    [Fact]
    public async Task Win10_collector_failure_marks_only_that_card()
    {
        var home = Create(new FakeInsights(_ => throw new InvalidOperationException("boom"), () => DiskOk()));
        await home.InsightsTask;

        Assert.True(home.IsWin10CardVisible);
        Assert.True(home.IsWin10Failed);
        Assert.False(home.IsDiskFailed);
        Assert.True(home.HasDiskTile);
    }

    [Fact]
    public async Task Slow_collector_times_out_without_blocking_the_other()
    {
        var never = new TaskCompletionSource<Win10CardInfo?>();
        var home = Create(new FakeInsights(_ => never.Task, () => DiskOk()), timeout: TimeSpan.FromMilliseconds(100));
        await home.InsightsTask;

        Assert.True(home.IsWin10Failed);
        Assert.True(home.HasDiskTile);
    }

    [Fact]
    public async Task Disk_tile_shows_media_trim_and_navigates_to_performance_when_action_needed()
    {
        int opened = 0;
        var home = Create(new FakeInsights(_ => NotWin10(), () => DiskOk(needsAction: true)), openPerformance: () => opened++);
        await home.InsightsTask;

        Assert.Equal("SSD", home.DiskMediaText);
        Assert.Equal("켜짐", home.DiskTrimText);
        Assert.Equal("3일 전", home.DiskLastOptimizedText);
        Assert.True(home.DiskNeedsAction);
        Assert.Equal("조치 필요", home.DiskStatusText);

        home.OpenPerformanceCommand.Execute(null);
        Assert.Equal(1, opened);
    }

    [Fact]
    public void Disk_tile_action_navigates_the_shell_to_the_performance_page()
    {
        var navigation = new NavigationService();
        var shell = new ShellViewModel(
            new LocalizationService(Resources, LocalizationService.Korean), new NoopTheme(),
            new MemorySettingsStore { Current = new Nimbus.Ui.Services.UserSettings { OnboardingCompleted = true } }, navigation,
            _ => new HomeViewModel(LocalizationService.Instance, new FakeStatus(), () => { }, null, null,
                () => navigation.Navigate(PageId.Performance)));

        shell.Home.OpenPerformanceCommand.Execute(null);

        Assert.Equal(PageId.Performance, shell.CurrentPage);
    }
}

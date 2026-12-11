using System.Resources;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>S-08: 토글→끄기→되돌리기 흐름과 정렬(시작 영향순·이름순)을 가짜 서비스로 확인한다.</summary>
public sealed class StartupAppsViewModelTests
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private sealed class FakeService(IReadOnlyList<StartupEntry> entries) : IStartupAppsService
    {
        public bool FailDisable { get; set; }

        public bool FailUndo { get; set; }

        public List<string> Disabled { get; } = [];

        public List<StartupUndoHandle> Undone { get; } = [];

        public Task<IReadOnlyList<StartupEntry>> LoadAsync(CancellationToken ct) => Task.FromResult(entries);

        public Task<StartupChangeResult> DisableAsync(StartupEntry entry, CancellationToken ct)
        {
            if (FailDisable)
                return Task.FromResult(new StartupChangeResult(false, null, "E_FAIL"));
            Disabled.Add(entry.TargetId);
            return Task.FromResult(new StartupChangeResult(true, new StartupUndoHandle(entry.TargetId, "s-" + entry.TargetId, entry.NeedsAdmin), null));
        }

        public Task<bool> UndoAsync(StartupUndoHandle handle, CancellationToken ct)
        {
            if (FailUndo)
                return Task.FromResult(false);
            Undone.Add(handle);
            return Task.FromResult(true);
        }
    }

    private static StartupEntry Entry(string id, string name, StartupImpactLevel impact, bool enabled = true, bool canToggle = true, string? publisher = null) =>
        new(id, name, publisher, null, "HKCU Run", impact, enabled, canToggle, false);

    private static (StartupAppsViewModel Vm, FakeService Svc) Create(params StartupEntry[] entries)
    {
        var svc = new FakeService(entries);
        return (new StartupAppsViewModel(new LocalizationService(Resources, LocalizationService.Korean), svc), svc);
    }

    [Fact]
    public async Task Toggle_disables_immediately_and_undo_restores()
    {
        var (vm, svc) = Create(Entry("a", "Alpha", StartupImpactLevel.High));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        var row = vm.Items[0];
        Assert.True(row.IsEnabled);
        Assert.False(vm.CanUndo);

        await vm.ToggleAsync(row, TestContext.Current.CancellationToken);
        Assert.False(row.IsEnabled);
        Assert.False(row.CanToggle);
        Assert.Equal(["a"], svc.Disabled);
        Assert.True(vm.CanUndo);

        await vm.UndoAsync(TestContext.Current.CancellationToken);
        Assert.True(row.IsEnabled);
        Assert.True(row.CanToggle);
        Assert.False(vm.CanUndo);
        Assert.Equal("s-a", Assert.Single(svc.Undone).SessionId);
    }

    [Fact]
    public async Task Undo_reverts_most_recent_change_first()
    {
        var (vm, svc) = Create(Entry("a", "Alpha", StartupImpactLevel.High), Entry("b", "Beta", StartupImpactLevel.Low));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        await vm.ToggleAsync(vm.Items[0], TestContext.Current.CancellationToken);
        await vm.ToggleAsync(vm.Items[1], TestContext.Current.CancellationToken);
        await vm.UndoAsync(TestContext.Current.CancellationToken);
        Assert.Equal("b", svc.Undone[0].TargetId);
        Assert.True(vm.CanUndo);
    }

    [Fact]
    public async Task Failed_disable_leaves_row_enabled_and_shows_message()
    {
        var (vm, svc) = Create(Entry("a", "Alpha", StartupImpactLevel.High));
        svc.FailDisable = true;
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        await vm.ToggleAsync(vm.Items[0], TestContext.Current.CancellationToken);
        Assert.True(vm.Items[0].IsEnabled);
        Assert.False(vm.CanUndo);
        Assert.True(vm.HasMessage);
    }

    [Fact]
    public async Task Failed_undo_keeps_entry_on_undo_stack()
    {
        var (vm, svc) = Create(Entry("a", "Alpha", StartupImpactLevel.High));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        await vm.ToggleAsync(vm.Items[0], TestContext.Current.CancellationToken);
        svc.FailUndo = true;
        await vm.UndoAsync(TestContext.Current.CancellationToken);
        Assert.False(vm.Items[0].IsEnabled);
        Assert.True(vm.CanUndo);
    }

    [Fact]
    public async Task Disabled_or_display_only_rows_cannot_be_toggled()
    {
        var (vm, svc) = Create(
            Entry("off", "Off", StartupImpactLevel.Low, enabled: false, canToggle: false),
            Entry("view", "View", StartupImpactLevel.Low, canToggle: false));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        foreach (var row in vm.Items)
        {
            Assert.False(row.CanToggle);
            Assert.False(vm.ToggleCommand.CanExecute(row));
            await vm.ToggleAsync(row, TestContext.Current.CancellationToken);
        }
        Assert.Empty(svc.Disabled);
    }

    [Fact]
    public async Task Default_sort_is_impact_descending_then_name()
    {
        var (vm, _) = Create(
            Entry("1", "Zed", StartupImpactLevel.Low),
            Entry("2", "Beta", StartupImpactLevel.High),
            Entry("3", "Alpha", StartupImpactLevel.High),
            Entry("4", "Mid", StartupImpactLevel.Medium),
            Entry("5", "None", StartupImpactLevel.NotMeasured));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["Alpha", "Beta", "Mid", "Zed", "None"], vm.Items.Select(r => r.Name));
    }

    [Fact]
    public async Task Sort_by_name_and_back_to_impact()
    {
        var (vm, _) = Create(
            Entry("1", "Zed", StartupImpactLevel.High),
            Entry("2", "alpha", StartupImpactLevel.Low),
            Entry("3", "Mid", StartupImpactLevel.Medium));
        await vm.LoadAsync(TestContext.Current.CancellationToken);

        vm.SortByNameCommand.Execute(null);
        Assert.Equal(StartupSort.Name, vm.Sort);
        Assert.Equal(["alpha", "Mid", "Zed"], vm.Items.Select(r => r.Name));

        vm.SortByImpactCommand.Execute(null);
        Assert.Equal(["Zed", "Mid", "alpha"], vm.Items.Select(r => r.Name));
    }

    [Fact]
    public async Task Missing_publisher_is_shown_as_unverified()
    {
        var (vm, _) = Create(Entry("a", "Alpha", StartupImpactLevel.Low), Entry("b", "Beta", StartupImpactLevel.Low, publisher: "Contoso"));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal("확인 안 됨", vm.Items.First(r => r.Name == "Alpha").PublisherText);
        Assert.Equal("Contoso", vm.Items.First(r => r.Name == "Beta").PublisherText);
    }

    [Fact]
    public void Scheduled_tasks_tab_exists_as_placeholder()
    {
        var (vm, _) = Create();
        Assert.True(vm.IsAppsTab);
        vm.Tab = StartupTab.ScheduledTasks;
        Assert.True(vm.IsScheduledTab);
        Assert.False(vm.IsAppsTab);
    }

    [Fact]
    public async Task Description_is_bound_for_matched_entries_and_empty_otherwise()
    {
        var matched = new StartupEntry("a", "OneDrive", "Microsoft Corporation", @"C:\x\OneDrive.exe", "HKCU Run", StartupImpactLevel.Low, true, true, false);
        var (vm, _) = Create(matched, Entry("b", "Unknown", StartupImpactLevel.Low));
        await vm.LoadAsync(TestContext.Current.CancellationToken);

        var hit = vm.Items.First(r => r.Name == "OneDrive");
        Assert.True(hit.HasDescription);
        Assert.Contains("클라우드", hit.DescriptionText);
        Assert.Equal("권장: 안 쓰면 끄기", hit.RecommendationText);

        var miss = vm.Items.First(r => r.Name == "Unknown");
        Assert.False(miss.HasDescription);
        Assert.Equal(string.Empty, miss.DescriptionText);
    }

    [Fact]
    public async Task Description_follows_language()
    {
        var localization = new LocalizationService(Resources, LocalizationService.Korean);
        var svc = new FakeService([new StartupEntry("a", "OneDrive", "Microsoft Corporation", @"C:\x\OneDrive.exe", "HKCU Run", StartupImpactLevel.Low, true, true, false)]);
        var vm = new StartupAppsViewModel(localization, svc);
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        localization.Culture = LocalizationService.English;
        Assert.Contains("cloud", vm.Items[0].DescriptionText);
    }
}

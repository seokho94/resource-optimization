using System.Resources;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>S-08 예약 작업 탭: 목록 → 즉시 끄기 → 실행 취소 흐름을 가짜 서비스로 확인한다.</summary>
public sealed class ScheduledTasksViewModelTests
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private sealed class FakeService(IReadOnlyList<ScheduledTaskEntry> entries) : IScheduledTasksService
    {
        public bool FailDisable { get; set; }

        public bool FailUndo { get; set; }

        public int LoadCount { get; private set; }

        public List<string> Disabled { get; } = [];

        public List<StartupUndoHandle> Undone { get; } = [];

        public Task<IReadOnlyList<ScheduledTaskEntry>> LoadAsync(CancellationToken ct)
        {
            LoadCount++;
            return Task.FromResult(entries);
        }

        public Task<StartupChangeResult> DisableAsync(ScheduledTaskEntry entry, CancellationToken ct)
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

    private static ScheduledTaskEntry Entry(string name, bool enabled = true, bool admin = false) =>
        new(@"\" + name, name, @"\" + name, @"C:\Apps\" + name + ".exe", enabled, enabled, admin);

    private static (ScheduledTasksViewModel Vm, FakeService Svc) Create(params ScheduledTaskEntry[] entries)
    {
        var svc = new FakeService(entries);
        return (new ScheduledTasksViewModel(new LocalizationService(Resources, LocalizationService.Korean), svc), svc);
    }

    [Fact]
    public async Task Load_lists_tasks_sorted_by_name()
    {
        var (vm, _) = Create(Entry("Zed"), Entry("alpha"), Entry("Mid"));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["alpha", "Mid", "Zed"], vm.Items.Select(r => r.Name));
        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task Empty_list_is_reported_as_empty()
    {
        var (vm, _) = Create();
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task Toggle_disables_immediately_and_undo_restores()
    {
        var (vm, svc) = Create(Entry("Alpha"));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        var row = vm.Items[0];

        await vm.ToggleAsync(row, TestContext.Current.CancellationToken);
        Assert.False(row.IsEnabled);
        Assert.False(row.CanToggle);
        Assert.Equal([@"\Alpha"], svc.Disabled);
        Assert.True(vm.CanUndo);

        await vm.UndoAsync(TestContext.Current.CancellationToken);
        Assert.True(row.IsEnabled);
        Assert.True(row.CanToggle);
        Assert.False(vm.CanUndo);
        Assert.Equal("s-" + @"\Alpha", Assert.Single(svc.Undone).SessionId);
    }

    [Fact]
    public async Task Undo_reverts_most_recent_change_first()
    {
        var (vm, svc) = Create(Entry("A"), Entry("B"));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        await vm.ToggleAsync(vm.Items[0], TestContext.Current.CancellationToken);
        await vm.ToggleAsync(vm.Items[1], TestContext.Current.CancellationToken);
        await vm.UndoAsync(TestContext.Current.CancellationToken);
        Assert.Equal(@"\B", svc.Undone[0].TargetId);
        Assert.True(vm.CanUndo);
    }

    [Fact]
    public async Task Failed_disable_leaves_row_enabled_and_shows_message()
    {
        var (vm, svc) = Create(Entry("A"));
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
        var (vm, svc) = Create(Entry("A"));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        await vm.ToggleAsync(vm.Items[0], TestContext.Current.CancellationToken);
        svc.FailUndo = true;
        await vm.UndoAsync(TestContext.Current.CancellationToken);
        Assert.False(vm.Items[0].IsEnabled);
        Assert.True(vm.CanUndo);
        Assert.True(vm.HasMessage);
    }

    [Fact]
    public async Task Already_disabled_rows_cannot_be_toggled()
    {
        var (vm, svc) = Create(Entry("Off", enabled: false));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        var row = vm.Items[0];
        Assert.False(row.CanToggle);
        Assert.False(vm.ToggleCommand.CanExecute(row));
        await vm.ToggleAsync(row, TestContext.Current.CancellationToken);
        Assert.Empty(svc.Disabled);
    }

    [Fact]
    public async Task Admin_flag_is_exposed_for_machine_scope_tasks()
    {
        var (vm, _) = Create(Entry("Sys", admin: true));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        Assert.True(vm.Items[0].NeedsAdmin);
    }

    [Fact]
    public async Task Switching_to_scheduled_tab_loads_the_list_once()
    {
        var svc = new FakeService([Entry("A")]);
        var vm = new StartupAppsViewModel(new LocalizationService(Resources, LocalizationService.Korean), new EmptyStartupAppsService(), svc);

        vm.Tab = StartupTab.ScheduledTasks;
        await Task.Delay(100, TestContext.Current.CancellationToken);
        vm.Tab = StartupTab.Apps;
        vm.Tab = StartupTab.ScheduledTasks;
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(1, svc.LoadCount);
        Assert.Single(vm.ScheduledTasks.Items);
    }
}

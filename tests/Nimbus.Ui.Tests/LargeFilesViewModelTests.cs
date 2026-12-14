using System.Resources;
using System.Windows.Input;
using Nimbus.Core.Platform;
using Nimbus.Modules.LargeFiles;
using Nimbus.Testing.Fakes;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>S-15: 정리 목록 합계, 보호 경로·온라인 전용 제외, 휴지통 꺼진 볼륨, 실행 후 행 제거, 트리맵을 숨겨도 표만으로 가능함, 영구 삭제 명령 부재.</summary>
public sealed class LargeFilesViewModelTests
{
    private const long MB = 1024L * 1024;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;
    private const string Root = @"C:\Users\tester";

    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    /// <summary>실제 서비스에 가짜 파일 시스템·휴지통을 물린다. 되돌리기는 파일 시스템이 가짜라 모든 경로를 되돌린 것으로 본다.</summary>
    private sealed class TestService(FakeLargeFileSystem fs, FakeRecycleBin bin) : ILargeFilesService
    {
        private readonly LargeFilesService _inner = new(fs, bin, new FixedClock());

        public List<string> Opened { get; } = [];

        public bool RecycleBinOpened { get; private set; }

        public string DefaultRoot => _inner.DefaultRoot;

        public Task<LargeFileSnapshot> ScanAsync(LargeFileScanOptions options, IProgress<LargeFileSnapshot>? partial, CancellationToken ct) =>
            _inner.ScanAsync(options, partial, ct);

        public bool IsProtected(string path) => _inner.IsProtected(path);

        public VolumeTrashInfo GetVolume(string path) => _inner.GetVolume(path);

        public Task<IReadOnlyList<RecycleOutcome>> MoveToRecycleBinAsync(IReadOnlyList<LargeFileInfo> files, CancellationToken ct) =>
            _inner.MoveToRecycleBinAsync(files, ct);

        public Task<IReadOnlyList<string>> RestoreAsync(IReadOnlyList<RecycleOutcome> moved, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<string>>([.. moved.Select(m => m.Path)]);

        public void OpenInExplorer(string path) => Opened.Add(path);

        public void OpenRecycleBin() => RecycleBinOpened = true;
    }

    private sealed class Env
    {
        public FakeLargeFileSystem Fs { get; } = new FakeLargeFileSystem { DefaultRoot = Root }.AddDirectory(Root);

        public FakeRecycleBin Bin { get; }

        public TestService Service { get; }

        public LargeFilesViewModel Vm { get; }

        public Env()
        {
            Fs.AddDirectory(Root + @"\Videos").AddFile(Root + @"\Videos\movie.mp4", 800 * MB)
              .AddDirectory(Root + @"\Downloads").AddFile(Root + @"\Downloads\win.iso", 1536 * MB)
              .AddFile(Root + @"\Downloads\backup.zip", 600 * MB)
              .AddDirectory(Root + @"\Cloud").AddFile(Root + @"\Cloud\online.mp4", 700 * MB, RecallOnDataAccess)
              .AddDirectory(Root + @"\Windows.old").AddFile(Root + @"\Windows.old\big.bin", 900 * MB);
            Bin = new FakeRecycleBin(Fs);
            Service = new TestService(Fs, Bin);
            Vm = new LargeFilesViewModel(new LocalizationService(Resources, LocalizationService.English), Service,
                () => FixedClock.DefaultNow.UtcDateTime);
        }

        public LargeFileRowViewModel Row(string name) => Vm.Rows.Single(r => r.Name == name);
    }

    private static async Task<Env> ScannedAsync()
    {
        var env = new Env();
        await env.Vm.ScanAsync();
        return env;
    }

    [Fact]
    public async Task Scan_fills_the_table_largest_first_with_ratio_bars()
    {
        var env = await ScannedAsync();

        Assert.Equal(["win.iso", "big.bin", "movie.mp4", "online.mp4", "backup.zip"], env.Vm.Rows.Select(r => r.Name));
        Assert.Equal(1.0, env.Vm.Rows[0].Ratio);
        Assert.InRange(env.Vm.Rows[1].Ratio, 0.58, 0.59);
        Assert.False(env.Vm.IsScanning);
        Assert.Contains("5 files", env.Vm.SummaryText);
    }

    [Fact]
    public async Task Default_minimum_size_is_500MB()
    {
        var env = await ScannedAsync();

        Assert.Equal(500L * MB, env.Vm.SelectedMinSize.Bytes);
        Assert.Equal(Root, env.Vm.TargetPath);
    }

    [Fact]
    public async Task Queue_total_is_the_sum_of_queued_rows_and_updates_when_removed()
    {
        var env = await ScannedAsync();

        env.Row("win.iso").IsQueued = true;
        env.Row("movie.mp4").IsQueued = true;

        Assert.Equal((1536 + 800) * MB, env.Vm.QueuedBytes);
        Assert.Equal(2, env.Vm.Queue.Count);
        Assert.Contains("2 items", env.Vm.QueueSummaryText);
        Assert.Contains("2.3 GB", env.Vm.QueueSummaryText);
        Assert.Contains("2.3 GB", env.Vm.RecycleButtonText);

        env.Vm.Queue.Single(q => q.Name == "win.iso").RemoveCommand.Execute(null);

        Assert.Equal(800 * MB, env.Vm.QueuedBytes);
        Assert.False(env.Row("win.iso").IsQueued);
        Assert.Empty(env.Bin.Moved); // 담기·빼기만으로는 아무것도 옮기지 않는다.
    }

    [Fact]
    public async Task Protected_paths_cannot_be_queued_and_show_a_reason()
    {
        var env = await ScannedAsync();
        var row = env.Row("big.bin");

        row.IsQueued = true;

        Assert.True(row.IsProtected);
        Assert.False(row.CanQueue);
        Assert.False(row.IsQueued);
        Assert.Empty(env.Vm.Queue);
        Assert.NotEmpty(row.StatusText);
    }

    [Fact]
    public async Task Online_only_files_are_excluded_and_labelled()
    {
        var env = await ScannedAsync();
        var row = env.Row("online.mp4");

        row.IsQueued = true;

        Assert.True(row.IsCloudOnly);
        Assert.False(row.CanQueue);
        Assert.False(row.IsQueued);
        Assert.Equal("Online-only (excluded)", row.StatusText);
        Assert.True(env.Vm.HasUnshown); // '표시되지 않은 공간'에 온라인 전용 크기가 들어간다.
        Assert.Equal(700 * MB, env.Vm.UnshownBytes);
    }

    [Fact]
    public async Task Move_button_is_disabled_with_a_reason_when_the_volume_has_no_recycle_bin()
    {
        var env = await ScannedAsync();
        env.Fs.SetVolume(@"C:\", VolumeKind.Fixed, nukeOnDelete: true);
        env.Row("win.iso").IsQueued = true;

        Assert.False(env.Vm.RecycleCommand.CanExecute(null));
        Assert.True(env.Vm.HasRecycleDisabledReason);
        Assert.NotEmpty(env.Vm.RecycleDisabledReason);

        env.Row("win.iso").IsQueued = false;
        env.Fs.SetVolume(@"C:\", VolumeKind.Fixed, nukeOnDelete: false);
        env.Row("win.iso").IsQueued = true;

        Assert.True(env.Vm.RecycleCommand.CanExecute(null));
        Assert.False(env.Vm.HasRecycleDisabledReason);
    }

    [Fact]
    public async Task Move_with_nothing_queued_is_disabled()
    {
        var env = await ScannedAsync();

        Assert.False(env.Vm.RecycleCommand.CanExecute(null));
    }

    [Fact]
    public async Task Executing_removes_the_moved_rows_recalculates_totals_and_shows_the_notice()
    {
        var env = await ScannedAsync();
        env.Row("win.iso").IsQueued = true;
        env.Row("backup.zip").IsQueued = true;

        env.Vm.RecycleCommand.Execute(null);
        await WaitUntilAsync(() => env.Vm.HasRecentlyMoved);

        Assert.Equal([Root + @"\Downloads\win.iso", Root + @"\Downloads\backup.zip"], env.Bin.Moved);
        Assert.DoesNotContain(env.Vm.Rows, r => r.Name is "win.iso" or "backup.zip");
        Assert.Empty(env.Vm.Queue);
        Assert.Equal(0, env.Vm.QueuedBytes);
        Assert.Contains("2.1 GB", env.Vm.MovedText);
        Assert.Contains("won't increase", env.Vm.MovedNoticeText);
        Assert.True(env.Vm.UndoCommand.CanExecute(null));
        env.Vm.OpenRecycleBinCommand.Execute(null);
        Assert.True(env.Service.RecycleBinOpened);
    }

    [Fact]
    public async Task Undo_puts_the_moved_rows_back()
    {
        var env = await ScannedAsync();
        env.Row("win.iso").IsQueued = true;
        env.Vm.RecycleCommand.Execute(null);
        await WaitUntilAsync(() => env.Vm.HasRecentlyMoved);

        env.Vm.UndoCommand.Execute(null);
        await WaitUntilAsync(() => !env.Vm.HasRecentlyMoved);

        Assert.Contains(env.Vm.Rows, r => r.Name == "win.iso");
    }

    [Fact]
    public async Task Files_that_fail_to_move_stay_in_the_queue()
    {
        var env = await ScannedAsync();
        env.Bin.FailWith = 5;
        env.Row("win.iso").IsQueued = true;

        env.Vm.RecycleCommand.Execute(null);
        await WaitUntilAsync(() => !env.Vm.IsBusy);

        Assert.Contains(env.Vm.Rows, r => r.Name == "win.iso");
        Assert.Single(env.Vm.Queue);
        Assert.False(env.Vm.HasRecentlyMoved);
        Assert.Contains("couldn't be moved", env.Vm.MessageText);
    }

    [Fact]
    public async Task Files_that_changed_after_the_scan_are_not_moved()
    {
        var env = await ScannedAsync();
        env.Row("win.iso").IsQueued = true;
        env.Fs.Change(Root + @"\Downloads\win.iso", 1600 * MB);

        env.Vm.RecycleCommand.Execute(null);
        await WaitUntilAsync(() => !env.Vm.IsBusy);

        Assert.Empty(env.Bin.Moved);
        Assert.Single(env.Vm.Queue);
    }

    [Fact]
    public async Task Table_alone_is_enough_when_the_treemap_is_hidden()
    {
        var env = await ScannedAsync();
        env.Vm.ToggleTreemapCommand.Execute(null);
        Assert.False(env.Vm.IsTreemapVisible);

        // 선택·정렬·담기·이동·탐색기 열기가 모두 표(행)만으로 된다.
        env.Vm.SortCommand.Execute("Name");
        Assert.Equal("backup.zip", env.Vm.Rows[0].Name);
        env.Vm.SelectedRow = env.Row("movie.mp4");
        env.Vm.ToggleQueue(env.Row("movie.mp4"));
        env.Vm.OpenInExplorerCommand.Execute(null);
        Assert.Equal([Root + @"\Videos\movie.mp4"], env.Service.Opened);
        env.Vm.RecycleCommand.Execute(null);
        await WaitUntilAsync(() => env.Vm.HasRecentlyMoved);

        Assert.Equal([Root + @"\Videos\movie.mp4"], env.Bin.Moved);
    }

    [Fact]
    public async Task Sort_command_toggles_direction_on_the_same_column()
    {
        var env = await ScannedAsync();

        env.Vm.SortCommand.Execute("Size");
        Assert.Equal("backup.zip", env.Vm.Rows[0].Name);
        env.Vm.SortCommand.Execute("Size");
        Assert.Equal("win.iso", env.Vm.Rows[0].Name);
        env.Vm.SortCommand.Execute("Type");
        Assert.Equal(LargeFileColumn.Type, env.Vm.SortColumn);
    }

    [Fact]
    public async Task Legend_is_the_type_filter()
    {
        var env = await ScannedAsync();

        env.Vm.Legend.Single(l => l.Group == FileTypeGroup.Video).ToggleCommand.Execute(null);

        Assert.Equal(["movie.mp4", "online.mp4"], env.Vm.Rows.Select(r => r.Name).Order());
        Assert.True(env.Vm.Legend.Single(l => l.Group == FileTypeGroup.Video).IsActive);

        env.Vm.ClearFilterCommand.Execute(null);

        Assert.Equal(5, env.Vm.Rows.Count);
        Assert.Equal(7, env.Vm.Legend.Count);
    }

    [Fact]
    public async Task Last_used_filter_keeps_only_files_not_used_for_a_while()
    {
        var env = await ScannedAsync();
        env.Fs.Change(Root + @"\Videos\movie.mp4", 800 * MB, FixedClock.DefaultNow.UtcDateTime.AddDays(-5));
        env.Fs.Change(Root + @"\Downloads\win.iso", 1536 * MB, FixedClock.DefaultNow.UtcDateTime.AddDays(-400));
        await env.Vm.ScanAsync();

        env.Vm.SelectedLastUsed = env.Vm.LastUsedOptions.Single(o => o.Value == LastUsedFilter.OverYear);

        Assert.DoesNotContain(env.Vm.Rows, r => r.Name == "movie.mp4");
        Assert.Contains(env.Vm.Rows, r => r.Name == "win.iso");
    }

    [Fact]
    public async Task Empty_result_says_so_and_points_to_the_minimum_size()
    {
        var env = new Env();
        env.Vm.SelectedMinSize = env.Vm.MinSizeOptions[^1]; // 5 GB
        await env.Vm.ScanAsync();

        Assert.Empty(env.Vm.Rows);
        Assert.Contains("No files larger than 5 GB", env.Vm.SummaryText);
    }

    [Fact]
    public async Task Selecting_a_row_marks_its_folder_tile_and_selecting_a_tile_selects_a_row()
    {
        var env = await ScannedAsync();

        env.Vm.SelectedRow = env.Row("movie.mp4");
        var videos = env.Vm.Tiles.Single(t => t.Tile.Key == Root + @"\Videos");

        Assert.True(videos.IsSelected);
        Assert.Single(env.Vm.Tiles, t => t.IsSelected);

        env.Vm.SelectedRow = null;
        Assert.DoesNotContain(env.Vm.Tiles, t => t.IsSelected);

        env.Vm.Tiles.Single(t => t.Tile.Key == Root + @"\Downloads").SelectCommand.Execute(null);

        Assert.Equal("win.iso", env.Vm.SelectedRow!.Name); // 폴더 안에서 가장 큰 파일
    }

    [Fact]
    public async Task Breadcrumb_navigates_into_a_folder_and_back()
    {
        var env = await ScannedAsync();
        Assert.Single(env.Vm.Breadcrumbs);

        env.Vm.Tiles.Single(t => t.Tile.Key == Root + @"\Downloads").DrillCommand.Execute(null);

        Assert.Equal(2, env.Vm.Breadcrumbs.Count);
        Assert.Equal("Downloads", env.Vm.Breadcrumbs[1].Name);

        env.Vm.Breadcrumbs[0].NavigateCommand.Execute(null);

        Assert.Single(env.Vm.Breadcrumbs);
    }

    [Fact]
    public async Task Text_alternative_lists_the_top_folders()
    {
        var env = await ScannedAsync();

        Assert.StartsWith("Top 5 folders:", env.Vm.TopFoldersText);
        Assert.Contains("Downloads", env.Vm.TopFoldersText);
    }

    [Fact]
    public async Task Tiles_have_text_labels_and_group_names_not_only_colour()
    {
        var env = await ScannedAsync();

        var videos = env.Vm.Tiles.Single(t => t.Tile.Key == Root + @"\Videos");

        Assert.Contains("Video", videos.AccessibleName);
        Assert.Contains("Videos", videos.Label);
    }

    [Fact]
    public async Task Scan_progress_text_counts_folders()
    {
        var env = new Env();
        var seen = new List<string>();
        env.Vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LargeFilesViewModel.ProgressText) && env.Vm.IsScanning)
                seen.Add(env.Vm.ProgressText);
        };

        await env.Vm.ScanAsync();

        Assert.Contains(seen, s => s.EndsWith("folders checked", StringComparison.Ordinal));
    }

    [Fact]
    public void There_is_no_permanent_delete_command_on_the_view_model_or_service()
    {
        var names = typeof(LargeFilesViewModel).GetProperties().Select(p => p.Name)
            .Concat(typeof(ILargeFilesService).GetMethods().Select(m => m.Name))
            .Concat(typeof(LargeFilesViewModel).GetMethods().Where(m => m.IsPublic).Select(m => m.Name));

        Assert.DoesNotContain(names, n => n.Contains("Delete", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Permanent", StringComparison.OrdinalIgnoreCase) || n.Contains("Erase", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(
            ["CancelCommand", "ClearFilterCommand", "OpenInExplorerCommand", "OpenRecycleBinCommand", "RecycleCommand", "ScanCommand",
             "SortCommand", "ToggleTreemapCommand", "ToggleUnshownDetailCommand", "UndoCommand"],
            typeof(LargeFilesViewModel).GetProperties().Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType)).Select(p => p.Name).Order());
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition(), "조건이 시간 안에 만족되지 않았다");
    }
}


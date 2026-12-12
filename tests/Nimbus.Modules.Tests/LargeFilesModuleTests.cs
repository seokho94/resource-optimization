using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.LargeFiles;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Modules.Tests;

/// <summary>F-14 대용량 파일 탐색: 스캔 규칙(상위 N, 재분석 지점, 온라인 전용, 시스템 폴더)과 휴지통 이동 적용 규칙.</summary>
public sealed class LargeFilesModuleTests : IDisposable
{
    private const long Mb = 1024 * 1024;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;
    private const string Root = @"C:\Users\tester";

    private readonly string _historyRoot = Path.Combine(Path.GetTempPath(), "NimbusTest-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new();

    public void Dispose()
    {
        if (Directory.Exists(_historyRoot))
            Directory.Delete(_historyRoot, recursive: true);
    }

    private LargeFileScanOptions Small(int top = 100) => new() { Root = Root, MinBytes = 10 * Mb, TopCount = top };

    private LargeFileSnapshot Scan(LargeFileScanOptions options, IProgress<LargeFileSnapshot>? partial = null, CancellationToken? ct = null) =>
        new LargeFileScanner(_env.LargeFiles, _env.Clock).Scan(options, partial, ct ?? TestContext.Current.CancellationToken);

    private LargeFilesModule NewModule(int top = 100) => new() { Options = Small(top) };

    // ---- 스캔 ----

    [Fact]
    public void Top_files_are_sorted_by_size_and_limited_to_N()
    {
        _env.LargeFiles.AddDirectory(Root).AddDirectory(Root + @"\a")
            .AddFile(Root + @"\a\small.bin", Mb) // 최소 크기 미만
            .AddFile(Root + @"\a\b.mp4", 50 * Mb)
            .AddFile(Root + @"\c.iso", 90 * Mb)
            .AddFile(Root + @"\d.zip", 20 * Mb)
            .AddFile(Root + @"\e.mkv", 70 * Mb);

        var snapshot = Scan(Small(top: 3));

        Assert.Equal([90 * Mb, 70 * Mb, 50 * Mb], snapshot.TopFiles.Select(f => f.Size));
        Assert.Equal([FileTypeGroup.DiskImage, FileTypeGroup.Video, FileTypeGroup.Video], snapshot.TopFiles.Select(f => f.Group));
        Assert.True(snapshot.IsFinal);
        Assert.Equal(231 * Mb + 0, snapshot.TotalLocalBytes); // 폴더 트리 합계는 상위 N과 무관하게 모든 파일을 센다.
        Assert.Equal(231 * Mb, snapshot.Tree.LocalBytes);
        Assert.Equal(51 * Mb, snapshot.Tree.Children.Single(c => c.Name == "a").LocalBytes);
    }

    [Fact]
    public void Reparse_points_are_not_followed()
    {
        _env.LargeFiles.AddDirectory(Root)
            .AddDirectory(Root + @"\link", FileAttributes.ReparsePoint)
            .AddFile(Root + @"\link\hidden.iso", 900 * Mb)
            .AddFile(Root + @"\linkfile.bin", 800 * Mb, FileAttributes.ReparsePoint)
            .AddFile(Root + @"\real.iso", 100 * Mb);

        var snapshot = Scan(Small());

        Assert.DoesNotContain(Root + @"\link", _env.LargeFiles.Listed);
        Assert.Equal([100 * Mb], snapshot.TopFiles.Select(f => f.Size));
        Assert.Equal(2, snapshot.SkippedReparsePoints);
        Assert.Equal(100 * Mb, snapshot.TotalLocalBytes);
    }

    [Fact]
    public void Cloud_only_files_are_excluded_from_local_bytes_and_badged()
    {
        _env.LargeFiles.AddDirectory(Root)
            .AddFile(Root + @"\cloud.iso", 700 * Mb, RecallOnDataAccess)
            .AddFile(Root + @"\offline.iso", 300 * Mb, FileAttributes.Offline)
            .AddFile(Root + @"\local.iso", 100 * Mb);

        var snapshot = Scan(Small());

        Assert.Equal(100 * Mb, snapshot.TotalLocalBytes);
        Assert.Equal(100 * Mb, snapshot.Tree.LocalBytes);
        Assert.Equal(2, snapshot.CloudOnlyFiles);
        Assert.Equal(1000 * Mb, snapshot.CloudOnlyBytes);
        Assert.Equal([true, true, false], snapshot.TopFiles.Select(f => f.CloudOnly));
    }

    [Fact]
    public async Task Cloud_only_items_get_a_badge_and_are_excluded_from_the_plan()
    {
        _env.LargeFiles.AddDirectory(Root).AddFile(Root + @"\cloud.iso", 700 * Mb, RecallOnDataAccess).AddFile(Root + @"\local.iso", 100 * Mb);
        var module = NewModule();

        var scan = await module.ScanAsync(_env.CreateScanContext(), CancellationToken.None);
        var cloud = scan.Items.Single(i => i.Details!["path"].EndsWith("cloud.iso", StringComparison.Ordinal));
        Assert.Contains(LargeFilesModule.CloudOnlyBadge, cloud.Badges);
        Assert.Equal(0, cloud.EstimatedBytes);

        var plan = await module.PreviewAsync(scan, new Selection(scan.Items.Select(i => i.TargetId).ToArray(), new Dictionary<string, string>(), SelectionSource.Manual),
            _env.CreatePreviewContext(), CancellationToken.None);
        Assert.Single(plan.Changes);
        Assert.Equal(LargeFilesModule.SkippedCloudOnly, Assert.Single(plan.Excluded).ReasonCode);
    }

    [Fact]
    public void System_folders_are_aggregated_into_one_group_without_file_entries()
    {
        _env.LargeFiles.SystemFolderList.Add(@"C:\Windows");
        _env.LargeFiles.AddDirectory(@"C:\Windows").AddDirectory(@"C:\Windows\WinSxS")
            .AddFile(@"C:\Windows\pagefile.sys", 400 * Mb)
            .AddFile(@"C:\Windows\WinSxS\big.dll", 300 * Mb);
        _env.LargeFiles.AddDirectory(@"C:\Users").AddDirectory(Root).AddFile(Root + @"\mine.iso", 100 * Mb);

        var snapshot = Scan(new LargeFileScanOptions { Root = "C:\\", MinBytes = 10 * Mb });

        Assert.Equal(700 * Mb, snapshot.SystemFolders.LocalBytes);
        Assert.Equal(2, snapshot.SystemFolders.FileCount);
        Assert.Equal([Root + @"\mine.iso"], snapshot.TopFiles.Select(f => f.FullPath)); // 시스템 폴더 파일은 목록에 없다.
        Assert.DoesNotContain(snapshot.Tree.Children, c => c.Name == "Windows");
        Assert.Equal(100 * Mb, snapshot.Tree.LocalBytes);
    }

    [Fact]
    public void Partial_results_are_sent_every_500ms_and_the_scan_can_be_cancelled()
    {
        _env.LargeFiles.AddDirectory(Root);
        for (var i = 0; i < 6; i++)
            _env.LargeFiles.AddDirectory(Root + @"\d" + i).AddFile(Root + @"\d" + i + @"\f.iso", 20 * Mb);
        _env.LargeFiles.OnList = () => _env.Clock.Advance(TimeSpan.FromMilliseconds(300));

        var partials = new List<LargeFileSnapshot>();
        var snapshot = Scan(Small(), new CollectingProgress(partials.Add));

        Assert.True(partials.Count is >= 3 and <= 4, $"부분 결과 {partials.Count}개"); // 300ms 간격 7번 열거 → 500ms 이상 지날 때마다
        Assert.All(partials, p => Assert.False(p.IsFinal));
        Assert.True(snapshot.IsFinal);

        using var cts = new CancellationTokenSource();
        _env.LargeFiles.OnList = cts.Cancel;
        var cancelled = Scan(Small(), null, cts.Token);
        Assert.True(cancelled.Cancelled);
        Assert.False(cancelled.IsFinal);
    }

    [Fact]
    public void Access_denied_folders_are_skipped_and_counted()
    {
        _env.LargeFiles.AddDirectory(Root).AddDirectory(Root + @"\locked").Deny(Root + @"\locked");

        var snapshot = Scan(Small());

        Assert.Equal(1, snapshot.SkippedAccessDenied);
    }

    // ---- 적용 ----

    private async Task<(LargeFilesModule Module, ChangeSet Plan, ScanResult Scan)> PlanAllAsync()
    {
        var module = NewModule();
        var scan = await module.ScanAsync(_env.CreateScanContext(), CancellationToken.None);
        var plan = await module.PreviewAsync(scan,
            new Selection(scan.Items.Select(i => i.TargetId).ToArray(), new Dictionary<string, string>(), SelectionSource.Manual),
            _env.CreatePreviewContext(), CancellationToken.None);
        return (module, plan, scan);
    }

    [Fact]
    public async Task Apply_moves_the_file_to_the_recycle_bin_and_verifies()
    {
        _env.LargeFiles.AddDirectory(Root).AddFile(Root + @"\big.iso", 100 * Mb);
        var (module, plan, _) = await PlanAllAsync();
        var ctx = _env.CreateMutationContext();
        var change = Assert.Single(plan.Changes);

        var before = await module.CaptureAsync(change, ctx, CancellationToken.None);
        var applied = await module.ApplyAsync(change, ctx, CancellationToken.None);
        var verified = await module.VerifyAsync(change, before, ctx, CancellationToken.None);

        Assert.True(applied.Success);
        Assert.Equal([Root + @"\big.iso"], _env.RecycleBin.Moved);
        Assert.Equal(VerifyStatus.Matched, verified.Status);
        Assert.StartsWith(@"C:\$Recycle.Bin", module.Recycled.Items[Root + @"\big.iso"], StringComparison.Ordinal);
        Assert.True((await module.ApplyAsync(change, ctx, CancellationToken.None)).Success, "이미 옮긴 파일의 재적용은 성공(멱등)");
        Assert.Single(_env.RecycleBin.Moved);
        Assert.Equal(RollbackStatus.NotRollbackable,
            (await module.RollbackAsync(default!, ctx, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task Apply_returns_target_changed_when_size_or_mtime_changed_since_scan()
    {
        _env.LargeFiles.AddDirectory(Root).AddFile(Root + @"\a.iso", 100 * Mb).AddFile(Root + @"\b.iso", 90 * Mb);
        var (module, plan, _) = await PlanAllAsync();
        _env.LargeFiles.Change(Root + @"\a.iso", 101 * Mb); // 크기 변경
        _env.LargeFiles.Change(Root + @"\b.iso", 90 * Mb, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc)); // 수정 시각 변경
        var ctx = _env.CreateMutationContext();

        foreach (var change in plan.Changes)
        {
            var applied = await module.ApplyAsync(change, ctx, CancellationToken.None);
            Assert.False(applied.Success);
            Assert.Equal(ErrorCodes.TargetChanged, applied.Error!.Code);
        }

        Assert.Empty(_env.RecycleBin.Moved);
    }

    [Fact]
    public async Task Apply_returns_target_gone_when_the_file_disappeared()
    {
        _env.LargeFiles.AddDirectory(Root).AddFile(Root + @"\a.iso", 100 * Mb);
        var (module, plan, _) = await PlanAllAsync();
        _env.LargeFiles.Remove(Root + @"\a.iso");

        var applied = await module.ApplyAsync(plan.Changes[0], _env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ErrorCodes.TargetGone, applied.Error!.Code);
    }

    [Fact]
    public async Task Nuke_on_delete_removable_and_network_volumes_are_not_recyclable()
    {
        _env.LargeFiles.SetVolume(@"D:\", VolumeKind.Fixed, nukeOnDelete: true).SetVolume(@"E:\", VolumeKind.Removable).SetVolume(@"\\srv\share\", VolumeKind.Network);
        _env.LargeFiles.AddDirectory(@"D:\data").AddFile(@"D:\data\a.iso", 100 * Mb);
        _env.LargeFiles.AddDirectory(@"E:\usb").AddFile(@"E:\usb\b.iso", 100 * Mb);
        _env.LargeFiles.AddDirectory(@"C:\ok").AddFile(@"C:\ok\c.iso", 100 * Mb);
        var module = new LargeFilesModule { Options = new LargeFileScanOptions { Root = "", MinBytes = 10 * Mb } };
        var scans = new List<ScanResult>();
        foreach (var root in new[] { @"D:\data", @"E:\usb", @"C:\ok" })
        {
            var m = new LargeFilesModule { Options = new LargeFileScanOptions { Root = root, MinBytes = 10 * Mb } };
            scans.Add(await m.ScanAsync(_env.CreateScanContext(), CancellationToken.None));
        }

        Assert.Contains(LargeFilesModule.NotRecyclableBadge, scans[0].Items.Single().Badges);
        Assert.Contains(LargeFilesModule.NotRecyclableBadge, scans[1].Items.Single().Badges);
        Assert.DoesNotContain(LargeFilesModule.NotRecyclableBadge, scans[2].Items.Single().Badges);

        // 계획에 들어오지 않는다.
        var plan = await module.PreviewAsync(scans[0], new Selection([scans[0].Items.Single().TargetId], new Dictionary<string, string>(), SelectionSource.Manual),
            _env.CreatePreviewContext(), CancellationToken.None);
        Assert.Empty(plan.Changes);
        Assert.Equal(LargeFilesModule.SkippedNotRecyclable, Assert.Single(plan.Excluded).ReasonCode);

        // 위조된 계획이 와도 적용 단계가 다시 막는다. 영구 삭제로 대체하지 않는다.
        var forged = new PlannedChange("i-0001", "F-14", LargeFilesModule.RecycleOperation, scans[0].Items.Single().Target, null, null,
            ChangeScope.User, RiskLevel.Low, RollbackKind.None, PolicyDecision.Allowed, "x", new Dictionary<string, string>
            {
                ["path"] = @"D:\data\a.iso",
                ["size"] = (100 * Mb).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["lastWriteTicks"] = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
        var applied = await module.ApplyAsync(forged, _env.CreateMutationContext(), CancellationToken.None);
        Assert.False(applied.Success);
        Assert.Equal(ErrorCodes.Precondition, applied.Error!.Code);
        Assert.Empty(_env.RecycleBin.Moved);
    }

    [Fact]
    public async Task Permanent_delete_prompt_is_aborted_and_reported()
    {
        _env.LargeFiles.AddDirectory(Root).AddFile(Root + @"\a.iso", 100 * Mb);
        var (module, plan, _) = await PlanAllAsync();
        _env.RecycleBin.AbortAsPermanentDelete = true;

        var applied = await module.ApplyAsync(plan.Changes[0], _env.CreateMutationContext(), CancellationToken.None);

        Assert.False(applied.Success);
        Assert.Equal(LargeFilesModule.PermanentDeleteAborted, applied.Error!.DetailCode);
        Assert.NotNull(_env.LargeFiles.Probe(Root + @"\a.iso"));
    }

    [Fact]
    public async Task Apply_is_refused_outside_the_ui_host()
    {
        _env.LargeFiles.AddDirectory(Root).AddFile(Root + @"\a.iso", 100 * Mb);
        var (module, plan, _) = await PlanAllAsync();
        _env.Host = HostKind.Scheduled;

        var applied = await module.ApplyAsync(plan.Changes[0], _env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ErrorCodes.NotPermittedInHost, applied.Error!.Code);
        Assert.Empty(_env.RecycleBin.Moved);
    }

    [Fact]
    public async Task Session_history_records_counts_and_bytes_but_no_file_paths()
    {
        _env.LargeFiles.AddDirectory(Root).AddFile(Root + @"\secret-holiday-video.mkv", 100 * Mb).AddFile(Root + @"\other.iso", 60 * Mb);
        var (module, plan, _) = await PlanAllAsync();
        var store = new HistoryStore(_historyRoot);
        var sessions = new ModuleSessionService(store, SessionScope.User, id => { _env.SessionId = id; return _env.CreateMutationContext(); }, "9.9.9");

        var (_, result) = await sessions.ApplyAsync(module, plan.Changes, plan.PlanHash, "sess-lf", SessionTrigger.Manual, CancellationToken.None);

        Assert.All(result.Items, r => Assert.Equal(ItemState.Verified, r.State));
        var sessionFile = Assert.Single(store.ListSessionFiles());
        var record = store.ReadSession(sessionFile);
        Assert.All(record.Items, i => Assert.Equal(TargetType.FileSet, i.Target.Type));
        Assert.Equal(160 * Mb, record.Items.Sum(i => i.Before!.TotalBytes!.Value));
        Assert.All(record.Items, i => Assert.Equal(0, i.After!.FileCount));

        // 디스크에 쓰인 세션 JSON·저널 어디에도 경로·파일 이름이 없다.
        var text = File.ReadAllText(sessionFile) + File.ReadAllText(store.JournalPath("sess-lf"));
        foreach (var leak in new[] { "secret-holiday-video", "other.iso", @"C:\\Users", "tester", ".mkv" })
            Assert.DoesNotContain(leak, text, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class CollectingProgress(Action<LargeFileSnapshot> onReport) : IProgress<LargeFileSnapshot>
    {
        public void Report(LargeFileSnapshot value) => onReport(value);
    }
}

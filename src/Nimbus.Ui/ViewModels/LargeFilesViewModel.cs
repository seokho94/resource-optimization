using System.IO;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Nimbus.Core.Platform;
using Nimbus.Modules.LargeFiles;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;

namespace Nimbus.Ui.ViewModels;

public enum LargeFileColumn { Name, Path, Size, Modified, Type }

public enum LastUsedFilter { Any, Over30Days, Over90Days, OverYear }

/// <summary>표의 한 줄. 담기(<see cref="IsQueued"/>)는 보호·온라인 전용이 아닐 때만 켜진다.</summary>
public sealed class LargeFileRowViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly Action<LargeFileRowViewModel> _queueChanged;
    private bool _isQueued;
    private double _ratio;

    public LargeFileRowViewModel(LargeFileInfo file, bool isProtected, LocalizationService localization, Action<LargeFileRowViewModel> queueChanged)
    {
        File = file;
        IsProtected = isProtected;
        _localization = localization;
        _queueChanged = queueChanged;
        _localization.PropertyChanged += OnLocalizationChanged;
    }

    public LargeFileInfo File { get; }

    public string Name => System.IO.Path.GetFileName(File.FullPath);

    public string Path => File.FullPath;

    public long Size => File.Size;

    public FileTypeGroup Group => File.Group;

    public bool IsProtected { get; }

    public bool IsCloudOnly => File.CloudOnly;

    /// <summary>담을 수 있는 행(보호 경로·온라인 전용은 아니다).</summary>
    public bool CanQueue => !IsProtected && !IsCloudOnly;

    /// <summary>크기 열 비율 막대(0~1). 현재 목록의 가장 큰 파일 대비.</summary>
    public double Ratio
    {
        get => _ratio;
        internal set => SetProperty(ref _ratio, value);
    }

    public string SizeText => LargeFilesViewModel.FormatBytes(File.Size, _localization.Culture);

    public string ModifiedText => File.LastWriteUtc.ToLocalTime().ToString("d", _localization.Culture);

    public string GroupText => _localization["LF_Group_" + File.Group];

    /// <summary>제외·보호 사유 한 줄. 담을 수 있으면 빈 문자열.</summary>
    public string StatusText => IsCloudOnly ? _localization["LF_CloudOnly"] : IsProtected ? _localization["LF_Protected"] : string.Empty;

    public bool HasStatus => StatusText.Length > 0;

    public bool IsQueued
    {
        get => _isQueued;
        set
        {
            if (value && !CanQueue)
            {
                OnPropertyChanged(); // 체크박스를 되돌린다.
                return;
            }

            if (SetProperty(ref _isQueued, value))
                _queueChanged(this);
        }
    }

    internal void SetQueuedSilently(bool queued)
    {
        if (_isQueued != queued)
        {
            _isQueued = queued;
            OnPropertyChanged(nameof(IsQueued));
        }
    }

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(string.Empty);
}

/// <summary>정리 목록 한 줄. [빼기]만 있다.</summary>
public sealed class QueueItemViewModel(LargeFileRowViewModel row, Action<LargeFileRowViewModel> remove)
{
    public LargeFileRowViewModel Row { get; } = row;

    public string Name => Row.Name;

    public string SizeText => Row.SizeText;

    public ICommand RemoveCommand { get; } = new RelayCommand(() => remove(row));
}

/// <summary>범례 한 칸 = 형식 필터. 색과 함께 글자 라벨을 쓴다.</summary>
public sealed class LegendItemViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _isActive;

    public LegendItemViewModel(FileTypeGroup group, LocalizationService localization, Action<FileTypeGroup> toggle)
    {
        Group = group;
        _localization = localization;
        ToggleCommand = new RelayCommand(() => toggle(Group));
        _localization.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Text));
    }

    public FileTypeGroup Group { get; }

    public string Text => _localization["LF_Group_" + Group];

    public string Color => LargeFilesViewModel.ColorOf(Group);

    public bool IsActive
    {
        get => _isActive;
        internal set => SetProperty(ref _isActive, value);
    }

    public ICommand ToggleCommand { get; }
}

/// <summary>트리맵 타일(보조). 선택·들어가기 모두 명령이라 키보드로도 쓸 수 있다.</summary>
public sealed class TreemapTileViewModel(TreemapTile tile, string label, string accessibleName, string color, ICommand select, ICommand drill) : ObservableObject
{
    private bool _isSelected;

    public TreemapTile Tile { get; } = tile;

    public string Label { get; } = label;

    public string AccessibleName { get; } = accessibleName;

    public string Color { get; } = color;

    public double Left => Tile.Bounds.X;

    public double Top => Tile.Bounds.Y;

    public double Width => Math.Max(0, Tile.Bounds.Width);

    public double Height => Math.Max(0, Tile.Bounds.Height);

    public bool IsOther => Tile.IsOther;

    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }

    public ICommand SelectCommand { get; } = select;

    public ICommand DrillCommand { get; } = drill;
}

public sealed record BreadcrumbItem(string Name, FolderNode Node, ICommand NavigateCommand);

public sealed record SizeOption(long Bytes, string Text);

/// <summary>
/// S-15 대용량 파일 탐색. 표가 주 작업 공간이고 트리맵은 보조(끌 수 있음)다. 행을 '담기'하면 하단 정리 목록에 쌓이고,
/// 실행하면 휴지통으로만 옮긴다. 영구 삭제 명령은 없다(Architecture 테스트가 이 파일과 XAML을 검사한다).
/// </summary>
public sealed class LargeFilesViewModel : ObservableObject
{
    public const double TreemapWidth = 360;
    public const double TreemapHeight = 240;
    private const int TopFolderCount = 5;

    private static readonly long[] MinSizes = [100L << 20, 500L << 20, 1L << 30, 5L << 30];

    private readonly LocalizationService _localization;
    private readonly ILargeFilesService _service;
    private readonly Func<DateTime> _utcNow;
    private readonly List<LargeFileRowViewModel> _allRows = [];
    private readonly List<LargeFileRowViewModel> _queue = [];
    private readonly List<LargeFileRowViewModel> _lastMovedRows = [];
    private readonly HashSet<FileTypeGroup> _activeGroups = [];
    private CancellationTokenSource? _cts;
    private LargeFileSnapshot? _snapshot;
    private FolderNode? _currentFolder;
    private LargeFileRowViewModel? _selectedRow;
    private string _targetPath;
    private long _minBytes = LargeFileScanOptions.DefaultMinBytes;
    private LastUsedFilter _lastUsed;
    private LargeFileColumn _sortColumn = LargeFileColumn.Size;
    private bool _sortDescending = true;
    private bool _isScanning;
    private bool _isBusy;
    private bool _hasScanned;
    private bool _isTreemapVisible = true;
    private bool _showUnshownDetail;
    private int _foldersChecked;
    private string _messageText = string.Empty;
    private IReadOnlyList<RecycleOutcome> _lastMoved = [];
    private long _lastMovedBytes;

    public LargeFilesViewModel(LocalizationService localization, ILargeFilesService service, Func<DateTime>? utcNow = null)
    {
        _localization = localization;
        _service = service;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _targetPath = service.DefaultRoot;
        Legend = [.. Enum.GetValues<FileTypeGroup>().Select(g => new LegendItemViewModel(g, localization, ToggleGroup))];
        MinSizeOptions = [.. MinSizes.Select(b => new SizeOption(b, FormatBytes(b, localization.Culture)))];
        LastUsedOptions =
        [
            new(localization, "LF_LastUsed_Any", LastUsedFilter.Any),
            new(localization, "LF_LastUsed_30", LastUsedFilter.Over30Days),
            new(localization, "LF_LastUsed_90", LastUsedFilter.Over90Days),
            new(localization, "LF_LastUsed_365", LastUsedFilter.OverYear),
        ];

        ScanCommand = new RelayCommand(() => _ = ScanAsync(), () => !IsScanning && !IsBusy);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsScanning);
        SortCommand = new RelayCommand<string>(SortBy);
        ToggleTreemapCommand = new RelayCommand(() => IsTreemapVisible = !IsTreemapVisible);
        ToggleUnshownDetailCommand = new RelayCommand(() => ShowUnshownDetail = !ShowUnshownDetail);
        ClearFilterCommand = new RelayCommand(() => SetGroupFilter(null));
        RecycleCommand = new RelayCommand(() => _ = RecycleAsync(), () => CanRecycle);
        OpenInExplorerCommand = new RelayCommand(OpenInExplorer, () => (SelectedRow ?? _queue.FirstOrDefault()) is not null);
        UndoCommand = new RelayCommand(() => _ = UndoAsync(), () => HasRecentlyMoved && !IsBusy);
        OpenRecycleBinCommand = new RelayCommand(_service.OpenRecycleBin);
        _localization.PropertyChanged += (_, _) => RefreshAll();
    }

    // ---- 머리·필터 ----

    public string TargetPath
    {
        get => _targetPath;
        set => SetProperty(ref _targetPath, value);
    }

    public IReadOnlyList<SizeOption> MinSizeOptions { get; }

    public SizeOption SelectedMinSize
    {
        get => MinSizeOptions.First(o => o.Bytes == _minBytes);
        set
        {
            if (value is not null && SetProperty(ref _minBytes, value.Bytes))
            {
                OnPropertyChanged();
                RebuildRows();
            }
        }
    }

    public IReadOnlyList<LocalizedOption<LastUsedFilter>> LastUsedOptions { get; }

    public LocalizedOption<LastUsedFilter> SelectedLastUsed
    {
        get => LastUsedOptions.First(o => o.Value == _lastUsed);
        set
        {
            if (value is not null && SetProperty(ref _lastUsed, value.Value))
            {
                OnPropertyChanged();
                RebuildRows();
            }
        }
    }

    /// <summary>범례 7칸 = 형식 필터.</summary>
    public IReadOnlyList<LegendItemViewModel> Legend { get; }

    public ICommand ScanCommand { get; }

    public ICommand CancelCommand { get; }

    public ICommand ClearFilterCommand { get; }

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetProperty(ref _isScanning, value))
            {
                RaiseCommands();
                OnPropertyChanged(nameof(ProgressText));
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
                RaiseCommands();
        }
    }

    /// <summary>진행 중에는 '폴더 n개 확인'.</summary>
    public string ProgressText => IsScanning ? Format("LF_Progress", _foldersChecked) : string.Empty;

    /// <summary>머리 문장: 'n MB 이상 파일 n개 · 합계 n'. 결과가 없으면 빈 상태 문구.</summary>
    public string SummaryText => !_hasScanned
        ? _localization["LF_NotScanned"]
        : Rows.Count == 0
            ? Format("LF_Empty", SelectedMinSize.Text)
            : Format("LF_Summary", SelectedMinSize.Text, Rows.Count, FormatBytes(Rows.Sum(r => r.Size)));

    // ---- 표(주) ----

    public ObservableCollection<LargeFileRowViewModel> Rows { get; } = [];

    public ICommand SortCommand { get; }

    public LargeFileColumn SortColumn => _sortColumn;

    public bool SortDescending => _sortDescending;

    public LargeFileRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (SetProperty(ref _selectedRow, value))
            {
                SyncTilesToSelection();
                RaiseCommands();
            }
        }
    }

    /// <summary>선택한 행을 키보드(스페이스)로 담거나 뺀다.</summary>
    public void ToggleQueue(LargeFileRowViewModel row) => row.IsQueued = !row.IsQueued;

    // ---- 표시되지 않은 공간 ----

    public bool HasUnshown => UnshownBytes > 0 || (_snapshot?.SkippedAccessDenied ?? 0) > 0;

    public long UnshownBytes => _snapshot is null ? 0 : _snapshot.CloudOnlyBytes + _snapshot.SystemFolders.LocalBytes;

    public string UnshownText => Format("LF_Unshown", FormatBytes(UnshownBytes));

    public string UnshownDetailText => _snapshot is null
        ? string.Empty
        : Format("LF_UnshownDetail", _snapshot.SkippedAccessDenied, _snapshot.CloudOnlyFiles, FormatBytes(_snapshot.SystemFolders.LocalBytes));

    public bool ShowUnshownDetail
    {
        get => _showUnshownDetail;
        private set => SetProperty(ref _showUnshownDetail, value);
    }

    public ICommand ToggleUnshownDetailCommand { get; }

    // ---- 트리맵(보조) ----

    public bool IsTreemapVisible
    {
        get => _isTreemapVisible;
        set
        {
            if (SetProperty(ref _isTreemapVisible, value))
                OnPropertyChanged(nameof(TreemapToggleText));
        }
    }

    public ICommand ToggleTreemapCommand { get; }

    public string TreemapToggleText => _localization[IsTreemapVisible ? "LF_HideTreemap" : "LF_ShowTreemap"];

    public ObservableCollection<TreemapTileViewModel> Tiles { get; } = [];

    public ObservableCollection<BreadcrumbItem> Breadcrumbs { get; } = [];

    /// <summary>트리맵의 텍스트 대체: 현재 폴더의 큰 폴더 상위 5개 한 줄.</summary>
    public string TopFoldersText { get; private set; } = string.Empty;

    public void DrillInto(FolderNode node)
    {
        _currentFolder = node;
        RebuildTreemap();
    }

    // ---- 정리 목록(담기 → 검토 → 휴지통) ----

    public ObservableCollection<QueueItemViewModel> Queue { get; } = [];

    public long QueuedBytes => _queue.Sum(r => r.Size);

    public string QueueSummaryText => Format("LF_QueueSummary", _queue.Count, FormatBytes(QueuedBytes));

    public string UntouchedNoticeText => _localization["LF_NothingDeleted"];

    public string RecycleButtonText => Format("LF_RecycleButton", FormatBytes(QueuedBytes));

    /// <summary>휴지통이 꺼진 볼륨의 파일이 담겨 있으면 그 사유. 없으면 빈 문자열.</summary>
    public string RecycleDisabledReason =>
        _queue.Any(r => !_service.GetVolume(r.Path).CanRecycle) ? _localization["LF_RecycleDisabled"] : string.Empty;

    public bool HasRecycleDisabledReason => RecycleDisabledReason.Length > 0;

    public bool CanRecycle => _queue.Count > 0 && !IsBusy && !IsScanning && !HasRecycleDisabledReason;

    public ICommand RecycleCommand { get; }

    public ICommand OpenInExplorerCommand { get; }

    // ---- 실행 후 ----

    public bool HasRecentlyMoved => _lastMovedRows.Count > 0;

    public string MovedText => Format("LF_Moved", _lastMovedRows.Count, FormatBytes(_lastMovedBytes));

    public string MovedNoticeText => _localization["LF_AfterMoveNotice"];

    public string MessageText
    {
        get => _messageText;
        private set => SetProperty(ref _messageText, value);
    }

    public ICommand UndoCommand { get; }

    public ICommand OpenRecycleBinCommand { get; }

    // ---- 탐색 ----

    public async Task ScanAsync()
    {
        if (IsScanning)
            return;

        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        IsScanning = true;
        _foldersChecked = 0;
        MessageText = string.Empty;
        try
        {
            var options = new LargeFileScanOptions
            {
                Root = string.IsNullOrWhiteSpace(TargetPath) ? null : TargetPath.Trim(),
                MinBytes = _minBytes,
            };
            var progress = new Progress<LargeFileSnapshot>(s =>
            {
                if (!ct.IsCancellationRequested && IsScanning)
                    ApplySnapshot(s);
            });
            var snapshot = await _service.ScanAsync(options, progress, ct).ConfigureAwait(true);
            ApplySnapshot(snapshot);
            if (snapshot.Cancelled)
                MessageText = _localization["LF_Cancelled"];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            MessageText = _localization["LF_ScanFailed"];
        }
        finally
        {
            IsScanning = false;
            OnPropertyChanged(nameof(SummaryText));
        }
    }

    private void ApplySnapshot(LargeFileSnapshot snapshot)
    {
        _snapshot = snapshot;
        _hasScanned = true;
        _foldersChecked = snapshot.FoldersScanned;
        _currentFolder = snapshot.Tree;

        var queued = _queue.Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _allRows.Clear();
        _queue.Clear();
        foreach (var file in snapshot.TopFiles)
        {
            var row = new LargeFileRowViewModel(file, _service.IsProtected(file.FullPath), _localization, OnQueueChanged);
            _allRows.Add(row);
            if (queued.Contains(file.FullPath) && row.CanQueue)
            {
                row.SetQueuedSilently(true);
                _queue.Add(row);
            }
        }

        RebuildQueue();
        RebuildRows();
        OnPropertyChanged(nameof(ProgressText));
        foreach (var name in new[] { nameof(HasUnshown), nameof(UnshownBytes), nameof(UnshownText), nameof(UnshownDetailText) })
            OnPropertyChanged(name);
    }

    // ---- 행·정렬·필터 ----

    private void SortBy(string? column)
    {
        if (!Enum.TryParse<LargeFileColumn>(column, out var c))
            return;
        if (c == _sortColumn)
        {
            _sortDescending = !_sortDescending;
        }
        else
        {
            _sortColumn = c;
            _sortDescending = c is LargeFileColumn.Size or LargeFileColumn.Modified; // 크기·날짜는 큰/최근 것부터
        }

        OnPropertyChanged(nameof(SortColumn));
        OnPropertyChanged(nameof(SortDescending));
        RebuildRows();
    }

    private void ToggleGroup(FileTypeGroup group)
    {
        if (!_activeGroups.Remove(group))
            _activeGroups.Add(group);
        FiltersChanged();
    }

    private void SetGroupFilter(FileTypeGroup? group)
    {
        _activeGroups.Clear();
        if (group is { } g)
            _activeGroups.Add(g);
        FiltersChanged();
    }

    private void FiltersChanged()
    {
        foreach (var item in Legend)
            item.IsActive = _activeGroups.Contains(item.Group);
        RebuildRows();
    }

    private void RebuildRows()
    {
        var now = _utcNow();
        DateTime? cutoff = _lastUsed switch
        {
            LastUsedFilter.Over30Days => now.AddDays(-30),
            LastUsedFilter.Over90Days => now.AddDays(-90),
            LastUsedFilter.OverYear => now.AddYears(-1),
            _ => null,
        };
        var filtered = _allRows.Where(r => r.Size >= _minBytes
            && (_activeGroups.Count == 0 || _activeGroups.Contains(r.Group))
            && (cutoff is null || r.File.LastWriteUtc <= cutoff));
        IOrderedEnumerable<LargeFileRowViewModel> ordered = _sortColumn switch
        {
            LargeFileColumn.Name => Order(filtered, r => r.Name),
            LargeFileColumn.Path => Order(filtered, r => r.Path),
            LargeFileColumn.Modified => Order(filtered, r => r.File.LastWriteUtc),
            LargeFileColumn.Type => Order(filtered, r => r.GroupText),
            _ => Order(filtered, r => r.Size),
        };
        var list = ordered.ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase).ToList();
        var max = list.Count == 0 ? 0 : list.Max(r => r.Size);
        foreach (var r in list)
            r.Ratio = max == 0 ? 0 : (double)r.Size / max;

        var keep = _selectedRow is not null && list.Contains(_selectedRow) ? _selectedRow : null;
        Rows.Clear();
        foreach (var r in list)
            Rows.Add(r);
        SelectedRow = keep;
        OnPropertyChanged(nameof(SummaryText));
        RebuildTreemap();
    }

    private IOrderedEnumerable<LargeFileRowViewModel> Order<TKey>(IEnumerable<LargeFileRowViewModel> rows, Func<LargeFileRowViewModel, TKey> key) =>
        _sortDescending ? rows.OrderByDescending(key) : rows.OrderBy(key);

    // ---- 트리맵 ----

    private void RebuildTreemap()
    {
        Tiles.Clear();
        Breadcrumbs.Clear();
        TopFoldersText = string.Empty;
        if (_snapshot is null || _currentFolder is null)
        {
            OnPropertyChanged(nameof(TopFoldersText));
            return;
        }

        foreach (var crumb in PathTo(_snapshot.Tree, _currentFolder) ?? [_snapshot.Tree])
            Breadcrumbs.Add(new BreadcrumbItem(crumb.Name, crumb, new RelayCommand(() => DrillInto(crumb))));

        var folder = _currentFolder;
        var inputs = folder.Children.Select(c => new TreemapInput(c.Path, c.Name, c.LocalBytes, c)).ToList();
        var ownBytes = folder.LocalBytes - folder.Children.Sum(c => c.LocalBytes);
        if (ownBytes > 0)
            inputs.Add(new TreemapInput(folder.Path + "\\<files>", _localization["LF_OwnFiles"], ownBytes));

        foreach (var tile in TreemapLayout.Compute(inputs, TreemapWidth, TreemapHeight))
        {
            var node = tile.Tag as FolderNode;
            var group = node is null ? FileTypeGroup.Other : DominantGroup(node);
            var label = tile.IsOther ? Format("LF_OtherTiles", tile.OtherCount) : tile.Label;
            var size = FormatBytes(tile.Value);
            var groupText = _localization["LF_Group_" + group];
            Tiles.Add(new TreemapTileViewModel(tile, $"{label}\n{size} · {groupText}", $"{label}, {size}, {groupText}", ColorOf(group),
                new RelayCommand(() => SelectTile(tile)),
                new RelayCommand(() =>
                {
                    if (node is not null)
                        DrillInto(node);
                })));
        }

        var top = folder.Children.OrderByDescending(c => c.LocalBytes).Take(TopFolderCount)
            .Select(c => $"{c.Name} {FormatBytes(c.LocalBytes)}").ToList();
        TopFoldersText = top.Count == 0 ? _localization["LF_NoFolders"] : Format("LF_TopFolders", string.Join(" · ", top));
        OnPropertyChanged(nameof(TopFoldersText));
        SyncTilesToSelection();
    }

    private FileTypeGroup DominantGroup(FolderNode node) =>
        _allRows.Where(r => IsInside(r.Path, node.Path)).OrderByDescending(r => r.Size).Select(r => (FileTypeGroup?)r.Group).FirstOrDefault()
        ?? FileTypeGroup.Other;

    /// <summary>타일을 고르면 표가 그 폴더 안의 가장 큰 파일 행을 고른다(표와 양방향 연동).</summary>
    private void SelectTile(TreemapTile tile)
    {
        if (tile.Tag is not FolderNode node)
            return;
        var row = Rows.Where(r => IsInside(r.Path, node.Path)).OrderByDescending(r => r.Size).FirstOrDefault();
        if (row is not null)
            SelectedRow = row;
    }

    private void SyncTilesToSelection()
    {
        foreach (var tile in Tiles)
            tile.IsSelected = _selectedRow is not null && tile.Tile.Tag is FolderNode node && IsInside(_selectedRow.Path, node.Path);
    }

    private static List<FolderNode>? PathTo(FolderNode from, FolderNode target)
    {
        if (ReferenceEquals(from, target) || from.Path.Equals(target.Path, StringComparison.OrdinalIgnoreCase))
            return [from];
        foreach (var child in from.Children)
        {
            if (PathTo(child, target) is { } rest)
            {
                rest.Insert(0, from);
                return rest;
            }
        }

        return null;
    }

    private static bool IsInside(string path, string folder) =>
        path.StartsWith(folder.EndsWith('\\') ? folder : folder + "\\", StringComparison.OrdinalIgnoreCase);

    // ---- 담기 · 실행 ----

    private void OnQueueChanged(LargeFileRowViewModel row)
    {
        if (row.IsQueued)
        {
            if (!_queue.Contains(row))
                _queue.Add(row);
        }
        else
        {
            _queue.Remove(row);
        }

        RebuildQueue();
    }

    private void RebuildQueue()
    {
        Queue.Clear();
        foreach (var r in _queue)
            Queue.Add(new QueueItemViewModel(r, x => x.IsQueued = false));
        foreach (var name in new[]
        {
            nameof(QueuedBytes), nameof(QueueSummaryText), nameof(RecycleButtonText), nameof(RecycleDisabledReason),
            nameof(HasRecycleDisabledReason), nameof(CanRecycle),
        })
            OnPropertyChanged(name);
        RaiseCommands();
    }

    private async Task RecycleAsync()
    {
        if (!CanRecycle)
            return;
        IsBusy = true;
        try
        {
            var rows = _queue.ToList();
            var outcomes = await _service.MoveToRecycleBinAsync([.. rows.Select(r => r.File)], CancellationToken.None).ConfigureAwait(true);
            var moved = outcomes.Where(o => o.Status == RecycleStatus.Moved).ToList();
            var movedPaths = moved.Select(o => o.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var movedRows = rows.Where(r => movedPaths.Contains(r.Path)).ToList();

            foreach (var r in movedRows)
            {
                _allRows.Remove(r);
                _queue.Remove(r);
                r.SetQueuedSilently(false);
            }

            _lastMoved = moved;
            _lastMovedRows.Clear();
            _lastMovedRows.AddRange(movedRows);
            _lastMovedBytes = movedRows.Sum(r => r.Size);
            var failed = rows.Count - movedRows.Count;
            MessageText = failed > 0 ? Format("LF_MoveFailed", failed) : string.Empty;
            RebuildQueue();
            RebuildRows();
            RaiseMovedChanged();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task UndoAsync()
    {
        IsBusy = true;
        try
        {
            var restored = await _service.RestoreAsync(_lastMoved, CancellationToken.None).ConfigureAwait(true);
            var back = restored.ToHashSet(StringComparer.OrdinalIgnoreCase);
            _allRows.AddRange(_lastMovedRows.Where(r => back.Contains(r.Path)));
            // 못 되돌린 파일은 휴지통에 남아 있다. '휴지통 열기'로 직접 복원한다.
            _lastMovedRows.RemoveAll(r => back.Contains(r.Path));
            _lastMoved = [.. _lastMoved.Where(m => !back.Contains(m.Path))];
            _lastMovedBytes = _lastMovedRows.Sum(r => r.Size);
            MessageText = Format("LF_Restored", restored.Count);
            RebuildRows();
            RaiseMovedChanged();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OpenInExplorer()
    {
        var row = SelectedRow ?? _queue.FirstOrDefault();
        if (row is not null)
            _service.OpenInExplorer(row.Path);
    }

    private void RaiseMovedChanged()
    {
        OnPropertyChanged(nameof(HasRecentlyMoved));
        OnPropertyChanged(nameof(MovedText));
        RaiseCommands();
    }

    private void RaiseCommands()
    {
        ((RelayCommand)ScanCommand).RaiseCanExecuteChanged();
        ((RelayCommand)CancelCommand).RaiseCanExecuteChanged();
        ((RelayCommand)RecycleCommand).RaiseCanExecuteChanged();
        ((RelayCommand)OpenInExplorerCommand).RaiseCanExecuteChanged();
        ((RelayCommand)UndoCommand).RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanRecycle));
    }

    private void RefreshAll()
    {
        OnPropertyChanged(string.Empty);
        RebuildTreemap();
    }

    // ---- 서식 ----

    internal static string ColorOf(FileTypeGroup group) => group switch
    {
        FileTypeGroup.Video => "#7B93B8",
        FileTypeGroup.Audio => "#9B86B4",
        FileTypeGroup.Image => "#7FAE9A",
        FileTypeGroup.Archive => "#B89A72",
        FileTypeGroup.DiskImage => "#B58585",
        FileTypeGroup.Document => "#8DA56B",
        _ => "#9A9A9A",
    };

    private string Format(string key, params object[] args) =>
        string.Format(_localization.Culture, _localization[key], args);

    private string FormatBytes(long bytes) => FormatBytes(bytes, _localization.Culture);

    internal static string FormatBytes(long bytes, CultureInfo culture)
    {
        double gb = bytes / (1024.0 * 1024 * 1024);
        return gb >= 1
            ? gb.ToString("0.#", culture) + " GB"
            : (bytes / (1024.0 * 1024)).ToString("0", culture) + " MB";
    }
}

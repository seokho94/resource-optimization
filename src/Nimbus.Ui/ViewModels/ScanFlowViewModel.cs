using System.Windows.Input;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Health;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.ViewModels;

public enum ScanFlowStage
{
    Idle,

    /// <summary>S-03 스캔 진행.</summary>
    Scanning,

    /// <summary>S-04 스캔 결과(항목 선택).</summary>
    Results,

    /// <summary>S-05 미리보기·적용 확인.</summary>
    Preview,

    /// <summary>S-05 적용 진행.</summary>
    Applying,

    /// <summary>S-06 결과·효과 리포트.</summary>
    Done,
}

/// <summary>S-04 항목 행. 체크한 항목만 적용 대상이 된다.</summary>
public sealed class ScanItemViewModel(ScanItem item, string moduleId, string name, bool selected) : ObservableObject
{
    private bool _isSelected = selected;

    public string ModuleId { get; } = moduleId;

    public ScanItem Item { get; } = item;

    public string TargetId => Item.TargetId;

    public string Name { get; } = name;

    public long? EstimatedBytes => Item.EstimatedBytes;

    public RiskLevel Risk => Item.Risk;

    public bool NeedsAdmin => Item.Scope == ChangeScope.Machine;

    public bool IsIrreversible => Item.Rollback == RollbackKind.None;

    public event Action? SelectionChanged;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                SelectionChanged?.Invoke();
            }
        }
    }
}

/// <summary>모듈(범주) 한 개의 스캔 결과 행. 실패·시간 초과는 <see cref="ErrorText"/>로 보여 준다(C11).</summary>
public sealed record ScanModuleRow(string ModuleId, string Name, string? ErrorText, IReadOnlyList<ScanItemViewModel> Items)
{
    public bool HasError => ErrorText is not null;
}

/// <summary>S-05 미리보기 표의 한 행.</summary>
public sealed record PreviewRow(string Name, string ModuleName, RiskLevel Risk, RollbackKind Rollback, bool NeedsAdmin);

/// <summary>
/// S-03~S-06 원클릭 스캔·정리 흐름. S1 오케스트레이터로 스캔 → 미리보기 → 적용하고, 적용 전후 S7 스냅숏으로 효과 리포트(F-18)를 만든다.
/// 선택한 항목만 미리보기·적용으로 넘어가고, 취소·부분 실패는 결과 화면에 그대로 나타난다.
/// </summary>
public sealed class ScanFlowViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly IModuleOrchestrator _orchestrator;
    private readonly IHomeStatusSource _status;
    private CancellationTokenSource? _cts;
    private IReadOnlyList<ModuleScanOutcome> _scans = [];
    private ApplyPlan? _plan;
    private ScanFlowStage _stage;
    private int _progressDone;
    private int _progressTotal;
    private ApplyReport? _report;
    private HealthSnapshotDiff? _diff;
    private bool _scanCancelled;
    private string? _failure;

    public ScanFlowViewModel(LocalizationService localization, IModuleOrchestrator orchestrator, IHomeStatusSource status)
    {
        _localization = localization;
        _orchestrator = orchestrator;
        _status = status;
        CancelCommand = new RelayCommand(Cancel);
        ReviewCommand = new RelayCommand(() => _ = ReviewAsync(), () => SelectedCount > 0 && Stage == ScanFlowStage.Results);
        ApplyCommand = new RelayCommand(() => _ = ApplyAsync(), () => Stage == ScanFlowStage.Preview && !ApplyBlocked);
        BackCommand = new RelayCommand(() => Stage = ScanFlowStage.Results, () => Stage == ScanFlowStage.Preview);
        ClearSelectionCommand = new RelayCommand(ClearSelection, () => Stage == ScanFlowStage.Results);
        CloseCommand = new RelayCommand(Close);
        _localization.PropertyChanged += (_, _) => OnPropertyChanged(string.Empty);
    }

    /// <summary>안전 모드에서는 적용을 막는다(이력·롤백만 사용).</summary>
    public bool ApplyBlocked
    {
        get => _applyBlocked;
        set
        {
            if (SetProperty(ref _applyBlocked, value))
                RaiseCommandsChanged();
        }
    }

    private bool _applyBlocked;

    public ICommand CancelCommand { get; }

    public ICommand ReviewCommand { get; }

    public ICommand ApplyCommand { get; }

    public ICommand BackCommand { get; }

    public ICommand ClearSelectionCommand { get; }

    /// <summary>완료 화면에서 닫고 흐름을 처음 상태로 돌린다.</summary>
    public ICommand CloseCommand { get; }

    public ScanFlowStage Stage
    {
        get => _stage;
        private set
        {
            if (!SetProperty(ref _stage, value))
            {
                return;
            }
            OnPropertyChanged(string.Empty);
            RaiseCommandsChanged();
        }
    }

    public bool IsScanning => Stage == ScanFlowStage.Scanning;

    public bool IsResults => Stage == ScanFlowStage.Results;

    public bool IsPreview => Stage == ScanFlowStage.Preview;

    public bool IsApplying => Stage == ScanFlowStage.Applying;

    public bool IsDone => Stage == ScanFlowStage.Done;

    public bool IsBusy => Stage is ScanFlowStage.Scanning or ScanFlowStage.Applying;

    // ---- S-03 ----

    public string ProgressText => Format("Flow_ProgressCount", _progressDone, _progressTotal);

    public double ProgressPercent => _progressTotal == 0 ? 0 : 100.0 * _progressDone / _progressTotal;

    // ---- S-04 ----

    public IReadOnlyList<ScanModuleRow> Modules { get; private set; } = [];

    public IEnumerable<ScanItemViewModel> AllItems => Modules.SelectMany(m => m.Items);

    public int SelectedCount => AllItems.Count(i => i.IsSelected);

    public long SelectedBytes => AllItems.Where(i => i.IsSelected).Sum(i => i.EstimatedBytes ?? 0);

    public int SelectedAdminCount => AllItems.Count(i => i.IsSelected && i.NeedsAdmin);

    public bool HasItems => AllItems.Any();

    public bool IsEmptyResult => IsResults && !HasItems;

    public string ResultsHeadline => Format("Flow_ResultsHeadline", FormatBytes(AllItems.Sum(i => i.EstimatedBytes ?? 0)));

    public string SelectionText => Format("Flow_SelectionValue", SelectedCount, FormatBytes(SelectedBytes));

    public string AdminText => SelectedAdminCount > 0 ? Format("Flow_AdminCount", SelectedAdminCount) : string.Empty;

    /// <summary>스캔을 취소했거나 실패했을 때 S-04 위에 보여 주는 안내.</summary>
    public string ScanNoticeText => _failure is not null
        ? _localization["Flow_Failed"]
        : _scanCancelled ? _localization["Flow_ScanCancelled"] : string.Empty;

    public bool HasScanNotice => ScanNoticeText.Length > 0;

    // ---- S-05 ----

    public IReadOnlyList<PreviewRow> PreviewRows { get; private set; } = [];

    public string PreviewHeadline => Format("Flow_PreviewHeadline", PreviewRows.Count, FormatBytes(SelectedBytes));

    /// <summary>사전 고지 줄(복원 지점·권한·되돌릴 수 없음). 해당하는 줄만 넣는다.</summary>
    public IReadOnlyList<string> PreviewNotices
    {
        get
        {
            var lines = new List<string> { _localization["Flow_NoticeRestorePoint"] };
            int admin = PreviewRows.Count(r => r.NeedsAdmin);
            if (admin > 0)
            {
                lines.Add(Format("Flow_NoticeAdmin", admin));
            }
            int irreversible = PreviewRows.Count(r => r.Rollback == RollbackKind.None);
            if (irreversible > 0)
            {
                lines.Add(Format("Flow_NoticeIrreversible", irreversible));
            }
            return lines;
        }
    }

    // ---- S-06 ----

    public int SucceededCount => _report?.UserSucceeded ?? 0;

    public int FailedCount => (_report?.UserFailed ?? 0) + (MachineFailed ? MachineItemCount : 0);

    public int SkippedCount => (_report?.UserSkipped ?? 0) + (MachineSkipped ? MachineItemCount : 0);

    private int MachineItemCount => _report?.Machine.ItemCount ?? 0;

    private bool MachineFailed =>
        _report?.Machine is { Status: MachineApplyStatus.Completed, Ok: false } or { Status: MachineApplyStatus.Unavailable };

    private bool MachineSkipped =>
        _report?.Machine.Status is MachineApplyStatus.ElevationDeclined or MachineApplyStatus.Cancelled;

    public bool WasCancelled => _report?.Cancelled == true;

    public bool HasPartialFailure => IsDone && (FailedCount > 0 || SkippedCount > 0);

    public string SummaryText => _failure is not null
        ? _localization["Flow_Failed"]
        : WasCancelled
            ? Format("Flow_SummaryCancelled", SucceededCount, FailedCount, SkippedCount)
            : HasPartialFailure
                ? Format("Flow_SummaryPartial", SucceededCount, FailedCount, SkippedCount)
                : Format("Flow_SummaryOk", SucceededCount);

    public string MachineStatusText => _report?.Machine switch
    {
        { Status: MachineApplyStatus.ElevationDeclined } => _localization["Flow_MachineDeclined"],
        { Status: MachineApplyStatus.Unavailable } => _localization["Flow_MachineUnavailable"],
        { Status: MachineApplyStatus.Cancelled } => _localization["Flow_MachineCancelled"],
        { Status: MachineApplyStatus.Completed, Ok: false } => _localization["Flow_MachineFailed"],
        { Status: MachineApplyStatus.Completed } => _localization["Flow_MachineOk"],
        _ => string.Empty,
    };

    public bool HasMachineStatus => MachineStatusText.Length > 0;

    public string RestorePointText
    {
        get
        {
            RestorePointInfo? info = _report?.UserSessions.Select(s => s.RestorePoint).FirstOrDefault(r => r is not null);
            return info is null
                ? _localization["Flow_RestoreNone"]
                : info.Status switch
                {
                    Nimbus.Core.History.RestorePointStatus.Created or Nimbus.Core.History.RestorePointStatus.ReusedRecent
                        => _localization["Flow_RestoreCreated"],
                    Nimbus.Core.History.RestorePointStatus.Disabled => _localization["Home_RestoreDisabled"],
                    Nimbus.Core.History.RestorePointStatus.SkippedByUser => _localization["Home_RestoreSkipped"],
                    _ => _localization["Home_RestoreFailed"],
                };
        }
    }

    // ---- F-18 효과 리포트: 값이 나빠졌으면 그대로 음수로 보여 준다(UX-2) ----

    public bool HasEffect => _diff is not null;

    public bool HasNoEffect => IsDone && _diff is null;

    public string DiskDeltaText => _diff is { } d ? FormatDelta(d.DiskFreeBytesDelta) : string.Empty;

    public string MemoryDeltaText => _diff is { } d ? FormatDelta(d.MemoryAvailableBytesDelta) : string.Empty;

    public string StartupDeltaText =>
        _diff is { } d ? d.StartupItemCountDelta.ToString("+0;-0;0", _localization.Culture) : string.Empty;

    // ---- 동작 ----

    /// <summary>S-03: 스캔을 시작한다. 이미 진행 중이면 무시한다.</summary>
    public async Task StartAsync()
    {
        if (IsBusy)
        {
            return;
        }
        ResetState();
        _cts = new CancellationTokenSource();
        CancellationToken ct = _cts.Token;
        Stage = ScanFlowStage.Scanning;
        try
        {
            // 성능 설정(S-14)은 사용자가 직접 고르는 화면이라 원클릭 스캔·정리 흐름에는 넣지 않는다.
            _scans = [.. (await _orchestrator.ScanAsync(new Progress<OrchestrationProgress>(OnProgress), ct))
                .Where(o => o.Descriptor.Category != ModuleCategory.Performance)];
            _scanCancelled = ct.IsCancellationRequested;
            Modules = [.. _scans.Select(BuildRow)];
            foreach (ScanItemViewModel item in AllItems)
            {
                item.SelectionChanged += OnSelectionChanged;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _failure = ex.Message;
        }
        Stage = ScanFlowStage.Results;
    }

    /// <summary>S-04 → S-05: 선택한 항목만으로 변경 계획을 만든다(읽기 전용).</summary>
    public async Task ReviewAsync()
    {
        if (Stage != ScanFlowStage.Results || SelectedCount == 0)
        {
            return;
        }
        _cts = new CancellationTokenSource();
        try
        {
            _plan = await _orchestrator.PreviewAsync(_scans, BuildSelections(), null, _cts.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _failure = ex.Message;
            Stage = ScanFlowStage.Done;
            return;
        }
        PreviewRows = [.. BuildPreviewRows(_plan)];
        Stage = ScanFlowStage.Preview;
    }

    /// <summary>S-05 적용: 적용 전후 상태를 읽어 효과 리포트를 만들고 S-06으로 간다.</summary>
    public async Task ApplyAsync()
    {
        if (Stage != ScanFlowStage.Preview || _plan is null)
        {
            return;
        }
        _cts = new CancellationTokenSource();
        _progressDone = 0;
        _progressTotal = _plan.Modules.Count;
        Stage = ScanFlowStage.Applying;
        HealthSnapshot? before = _status.CaptureHealth();
        try
        {
            _report = await _orchestrator.ApplyAsync(_plan, SessionTrigger.Manual, new Progress<OrchestrationProgress>(OnProgress), _cts.Token);
            HealthSnapshot? after = _status.CaptureHealth();
            _diff = before is not null && after is not null ? HealthSnapshotDiff.Compare(before, after) : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _failure = ex.Message;
        }
        Stage = ScanFlowStage.Done;
    }

    /// <summary>스캔·적용 중이면 취소를 요청한다. 적용은 진행 중인 항목만 마치고 멈춘다.</summary>
    public void Cancel() => _cts?.Cancel();

    private void ClearSelection()
    {
        foreach (ScanItemViewModel item in AllItems)
        {
            item.IsSelected = false;
        }
    }

    private void Close()
    {
        ResetState();
        Stage = ScanFlowStage.Idle;
    }

    private void ResetState()
    {
        _scans = [];
        _plan = null;
        _report = null;
        _diff = null;
        _failure = null;
        _scanCancelled = false;
        _progressDone = 0;
        _progressTotal = 0;
        Modules = [];
        PreviewRows = [];
    }

    private void RaiseCommandsChanged()
    {
        ((RelayCommand)ReviewCommand).RaiseCanExecuteChanged();
        ((RelayCommand)ApplyCommand).RaiseCanExecuteChanged();
        ((RelayCommand)BackCommand).RaiseCanExecuteChanged();
        ((RelayCommand)ClearSelectionCommand).RaiseCanExecuteChanged();
    }

    private void OnProgress(OrchestrationProgress p)
    {
        _progressDone = p.Completed;
        _progressTotal = p.Total;
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(ProgressPercent));
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedBytes));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(AdminText));
        ((RelayCommand)ReviewCommand).RaiseCanExecuteChanged();
    }

    private Dictionary<string, Selection> BuildSelections()
    {
        var result = new Dictionary<string, Selection>();
        foreach (ScanModuleRow row in Modules)
        {
            var ids = row.Items.Where(i => i.IsSelected).Select(i => i.TargetId).ToList();
            if (ids.Count > 0)
            {
                result[row.ModuleId] = new Selection(ids, new Dictionary<string, string>(), SelectionSource.Manual);
            }
        }
        return result;
    }

    private ScanModuleRow BuildRow(ModuleScanOutcome outcome)
    {
        string name = ModuleName(outcome.Descriptor);
        if (outcome.Paused)
        {
            return new ScanModuleRow(outcome.Descriptor.Id, name, _localization["Flow_ModulePaused"], []);
        }
        if (outcome.Scan is null)
        {
            return new ScanModuleRow(outcome.Descriptor.Id, name, Format("Flow_ScanError", outcome.ErrorCode ?? "?"), []);
        }
        // C3: 기본 선택은 스캔이 권장하고 위험도가 '낮음'인 항목뿐이다.
        var items = outcome.Scan.Items
            .Select(i => new ScanItemViewModel(i, outcome.Descriptor.Id, ItemName(i), i.DefaultSelected && i.Risk == RiskLevel.Low))
            .ToList();
        return new ScanModuleRow(outcome.Descriptor.Id, name, null, items);
    }

    private IEnumerable<PreviewRow> BuildPreviewRows(ApplyPlan plan)
    {
        foreach (ModulePlan module in plan.Modules)
        {
            string moduleName = ModuleName(module.Descriptor);
            foreach (PlannedChange change in module.ChangeSet.Changes)
            {
                ScanItem? item = module.Scan.Items.FirstOrDefault(i => i.Target == change.Target);
                yield return new PreviewRow(
                    item is null ? change.ItemId : ItemName(item), moduleName,
                    change.Risk, change.Rollback, change.Scope == ChangeScope.Machine);
            }
        }
    }

    private string ModuleName(ModuleDescriptor descriptor)
    {
        string key = "Module_" + descriptor.Id;
        string text = _localization[key];
        return text == key ? descriptor.Key : text;
    }

    private string ItemName(ScanItem item) => item.DisplayNameLiteral ?? _localization[item.DisplayNameKey.Value];

    private string Format(string key, params object[] args) =>
        string.Format(_localization.Culture, _localization[key], args);

    private string FormatBytes(long bytes)
    {
        double gb = bytes / (1024.0 * 1024 * 1024);
        return gb >= 1
            ? gb.ToString("0.#", _localization.Culture) + " GB"
            : (bytes / (1024.0 * 1024)).ToString("0", _localization.Culture) + " MB";
    }

    private string FormatDelta(long bytes) => (bytes < 0 ? "-" : "+") + FormatBytes(Math.Abs(bytes));
}

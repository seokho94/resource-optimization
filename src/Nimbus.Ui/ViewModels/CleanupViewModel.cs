using System.Windows.Input;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.ViewModels;

/// <summary>S-07 항목 행. 경로 미리보기는 스캔이 알려 준 허용 루트 이름만 보여 준다(파일 목록은 보여 주지 않는다).</summary>
public sealed class CleanupItemViewModel(ScanItem item, string name, bool selected) : ObservableObject
{
    private bool _isSelected = selected;

    public ScanItem Item { get; } = item;

    public string TargetId => Item.TargetId;

    public string Name { get; } = name;

    public long? EstimatedBytes => Item.EstimatedBytes;

    public bool NeedsAdmin => Item.Scope == ChangeScope.Machine;

    public string PathPreview => Item.Details is { } d && d.TryGetValue("root", out string? root) ? root : string.Empty;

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

/// <summary>S-07 범주(모듈) 한 개. 크기 합계는 항목 크기의 합이며, 크기를 모르는 항목은 0으로 센다.</summary>
public sealed class CleanupCategoryViewModel(string moduleId, string name, string? errorText, IReadOnlyList<CleanupItemViewModel> items)
{
    public string ModuleId { get; } = moduleId;

    public string Name { get; } = name;

    public string? ErrorText { get; } = errorText;

    public bool HasError => ErrorText is not null;

    public IReadOnlyList<CleanupItemViewModel> Items { get; } = items;

    public long TotalBytes => Items.Sum(i => i.EstimatedBytes ?? 0);

    public long SelectedBytes => Items.Where(i => i.IsSelected).Sum(i => i.EstimatedBytes ?? 0);

    public int SelectedCount => Items.Count(i => i.IsSelected);

    /// <summary>범주 안에 관리자 권한이 필요한 항목이 있으면 방패 표시를 한다.</summary>
    public bool HasAdminItems => Items.Any(i => i.NeedsAdmin);
}

/// <summary>
/// S-07 정리 모듈별 상세(공간 정리). 정리 범주(<see cref="ModuleCategory.Cleanup"/>) 모듈의 스캔 결과를 범주별로 나열하고,
/// 선택한 항목만 S1 오케스트레이터로 미리보기·적용한다. 파일 삭제는 되돌릴 수 없으므로 적용 전에 확인 단계를 둔다.
/// </summary>
public sealed class CleanupViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly IModuleOrchestrator _orchestrator;
    private IReadOnlyList<ModuleScanOutcome> _scans = [];
    private bool _isBusy;
    private bool _isConfirming;
    private string? _failure;
    private ApplyReport? _report;
    private IReadOnlyList<CleanupCategoryViewModel> _categories = [];

    public CleanupViewModel(LocalizationService localization, IModuleOrchestrator orchestrator)
    {
        _localization = localization;
        _orchestrator = orchestrator;
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        CleanCommand = new RelayCommand(() => IsConfirming = true, () => !IsBusy && !IsConfirming && SelectedCount > 0 && !ApplyBlocked);
        ConfirmCommand = new RelayCommand(() => _ = ApplyAsync(), () => IsConfirming && !IsBusy);
        CancelConfirmCommand = new RelayCommand(() => IsConfirming = false, () => IsConfirming);
        _localization.PropertyChanged += (_, _) => OnPropertyChanged(string.Empty);
    }

    public ICommand RefreshCommand { get; }

    /// <summary>[정리]: 선택 항목을 확인 단계로 보낸다.</summary>
    /// <summary>안전 모드에서는 정리 적용을 막는다(이력·롤백만 사용).</summary>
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

    public ICommand CleanCommand { get; }

    public ICommand ConfirmCommand { get; }

    public ICommand CancelConfirmCommand { get; }

    public IReadOnlyList<CleanupCategoryViewModel> Categories
    {
        get => _categories;
        private set => SetProperty(ref _categories, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RaiseCommandsChanged();
            }
        }
    }

    public bool IsConfirming
    {
        get => _isConfirming;
        private set
        {
            if (SetProperty(ref _isConfirming, value))
            {
                RaiseCommandsChanged();
            }
        }
    }

    public IEnumerable<CleanupItemViewModel> AllItems => Categories.SelectMany(c => c.Items);

    public long TotalBytes => Categories.Sum(c => c.TotalBytes);

    public int SelectedCount => AllItems.Count(i => i.IsSelected);

    public long SelectedBytes => AllItems.Where(i => i.IsSelected).Sum(i => i.EstimatedBytes ?? 0);

    public int SelectedAdminCount => AllItems.Count(i => i.IsSelected && i.NeedsAdmin);

    public bool HasItems => AllItems.Any();

    public string TotalText => FormatBytes(TotalBytes);

    public string SelectionText => Format("Flow_SelectionValue", SelectedCount, FormatBytes(SelectedBytes));

    public string AdminText => SelectedAdminCount > 0 ? Format("Flow_AdminCount", SelectedAdminCount) : string.Empty;

    /// <summary>적용 결과 한 줄. 아직 적용하지 않았으면 비어 있다.</summary>
    public string ResultText => _failure is not null
        ? _localization["Flow_Failed"]
        : _report is null
            ? string.Empty
            : _report.UserFailed + _report.UserSkipped > 0
                ? Format("Flow_SummaryPartial", _report.UserSucceeded, _report.UserFailed, _report.UserSkipped)
                : Format("Flow_SummaryOk", _report.UserSucceeded);

    public bool HasResult => ResultText.Length > 0;

    /// <summary>정리 범주 모듈만 스캔해 범주별로 나열한다.</summary>
    public async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }
        IsBusy = true;
        _failure = null;
        _report = null;
        try
        {
            IReadOnlyList<ModuleScanOutcome> all = await _orchestrator.ScanAsync(null, CancellationToken.None);
            _scans = [.. all.Where(o => o.Descriptor.Category == ModuleCategory.Cleanup)];
            Categories = [.. _scans.Select(BuildCategory)];
            foreach (CleanupItemViewModel item in AllItems)
            {
                item.SelectionChanged += OnSelectionChanged;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _failure = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
        RaiseSelectionChanged();
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(HasResult));
    }

    /// <summary>확인 후 선택 항목만 미리보기·적용하고 다시 스캔해 크기를 갱신한다.</summary>
    public async Task ApplyAsync()
    {
        if (IsBusy || SelectedCount == 0)
        {
            IsConfirming = false;
            return;
        }
        IsConfirming = false;
        IsBusy = true;
        ApplyReport? report = null;
        string? failure = null;
        try
        {
            ApplyPlan plan = await _orchestrator.PreviewAsync(_scans, BuildSelections(), null, CancellationToken.None);
            report = await _orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            failure = ex.Message;
        }
        IsBusy = false;
        await LoadAsync();
        _report = report;
        _failure = failure;
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(HasResult));
    }

    private Dictionary<string, Selection> BuildSelections()
    {
        var result = new Dictionary<string, Selection>();
        foreach (CleanupCategoryViewModel category in Categories)
        {
            var ids = category.Items.Where(i => i.IsSelected).Select(i => i.TargetId).ToList();
            if (ids.Count > 0)
            {
                result[category.ModuleId] = new Selection(ids, new Dictionary<string, string>(), SelectionSource.Manual);
            }
        }
        return result;
    }

    private CleanupCategoryViewModel BuildCategory(ModuleScanOutcome outcome)
    {
        string name = ModuleName(outcome.Descriptor);
        if (outcome.Scan is null)
        {
            return new CleanupCategoryViewModel(outcome.Descriptor.Id, name, Format("Flow_ScanError", outcome.ErrorCode ?? "?"), []);
        }
        // C3: 기본 선택은 스캔이 권장하고 위험도가 '낮음'인 항목뿐이다.
        var items = outcome.Scan.Items
            .Select(i => new CleanupItemViewModel(i, i.DisplayNameLiteral ?? _localization[i.DisplayNameKey.Value], i.DefaultSelected && i.Risk == RiskLevel.Low))
            .ToList();
        return new CleanupCategoryViewModel(outcome.Descriptor.Id, name, null, items);
    }

    private void OnSelectionChanged() => RaiseSelectionChanged();

    private void RaiseSelectionChanged()
    {
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(TotalBytes));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedBytes));
        OnPropertyChanged(nameof(SelectedAdminCount));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(AdminText));
        RaiseCommandsChanged();
    }

    private void RaiseCommandsChanged()
    {
        ((RelayCommand)RefreshCommand).RaiseCanExecuteChanged();
        ((RelayCommand)CleanCommand).RaiseCanExecuteChanged();
        ((RelayCommand)ConfirmCommand).RaiseCanExecuteChanged();
        ((RelayCommand)CancelConfirmCommand).RaiseCanExecuteChanged();
    }

    private string ModuleName(ModuleDescriptor descriptor)
    {
        string key = "Module_" + descriptor.Id;
        string text = _localization[key];
        return text == key ? descriptor.Key : text;
    }

    private string Format(string key, params object[] args) =>
        string.Format(_localization.Culture, _localization[key], args);

    private string FormatBytes(long bytes)
    {
        double gb = bytes / (1024.0 * 1024 * 1024);
        return gb >= 1
            ? gb.ToString("0.#", _localization.Culture) + " GB"
            : (bytes / (1024.0 * 1024)).ToString("0", _localization.Culture) + " MB";
    }
}

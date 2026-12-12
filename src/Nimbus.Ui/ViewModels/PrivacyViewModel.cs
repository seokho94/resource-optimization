using System.Windows.Input;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Privacy;
using Nimbus.Storage.Sessions;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.ViewModels;

/// <summary>S-09 권장 항목 한 줄. 이름·설명·잃는 것은 정의 파일의 현재 언어 문구다.</summary>
public sealed class PrivacyItemViewModel : ObservableObject
{
    private bool _canUndo;

    public PrivacyItemViewModel(ScanItem item, string name, string description, string loses, Action<PrivacyItemViewModel> apply, Action<PrivacyItemViewModel> undo)
    {
        Item = item;
        Name = name;
        Description = description;
        Loses = loses;
        ApplyCommand = new RelayCommand(() => apply(this), () => CanApply);
        UndoCommand = new RelayCommand(() => undo(this), () => CanUndo);
    }

    public ScanItem Item { get; }

    public string TargetId => Item.TargetId;

    public string Name { get; }

    public string Description { get; }

    public string Loses { get; }

    /// <summary>조직 정책이 값을 고정한 항목. 적용하지 않는다.</summary>
    public bool IsOrgPolicy => Item.Badges.Contains(PrivacyModule.OrgPolicyBadge);

    public bool IsApplied => Item.Badges.Contains(PrivacyModule.AppliedBadge);

    public bool CanApply => !IsApplied && !IsOrgPolicy && Item.Proposed is not null;

    /// <summary>이 화면에서 적용해 되돌릴 기록이 있는 항목만 되돌릴 수 있다.</summary>
    public bool CanUndo
    {
        get => _canUndo;
        internal set => SetProperty(ref _canUndo, value);
    }

    public ICommand ApplyCommand { get; }

    public ICommand UndoCommand { get; }

    internal void RaiseCommandsChanged()
    {
        ((RelayCommand)ApplyCommand).RaiseCanExecuteChanged();
        ((RelayCommand)UndoCommand).RaiseCanExecuteChanged();
    }
}

/// <summary>
/// S-09 프라이버시. S8(F-10) '권장' 항목을 설명과 함께 보여 주고 개별·일괄 적용과 되돌리기를 지원한다.
/// 적용은 S1 오케스트레이터로, 되돌리기는 저장된 세션의 변경 전 값으로 한다.
/// </summary>
public sealed class PrivacyViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly IModuleOrchestrator _orchestrator;
    private readonly IModuleRollbackService _rollback;
    private readonly Dictionary<string, UndoRecord> _undo = [];
    private IReadOnlyList<ModuleScanOutcome> _scans = [];
    private IReadOnlyList<PrivacyItemViewModel> _items = [];
    private bool _isBusy;
    private string _resultText = string.Empty;
    private string? _failure;

    private sealed record UndoRecord(string ModuleId, string SessionId, string ItemId);

    public PrivacyViewModel(LocalizationService localization, IModuleOrchestrator orchestrator, IModuleRollbackService rollback)
    {
        _localization = localization;
        _orchestrator = orchestrator;
        _rollback = rollback;
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        ApplyAllCommand = new RelayCommand(() => _ = ApplyAllAsync(), () => !IsBusy && PendingCount > 0);
        UndoAllCommand = new RelayCommand(() => _ = UndoAllAsync(), () => !IsBusy && _undo.Count > 0);
        _localization.PropertyChanged += (_, _) => OnPropertyChanged(string.Empty);
    }

    public ICommand RefreshCommand { get; }

    /// <summary>[권장 항목 모두 적용]: 아직 적용하지 않은 권장 항목을 한 번에 적용한다.</summary>
    public ICommand ApplyAllCommand { get; }

    /// <summary>[모두 되돌리기]: 이 화면에서 적용한 항목을 모두 되돌린다.</summary>
    public ICommand UndoAllCommand { get; }

    public IReadOnlyList<PrivacyItemViewModel> Items
    {
        get => _items;
        private set => SetProperty(ref _items, value);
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

    public bool HasItems => Items.Count > 0;

    public bool IsEmpty => !HasItems && !IsBusy;

    /// <summary>일괄 적용 대상: 권장이고 아직 적용하지 않았으며 조직 정책이 고정하지 않은 항목.</summary>
    public int PendingCount => Items.Count(IsPending);

    public int AppliedCount => Items.Count(i => i.IsApplied);

    public string SummaryText => string.Format(_localization.Culture, _localization["Privacy_Summary"], AppliedCount, Items.Count);

    public string ResultText => _failure is not null ? _localization["Privacy_Failed"] : _resultText;

    public bool HasResult => ResultText.Length > 0;

    public async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }
        IsBusy = true;
        _failure = null;
        try
        {
            await ScanCoreAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _failure = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
        RaiseItemsChanged();
    }

    /// <summary>개별 적용.</summary>
    public Task ApplyAsync(PrivacyItemViewModel item) => ApplyCoreAsync([item]);

    /// <summary>일괄 적용.</summary>
    public Task ApplyAllAsync() => ApplyCoreAsync([.. Items.Where(IsPending)]);

    /// <summary>개별 되돌리기.</summary>
    public Task UndoAsync(PrivacyItemViewModel item) => UndoCoreAsync([item]);

    /// <summary>이 화면에서 적용한 항목을 모두 되돌린다.</summary>
    public Task UndoAllAsync() => UndoCoreAsync([.. Items.Where(i => _undo.ContainsKey(i.TargetId))]);

    private static bool IsPending(PrivacyItemViewModel i) => i.CanApply && i.Item.DefaultSelected;

    private async Task ScanCoreAsync()
    {
        IReadOnlyList<ModuleScanOutcome> all = await _orchestrator.ScanAsync(null, CancellationToken.None);
        _scans = [.. all.Where(o => o.Descriptor.Category == ModuleCategory.Privacy)];
        string lang = _localization.Culture.TwoLetterISOLanguageName == "ko" ? "ko" : "en";
        var rows = new List<PrivacyItemViewModel>();
        foreach (ModuleScanOutcome outcome in _scans.Where(o => o.Scan is not null))
        {
            foreach (ScanItem item in outcome.Scan!.Items)
            {
                string name = Detail(item, "name", lang);
                rows.Add(new PrivacyItemViewModel(
                    item, name.Length > 0 ? name : item.DisplayNameLiteral ?? item.TargetId,
                    Detail(item, "description", lang), Detail(item, "loses", lang),
                    i => _ = ApplyAsync(i), i => _ = UndoAsync(i)));
            }
        }

        // 이미 원래대로 돌아간 항목의 되돌리기 기록은 버린다.
        foreach (string stale in _undo.Keys.Where(k => !rows.Any(r => r.TargetId == k && r.IsApplied)).ToList())
        {
            _undo.Remove(stale);
        }
        foreach (PrivacyItemViewModel row in rows)
        {
            row.CanUndo = _undo.ContainsKey(row.TargetId);
        }
        Items = rows;
    }

    private static string Detail(ScanItem item, string key, string lang) =>
        item.Details is { } d && d.TryGetValue($"{key}.{lang}", out string? value) ? value : string.Empty;

    private async Task ApplyCoreAsync(IReadOnlyList<PrivacyItemViewModel> targets)
    {
        targets = [.. targets.Where(t => t.CanApply)];
        if (IsBusy || targets.Count == 0)
        {
            return;
        }
        IsBusy = true;
        _failure = null;
        try
        {
            var selections = new Dictionary<string, Selection>();
            foreach (ModuleScanOutcome outcome in _scans.Where(o => o.Scan is not null))
            {
                var ids = targets.Where(t => outcome.Scan!.Items.Contains(t.Item)).Select(t => t.TargetId).ToList();
                if (ids.Count > 0)
                {
                    selections[outcome.Descriptor.Id] = new Selection(ids, new Dictionary<string, string>(), SelectionSource.Manual);
                }
            }
            ApplyPlan plan = await _orchestrator.PreviewAsync(_scans, selections, null, CancellationToken.None);
            ApplyReport report = await _orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, CancellationToken.None);
            RememberUndo(plan, report);
            _resultText = string.Format(_localization.Culture, _localization["Privacy_AppliedResult"],
                report.UserSucceeded, report.UserFailed + report.UserSkipped);
            await ScanCoreAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _failure = ex.Message;
        }
        IsBusy = false;
        RaiseItemsChanged();
    }

    /// <summary>적용에 성공한 항목(Verified)의 세션·항목 ID를 되돌리기용으로 기억한다.</summary>
    private void RememberUndo(ApplyPlan plan, ApplyReport report)
    {
        foreach (ModulePlan module in plan.Modules)
        {
            foreach (SessionRecord session in report.UserSessions)
            {
                foreach (ItemRecord record in session.Items.Where(i => i.ModuleId == module.Descriptor.Id && i.State == ItemState.Verified))
                {
                    ScanItem? scanItem = module.Scan.Items.FirstOrDefault(s => s.Target == record.Target);
                    if (scanItem is not null)
                    {
                        _undo[scanItem.TargetId] = new UndoRecord(module.Descriptor.Id, session.SessionId, record.ItemId);
                    }
                }
            }
        }
    }

    private async Task UndoCoreAsync(IReadOnlyList<PrivacyItemViewModel> targets)
    {
        var records = targets.Where(t => _undo.ContainsKey(t.TargetId)).Select(t => (t.TargetId, Record: _undo[t.TargetId])).ToList();
        if (IsBusy || records.Count == 0)
        {
            return;
        }
        IsBusy = true;
        _failure = null;
        try
        {
            int ok = 0;
            int failed = 0;
            foreach (var group in records.GroupBy(r => (r.Record.ModuleId, r.Record.SessionId)))
            {
                SessionRollbackResult result = await _rollback.RollbackAsync(
                    group.Key.ModuleId, group.Key.SessionId, [.. group.Select(g => g.Record.ItemId)], CancellationToken.None);
                foreach (var entry in group)
                {
                    RollbackItemResult? item = result.Items.FirstOrDefault(i => i.ItemId == entry.Record.ItemId);
                    if (item is not null && item.Status is RollbackStatus.RolledBack or RollbackStatus.AlreadyAtBefore)
                    {
                        _undo.Remove(entry.TargetId);
                        ok++;
                    }
                    else
                    {
                        failed++;
                    }
                }
            }
            _resultText = string.Format(_localization.Culture, _localization["Privacy_UndoResult"], ok, failed);
            await ScanCoreAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _failure = ex.Message;
        }
        IsBusy = false;
        RaiseItemsChanged();
    }

    private void RaiseItemsChanged()
    {
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(PendingCount));
        OnPropertyChanged(nameof(AppliedCount));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(HasResult));
        RaiseCommandsChanged();
    }

    private void RaiseCommandsChanged()
    {
        ((RelayCommand)RefreshCommand).RaiseCanExecuteChanged();
        ((RelayCommand)ApplyAllCommand).RaiseCanExecuteChanged();
        ((RelayCommand)UndoAllCommand).RaiseCanExecuteChanged();
        foreach (PrivacyItemViewModel item in Items)
        {
            item.RaiseCommandsChanged();
        }
    }
}

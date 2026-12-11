using System.Collections.ObjectModel;
using System.Windows.Input;
using Nimbus.Core.History;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;

namespace Nimbus.Ui.ViewModels;

/// <summary>S-11 세션 안의 항목 한 줄.</summary>
public sealed class HistoryItemViewModel(HistoryItem item, LocalizationService localization) : ObservableObject
{
    public HistoryItem Item { get; } = item;

    public string Name => Item.Name;

    public string ModuleId => Item.ModuleId;

    public bool ExternallyChanged => Item.ExternallyChanged;

    public bool NeedsAdmin => Item.NeedsAdmin;

    /// <summary>외부 변경 항목은 덮어쓰지 않도록 되돌릴 수 없게 둔다.</summary>
    public bool CanRollback => Item.CanRollback && !Item.ExternallyChanged;

    public string StateText => localization["History_State_" + Item.State];

    public string ExternalText => Item.ExternallyChanged ? localization["History_ExternallyChanged"] : string.Empty;

    internal void RefreshText()
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(ExternalText));
    }
}

/// <summary>S-11 세션 한 줄(날짜·모듈·항목 수)과 펼친 항목 목록.</summary>
public sealed class HistorySessionViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _isExpanded;

    public HistorySessionViewModel(HistorySession session, LocalizationService localization)
    {
        Session = session;
        _localization = localization;
        Items = [.. session.Items.Select(i => new HistoryItemViewModel(i, localization))];
    }

    public HistorySession Session { get; }

    public IReadOnlyList<HistoryItemViewModel> Items { get; }

    public string DateText => Session.StartedAt.ToLocalTime().ToString("g", _localization.Culture);

    public string ModulesText => string.Join(", ", Session.ModuleIds);

    public string CountText => string.Format(_localization.Culture, _localization["History_ItemCount"], Session.Items.Count);

    public string KindText => Session.Kind == SessionKind.Rollback ? _localization["History_Kind_Rollback"] : string.Empty;

    public bool HasExternalChange => Items.Any(i => i.ExternallyChanged);

    public bool NeedsAdmin => Session.IsMachine || Items.Any(i => i.NeedsAdmin);

    public bool CanRollback => Session.CanRollback;

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    internal void RefreshText()
    {
        OnPropertyChanged(nameof(DateText));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(KindText));
        foreach (var item in Items)
            item.RefreshText();
    }
}

/// <summary>
/// S-11 변경 이력·롤백. 세션 목록(날짜·모듈·항목 수), 세션 단위·항목 단위 롤백, 외부 변경 표시를 맡는다.
/// 관리자 범위 항목의 롤백은 서비스가 Elevated(RollbackItems)로 보낸다.
/// </summary>
public sealed class HistoryViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly IHistoryService _service;
    private bool _isBusy;
    private string? _message;
    private HistoryRollbackResult? _lastResult;

    public HistoryViewModel(LocalizationService localization, IHistoryService service)
    {
        _localization = localization;
        _service = service;
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        RollbackSessionCommand = new RelayCommand<HistorySessionViewModel>(
            s => _ = RollbackSessionAsync(s), s => s is { CanRollback: true } && !IsBusy);
        RollbackItemCommand = new RelayCommand<HistoryItemViewModel>(
            i => _ = RollbackItemAsync(i), i => i is { CanRollback: true } && !IsBusy);
        _localization.PropertyChanged += (_, _) =>
        {
            foreach (var s in Sessions)
                s.RefreshText();
            OnPropertyChanged(nameof(Message));
        };
    }

    public ObservableCollection<HistorySessionViewModel> Sessions { get; } = [];

    public ICommand RefreshCommand { get; }

    public ICommand RollbackSessionCommand { get; }

    public ICommand RollbackItemCommand { get; }

    public bool IsEmpty => Sessions.Count == 0 && !IsBusy;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
                ((RelayCommand)RefreshCommand).RaiseCanExecuteChanged();
                ((RelayCommand<HistorySessionViewModel>)RollbackSessionCommand).RaiseCanExecuteChanged();
                ((RelayCommand<HistoryItemViewModel>)RollbackItemCommand).RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>마지막 작업 결과 문구. 없으면 빈 문자열.</summary>
    public string Message => _message is null
        ? string.Empty
        : string.Format(_localization.Culture, _localization[_message],
            _lastResult?.RolledBack ?? 0, _lastResult?.Failed ?? 0, _lastResult?.ExternallyChanged ?? 0);

    public bool HasMessage => _message is not null;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        try
        {
            Fill(await _service.LoadAsync(ct).ConfigureAwait(true));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            SetMessage("History_LoadFailed", null);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>세션에서 되돌릴 수 있는 항목을 모두 되돌린다.</summary>
    public Task RollbackSessionAsync(HistorySessionViewModel? session, CancellationToken ct = default) =>
        session is { CanRollback: true } ? RunRollbackAsync(session.Session, null, ct) : Task.CompletedTask;

    /// <summary>항목 하나만 되돌린다(부분 롤백).</summary>
    public Task RollbackItemAsync(HistoryItemViewModel? item, CancellationToken ct = default)
    {
        if (item is not { CanRollback: true })
            return Task.CompletedTask;
        var owner = Sessions.FirstOrDefault(s => s.Items.Contains(item));
        return owner is null ? Task.CompletedTask : RunRollbackAsync(owner.Session, [item.Item.ItemId], ct);
    }

    private async Task RunRollbackAsync(HistorySession session, IReadOnlyList<string>? itemIds, CancellationToken ct)
    {
        if (IsBusy)
            return;

        IsBusy = true;
        try
        {
            var result = await _service.RollbackAsync(session, itemIds, ct).ConfigureAwait(true);
            // 항목 상태·외부 변경 표시는 저장된 이력이 기준이라 다시 읽는다.
            Fill(await _service.LoadAsync(ct).ConfigureAwait(true));
            SetMessage(result.Succeeded
                ? (result.ExternallyChanged > 0 ? "History_RolledBackWithExternal" : "History_RolledBack")
                : result.ErrorCode == "E_ELEVATION_DECLINED" ? "History_ElevationDeclined" : "History_RollbackFailed", result);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            SetMessage("History_RollbackFailed", null);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Fill(IReadOnlyList<HistorySession> sessions)
    {
        var expanded = Sessions.Where(s => s.IsExpanded).Select(s => s.Session.SessionId).ToHashSet();
        Sessions.Clear();
        foreach (var s in sessions)
            Sessions.Add(new HistorySessionViewModel(s, _localization) { IsExpanded = expanded.Contains(s.SessionId) });
        OnPropertyChanged(nameof(IsEmpty));
        SetMessage(null, null);
    }

    private void SetMessage(string? key, HistoryRollbackResult? result)
    {
        _message = key;
        _lastResult = result;
        OnPropertyChanged(nameof(Message));
        OnPropertyChanged(nameof(HasMessage));
    }
}

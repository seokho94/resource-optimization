using System.Collections.ObjectModel;
using System.Windows.Input;
using Nimbus.Definitions;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;

namespace Nimbus.Ui.ViewModels;

public enum StartupSort
{
    /// <summary>시작 영향이 큰 순(같으면 이름순).</summary>
    Impact,
    Name,
}

public enum StartupTab
{
    Apps,

    /// <summary>로그온 때 시작되는 예약 작업(F-07).</summary>
    ScheduledTasks,
}

/// <summary>S-08 목록 한 줄. 상태 변경은 <see cref="StartupAppsViewModel.ToggleAsync"/>로만 한다.</summary>
public sealed class StartupEntryViewModel(StartupEntry entry, LocalizationService localization, DescriptionMatchResult? description = null) : ObservableObject
{
    private bool _isEnabled = entry.IsEnabled;
    private bool _isBusy;

    public StartupEntry Entry { get; } = entry;

    public string Name => Entry.Name;

    public string Location => Entry.Location;

    public string? Path => Entry.Path;

    public StartupImpactLevel Impact => Entry.Impact;

    public bool NeedsAdmin => Entry.NeedsAdmin;

    public string PublisherText => string.IsNullOrWhiteSpace(Entry.Publisher) ? localization["Startup_PublisherUnverified"] : Entry.Publisher!;

    public string ImpactText => localization["Startup_Impact_" + Entry.Impact];

    /// <summary>설명 DB(F-08)에서 찾은 항목. 미일치면 null.</summary>
    public DescriptionMatchResult? Description { get; } = description;

    public bool HasDescription => Description is not null;

    /// <summary>현재 언어의 설명 문구. 미일치면 빈 문자열.</summary>
    public string DescriptionText => Description is null
        ? string.Empty
        : (localization.Culture.TwoLetterISOLanguageName == "ko" ? Description.Entry.Text.Ko : Description.Entry.Text.En).Description;

    public string RecommendationText => Description is null ? string.Empty : localization["Startup_Recommend_" + Description.Entry.Recommendation];

    public bool CanToggle => Entry.CanToggle && IsEnabled && !_isBusy;

    public bool IsEnabled
    {
        get => _isEnabled;
        internal set
        {
            if (SetProperty(ref _isEnabled, value))
                OnPropertyChanged(nameof(CanToggle));
        }
    }

    internal bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
                OnPropertyChanged(nameof(CanToggle));
        }
    }

    internal void RefreshText()
    {
        OnPropertyChanged(nameof(PublisherText));
        OnPropertyChanged(nameof(ImpactText));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(RecommendationText));
    }
}

/// <summary>
/// S-08 시작 프로그램 관리(F-06). 목록 정렬, 즉시 적용 토글(끄기), 실행 취소를 맡는다.
/// 예약 작업 탭은 <see cref="ScheduledTasks"/>가 맡는다.
/// </summary>
public sealed class StartupAppsViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly IStartupAppsService _service;
    private readonly DescriptionMatcher _matcher;
    private readonly Stack<(StartupEntryViewModel Row, StartupUndoHandle Handle)> _undo = new();
    private StartupSort _sort = StartupSort.Impact;
    private StartupTab _tab = StartupTab.Apps;
    private bool _isBusy;
    private string? _message;

    public StartupAppsViewModel(
        LocalizationService localization,
        IStartupAppsService service,
        IScheduledTasksService? scheduledTasks = null,
        DescriptionMatcher? matcher = null)
    {
        _localization = localization;
        _service = service;
        _matcher = matcher ?? new DescriptionMatcher(DescriptionsLoader.BuiltinFile);
        ScheduledTasks = new ScheduledTasksViewModel(localization, scheduledTasks ?? new EmptyScheduledTasksService());
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        UndoCommand = new RelayCommand(() => _ = UndoAsync(), () => CanUndo && !IsBusy);
        ToggleCommand = new RelayCommand<StartupEntryViewModel>(row => _ = ToggleAsync(row), row => row is { CanToggle: true } && !IsBusy);
        SortByImpactCommand = new RelayCommand(() => Sort = StartupSort.Impact);
        SortByNameCommand = new RelayCommand(() => Sort = StartupSort.Name);
        _localization.PropertyChanged += (_, _) =>
        {
            foreach (var row in Items)
                row.RefreshText();
            OnPropertyChanged(nameof(Message));
        };
    }

    public ObservableCollection<StartupEntryViewModel> Items { get; } = [];

    /// <summary>예약 작업 탭(F-07).</summary>
    public ScheduledTasksViewModel ScheduledTasks { get; }

    public ICommand RefreshCommand { get; }

    public ICommand UndoCommand { get; }

    public ICommand ToggleCommand { get; }

    public ICommand SortByImpactCommand { get; }

    public ICommand SortByNameCommand { get; }

    public bool IsEmpty => Items.Count == 0 && !IsBusy;

    public bool CanUndo => _undo.Count > 0;

    public StartupSort Sort
    {
        get => _sort;
        set
        {
            if (SetProperty(ref _sort, value))
                ApplySort();
        }
    }

    public StartupTab Tab
    {
        get => _tab;
        set
        {
            if (SetProperty(ref _tab, value))
            {
                if (value == StartupTab.ScheduledTasks && ScheduledTasks.Items.Count == 0 && !ScheduledTasks.IsBusy)
                    _ = ScheduledTasks.LoadAsync();
                OnPropertyChanged(nameof(IsAppsTab));
                OnPropertyChanged(nameof(IsScheduledTab));
            }
        }
    }

    public bool IsAppsTab => Tab == StartupTab.Apps;

    public bool IsScheduledTab => Tab == StartupTab.ScheduledTasks;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
                RaiseCommands();
            }
        }
    }

    /// <summary>마지막 작업 결과 문구(끄기·실행 취소·실패). 없으면 빈 문자열.</summary>
    public string Message => _message is null ? string.Empty : _localization[_message];

    public bool HasMessage => _message is not null;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        try
        {
            var entries = await _service.LoadAsync(ct).ConfigureAwait(true);
            _undo.Clear();
            Items.Clear();
            foreach (var e in entries)
                Items.Add(new StartupEntryViewModel(e, _localization, _matcher.Match(new DescriptionQuery(e.Path, e.Publisher))));
            ApplySort();
            SetMessage(null);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            SetMessage("Startup_LoadFailed");
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanUndo));
        }
    }

    /// <summary>항목을 즉시 끈다. 성공하면 실행 취소 목록에 쌓는다.</summary>
    public async Task ToggleAsync(StartupEntryViewModel? row, CancellationToken ct = default)
    {
        if (row is null || !row.CanToggle || IsBusy)
            return;

        IsBusy = true;
        row.IsBusy = true;
        try
        {
            var result = await _service.DisableAsync(row.Entry, ct).ConfigureAwait(true);
            if (result.Succeeded && result.Undo is not null)
            {
                row.IsEnabled = false;
                _undo.Push((row, result.Undo));
                SetMessage("Startup_Disabled");
            }
            else
            {
                SetMessage("Startup_DisableFailed");
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            SetMessage("Startup_DisableFailed");
        }
        finally
        {
            row.IsBusy = false;
            IsBusy = false;
            OnPropertyChanged(nameof(CanUndo));
        }
    }

    /// <summary>가장 최근에 끈 항목을 되돌린다.</summary>
    public async Task UndoAsync(CancellationToken ct = default)
    {
        if (_undo.Count == 0 || IsBusy)
            return;

        IsBusy = true;
        var (row, handle) = _undo.Peek();
        try
        {
            if (await _service.UndoAsync(handle, ct).ConfigureAwait(true))
            {
                _undo.Pop();
                row.IsEnabled = true;
                SetMessage("Startup_Undone");
            }
            else
            {
                SetMessage("Startup_UndoFailed");
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            SetMessage("Startup_UndoFailed");
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanUndo));
        }
    }

    private void ApplySort()
    {
        var ordered = (Sort == StartupSort.Impact
            ? Items.OrderByDescending(r => r.Impact).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            : Items.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var from = Items.IndexOf(ordered[i]);
            if (from != i)
                Items.Move(from, i);
        }
    }

    private void SetMessage(string? key)
    {
        _message = key;
        OnPropertyChanged(nameof(Message));
        OnPropertyChanged(nameof(HasMessage));
    }

    private void RaiseCommands()
    {
        ((RelayCommand)RefreshCommand).RaiseCanExecuteChanged();
        ((RelayCommand)UndoCommand).RaiseCanExecuteChanged();
        ((RelayCommand<StartupEntryViewModel>)ToggleCommand).RaiseCanExecuteChanged();
    }
}

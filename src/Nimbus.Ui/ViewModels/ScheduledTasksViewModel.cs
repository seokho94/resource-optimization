using System.Collections.ObjectModel;
using System.Windows.Input;
using Nimbus.Core.Policy;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;

namespace Nimbus.Ui.ViewModels;

/// <summary>S-08 예약 작업 탭 한 줄. 상태 변경은 <see cref="ScheduledTasksViewModel.ToggleAsync"/>로만 한다.</summary>
public sealed class ScheduledTaskViewModel(ScheduledTaskEntry entry) : ObservableObject
{
    private bool _isEnabled = entry.IsEnabled;
    private bool _isBusy;

    public ScheduledTaskEntry Entry { get; } = entry;

    public string Name => Entry.Name;

    public string Path => Entry.Path;

    public string? Command => Entry.Command;

    public bool NeedsAdmin => Entry.NeedsAdmin;

    /// <summary>\Microsoft\ 아래 시스템 작업과 이 앱의 작업은 서비스가 허용으로 넘겨도 바꾸지 못한다(L1).</summary>
    public bool IsProtected => L1Rules.IsDeniedScheduledTask(Entry.Path);

    public bool CanToggle => Entry.CanToggle && !IsProtected && IsEnabled && !_isBusy;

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
}

/// <summary>
/// S-08 예약 작업 탭(F-07). 로그온 때 시작되는 사용자 예약 작업을 보여 주고, 즉시 끄기와 실행 취소(롤백)를 맡는다.
/// 시스템 작업(Microsoft 폴더)과 이 앱의 작업은 모듈이 목록에서 뺀다.
/// </summary>
public sealed class ScheduledTasksViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly IScheduledTasksService _service;
    private readonly Stack<(ScheduledTaskViewModel Row, StartupUndoHandle Handle)> _undo = new();
    private bool _isBusy;
    private string? _message;

    public ScheduledTasksViewModel(LocalizationService localization, IScheduledTasksService service)
    {
        _localization = localization;
        _service = service;
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        UndoCommand = new RelayCommand(() => _ = UndoAsync(), () => CanUndo && !IsBusy);
        ToggleCommand = new RelayCommand<ScheduledTaskViewModel>(row => _ = ToggleAsync(row), row => row is { CanToggle: true } && !IsBusy);
        _localization.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Message));
    }

    public ObservableCollection<ScheduledTaskViewModel> Items { get; } = [];

    public ICommand RefreshCommand { get; }

    public ICommand UndoCommand { get; }

    public ICommand ToggleCommand { get; }

    public bool IsEmpty => Items.Count == 0 && !IsBusy;

    public bool CanUndo => _undo.Count > 0;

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
            foreach (var e in entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
                Items.Add(new ScheduledTaskViewModel(e));
            SetMessage(null);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            SetMessage("Scheduled_LoadFailed");
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanUndo));
        }
    }

    /// <summary>작업을 즉시 끈다. 성공하면 실행 취소 목록에 쌓는다.</summary>
    public async Task ToggleAsync(ScheduledTaskViewModel? row, CancellationToken ct = default)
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
                SetMessage("Scheduled_Disabled");
            }
            else
            {
                SetMessage("Scheduled_DisableFailed");
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            SetMessage("Scheduled_DisableFailed");
        }
        finally
        {
            row.IsBusy = false;
            IsBusy = false;
            OnPropertyChanged(nameof(CanUndo));
        }
    }

    /// <summary>가장 최근에 끈 작업을 되돌린다.</summary>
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
                SetMessage("Scheduled_Undone");
            }
            else
            {
                SetMessage("Scheduled_UndoFailed");
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            SetMessage("Scheduled_UndoFailed");
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanUndo));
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
        ((RelayCommand<ScheduledTaskViewModel>)ToggleCommand).RaiseCanExecuteChanged();
    }
}

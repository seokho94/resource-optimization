using System.IO;
using System.Windows.Input;
using Nimbus.Core.Scheduling;
using Nimbus.Scheduled;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;

namespace Nimbus.Ui.ViewModels;

public enum ScheduleNoticeKind
{
    LicensePaused,
    ExternalChange,
    RepeatedSkips,
    IntegrityFailed,
}

/// <summary>상태 인포바 한 개. 동작 버튼이 없으면 <see cref="ActionCommand"/>가 null이다.</summary>
public sealed record ScheduleNotice(ScheduleNoticeKind Kind, string Text, string ActionText, ICommand? ActionCommand)
{
    public bool HasAction => ActionCommand is not null;
}

/// <summary>S-12 대상 항목 한 줄. 위험도 '낮음'이 아닌 항목은 선택할 수 없다.</summary>
public sealed class ScheduleTargetViewModel : ObservableObject
{
    private bool _isSelected;

    public ScheduleTargetViewModel(ScheduleTarget target, bool selected)
    {
        Target = target;
        _isSelected = target.Selectable && selected;
    }

    public ScheduleTarget Target { get; }

    public string TargetId => Target.TargetId;

    public string Name => Target.Name;

    public bool NeedsAdmin => Target.NeedsAdmin;

    public bool IsSelectable => Target.Selectable;

    public bool IsNotTarget => !Target.Selectable;

    public event Action? SelectionChanged;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!IsSelectable)
            {
                return;
            }
            if (SetProperty(ref _isSelected, value))
            {
                SelectionChanged?.Invoke();
            }
        }
    }
}

/// <summary>시각 드롭다운 항목(30분 단위). 표시 문자열은 문화권 서식을 따르고 언어가 바뀌면 갱신된다.</summary>
public sealed class TimeOption : ObservableObject
{
    private readonly LocalizationService _localization;

    public TimeOption(LocalizationService localization, int hour, int minute)
    {
        _localization = localization;
        Hour = hour;
        Minute = minute;
        _localization.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Text));
    }

    public int Hour { get; }

    public int Minute { get; }

    public string Text => new DateTime(2000, 1, 1, Hour, Minute, 0).ToString("t", _localization.Culture);
}

/// <summary>
/// S-12 예약 설정. 마스터 토글·일정 문장·조건·대상 항목·알림을 편집해 [저장]으로 작업 스케줄러에 등록한다.
/// 시스템 범위 항목을 고른 경우에만 상승 등록(UAC 1회) 경로를 쓴다. 업셀·가격 문구는 두지 않는다(UX-6).
/// </summary>
public sealed class ScheduleViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly IScheduleService _service;
    private readonly Func<DateTime> _now;
    private readonly Action _openResult;
    private readonly Action _openSelf;
    private ScheduleStatus? _status;
    private IReadOnlyList<ScheduleTargetViewModel> _targets = [];
    private IReadOnlyList<ScheduleNotice> _notices = [];
    private bool _licenseNoticeSeen;
    private bool _isBusy;
    private bool _enabled;
    private bool _notify = true;
    private LocalizedOption<ScheduleFrequency> _frequency;
    private LocalizedOption<int> _day;
    private int _dayOfMonth = 1;
    private TimeOption _time;
    private string _saveMessage = string.Empty;
    private bool _conditionsHighlighted;

    /// <param name="openResult">머리의 [결과]: 변경 기록으로 가는 동작.</param>
    /// <param name="openSelf">[조건 보기]: 이 화면으로 가는 동작(셸 인포바에서 눌렀을 때).</param>
    public ScheduleViewModel(
        LocalizationService localization, IScheduleService service, Action openResult, Action openSelf, Func<DateTime>? now = null)
    {
        _localization = localization;
        _service = service;
        _openResult = openResult;
        _openSelf = openSelf;
        _now = now ?? (() => DateTime.Now);

        Frequencies =
        [
            new(localization, "Schedule_Freq_Daily", ScheduleFrequency.Daily),
            new(localization, "Schedule_Freq_Weekly", ScheduleFrequency.Weekly),
            new(localization, "Schedule_Freq_Monthly", ScheduleFrequency.Monthly),
        ];
        Days = [.. Enumerable.Range(0, 7).Select(d => new LocalizedOption<int>(localization, "Schedule_Day_" + d, d))];
        MonthDays = [.. Enumerable.Range(1, 28)];
        Times = [.. Enumerable.Range(0, 48).Select(i => new TimeOption(localization, i / 2, i % 2 * 30))];
        _frequency = Frequencies[1];
        _day = Days[0];
        _time = Times[6];

        SaveCommand = new RelayCommand(() => _ = SaveAsync(), () => CanSave);
        ReRegisterCommand = new RelayCommand(() => _ = ReRegisterAsync(), () => !IsBusy && _status is not null);
        ShowConditionsCommand = new RelayCommand(ShowConditions);
        ShowResultCommand = new RelayCommand(_openResult);
        _localization.PropertyChanged += (_, _) =>
        {
            if (_status is not null)
            {
                Notices = BuildNotices(_status);
                NoticesChanged?.Invoke();
            }
            OnPropertyChanged(string.Empty);
        };
    }

    public IReadOnlyList<LocalizedOption<ScheduleFrequency>> Frequencies { get; }

    public IReadOnlyList<LocalizedOption<int>> Days { get; }

    public IReadOnlyList<int> MonthDays { get; }

    public IReadOnlyList<TimeOption> Times { get; }

    public ICommand SaveCommand { get; }

    /// <summary>외부 변경 인포바의 [다시 등록]: 저장된 설정 그대로 작업을 다시 등록한다.</summary>
    public ICommand ReRegisterCommand { get; }

    /// <summary>3회 연속 건너뜀 인포바의 [조건 보기].</summary>
    public ICommand ShowConditionsCommand { get; }

    /// <summary>머리의 [결과]: 변경 기록으로 간다.</summary>
    public ICommand ShowResultCommand { get; }

    public IReadOnlyList<ScheduleTargetViewModel> Targets
    {
        get => _targets;
        private set => SetProperty(ref _targets, value);
    }

    public IReadOnlyList<ScheduleNotice> Notices
    {
        get => _notices;
        private set
        {
            _notices = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasNotices));
        }
    }

    public bool HasNotices => Notices.Count > 0;

    /// <summary>앱 시작·홈에서 보여 줄 첫 안내. 없으면 null.</summary>
    public ScheduleNotice? FirstNotice => Notices.Count > 0 ? Notices[0] : null;

    /// <summary>Notices가 바뀌었다(셸 인포바 갱신용).</summary>
    public event Action? NoticesChanged;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanSave));
                RaiseCommands();
            }
        }
    }

    /// <summary>라이선스가 Pro가 아니면 같은 화면을 읽기 전용으로 둔다.</summary>
    public bool IsEditable => _status?.Check.Health != ScheduleHealth.LicenseDisabled;

    public bool IsEnabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value))
            {
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public bool NotifyOnComplete
    {
        get => _notify;
        set => SetProperty(ref _notify, value);
    }

    public LocalizedOption<ScheduleFrequency> SelectedFrequency
    {
        get => _frequency;
        set
        {
            if (value is not null && SetProperty(ref _frequency, value))
            {
                OnPropertyChanged(nameof(IsWeekly));
                OnPropertyChanged(nameof(IsMonthly));
                OnPropertyChanged(nameof(RulePrefix));
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public LocalizedOption<int> SelectedDay
    {
        get => _day;
        set
        {
            if (value is not null && SetProperty(ref _day, value))
            {
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public int SelectedDayOfMonth
    {
        get => _dayOfMonth;
        set
        {
            if (value is >= 1 and <= 28 && SetProperty(ref _dayOfMonth, value))
            {
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public TimeOption SelectedTime
    {
        get => _time;
        set
        {
            if (value is not null && SetProperty(ref _time, value))
            {
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public bool IsWeekly => _frequency.Value == ScheduleFrequency.Weekly;

    public bool IsMonthly => _frequency.Value == ScheduleFrequency.Monthly;

    public string RulePrefix => _localization[_frequency.Value switch
    {
        ScheduleFrequency.Daily => "Schedule_Rule_Daily",
        ScheduleFrequency.Weekly => "Schedule_Rule_Weekly",
        _ => "Schedule_Rule_Monthly",
    }];

    /// <summary>세 조건은 작업 정의에 고정이라 항상 켬이다(끌 수 없다).</summary>
    public bool ConditionsAlwaysOn => true;

    public bool AreConditionsHighlighted
    {
        get => _conditionsHighlighted;
        private set => SetProperty(ref _conditionsHighlighted, value);
    }

    public bool IncludesMachineScope => Targets.Any(t => t.IsSelected && t.NeedsAdmin);

    public int SelectedCount => Targets.Count(t => t.IsSelected);

    public bool HasTargets => Targets.Count > 0;

    public bool CanSave => !IsBusy && IsEditable && _status is not null && SelectedCount > 0;

    public string SaveMessage
    {
        get => _saveMessage;
        private set
        {
            if (SetProperty(ref _saveMessage, value))
            {
                OnPropertyChanged(nameof(HasSaveMessage));
            }
        }
    }

    public bool HasSaveMessage => _saveMessage.Length > 0;

    /// <summary>시스템 범위 항목을 고르면 저장 때 UAC가 한 번 뜬다는 안내.</summary>
    public bool ShowUacNote => IncludesMachineScope;

    public string NextRunText
    {
        get
        {
            if (!_enabled)
            {
                return _localization["Schedule_NextRunOff"];
            }
            DateTime? next = ScheduleCalculator.NextRun(BuildSpec(), _now());
            return next is null
                ? _localization["Schedule_NextRunNone"]
                : Format("Schedule_NextRun", FormatDateTime(next.Value));
        }
    }

    /// <summary>마지막 실행 한 줄. 기록이 없으면 '아직 실행되지 않았습니다'.</summary>
    public string LastRunText
    {
        get
        {
            SchedulerState? state = _status?.State;
            if (state is null || state.LastRunAt is null || state.LastOutcome == ScheduledOutcome.None)
            {
                return _localization["Schedule_NeverRun"];
            }
            string when = FormatDateTime(state.LastRunAt.Value.LocalDateTime);
            string outcome = state.LastOutcome switch
            {
                ScheduledOutcome.Completed => Format("Schedule_Freed", FormatBytes(state.LastFreedBytes)),
                ScheduledOutcome.Skipped => _localization["Schedule_Outcome_Skipped"],
                ScheduledOutcome.TimedOut => _localization["Schedule_Outcome_TimedOut"],
                ScheduledOutcome.IntegrityFailed => _localization["Schedule_Outcome_Integrity"],
                ScheduledOutcome.SafetyUnavailable => _localization["Schedule_Outcome_Safety"],
                _ => _localization["Schedule_Outcome_Failed"],
            };
            return Format("Schedule_LastRun", when, outcome);
        }
    }

    /// <summary>[결과] 버튼은 실제로 실행한 기록이 있을 때만 보인다.</summary>
    public bool HasLastRun => _status?.State is { LastRunAt: not null, LastOutcome: not ScheduledOutcome.None };

    /// <summary>앱 시작 점검: 설정·기록을 읽고 등록 상태를 확인해 안내를 갱신한다. 정리 항목은 스캔하지 않는다.</summary>
    public async Task CheckAsync()
    {
        try
        {
            _status = await _service.CheckAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return;
        }
        ApplyStatus(_status);
    }

    /// <summary>화면을 열 때: 점검 + 대상 항목 스캔.</summary>
    public async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }
        IsBusy = true;
        try
        {
            await CheckAsync().ConfigureAwait(true);
            if (_status is null)
            {
                return;
            }
            IReadOnlyList<ScheduleTarget> targets = await _service.LoadTargetsAsync(CancellationToken.None).ConfigureAwait(true);
            bool explicitItems = _status.Settings.Items.Count > 0;
            Targets = [.. targets.Select(t => new ScheduleTargetViewModel(
                t, explicitItems ? _status.Settings.Items.Contains(t.TargetId) : t.DefaultSelected))];
            foreach (ScheduleTargetViewModel t in Targets)
            {
                t.SelectionChanged += RaiseSelectionState;
            }
            RaiseSelectionState();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyStatus(ScheduleStatus status)
    {
        SchedulerSettings s = status.Settings;
        _enabled = s.Enabled;
        _notify = s.Notify;
        _frequency = Frequencies.First(f => f.Value == s.Schedule.Frequency);
        _day = Days.First(d => d.Value == (s.Schedule.DaysOfWeek.Count > 0 ? s.Schedule.DaysOfWeek[0] : 0));
        _dayOfMonth = s.Schedule.DayOfMonth;
        _time = Times.LastOrDefault(t => t.Hour * 60 + t.Minute <= s.Schedule.Hour * 60 + s.Schedule.Minute) ?? Times[0];

        if (status.Check.ShowLicenseNotice)
        {
            // 안내 플래그는 상태 파일에 1회만 세워지므로, 이 세션에서는 화면이 기억한다.
            _licenseNoticeSeen = true;
        }
        Notices = BuildNotices(status);
        NoticesChanged?.Invoke();
        OnPropertyChanged(string.Empty);
        RaiseCommands();
    }

    private IReadOnlyList<ScheduleNotice> BuildNotices(ScheduleStatus status)
    {
        var list = new List<ScheduleNotice>();
        if (_licenseNoticeSeen)
        {
            list.Add(new ScheduleNotice(ScheduleNoticeKind.LicensePaused, _localization["Schedule_Notice_License"], string.Empty, null));
        }
        if (status.Check.Health == ScheduleHealth.ExternalChange)
        {
            list.Add(new ScheduleNotice(ScheduleNoticeKind.ExternalChange, _localization["Schedule_Notice_External"],
                _localization["Schedule_ReRegister"], ReRegisterCommand));
        }
        if (status.Check.RepeatedSkipNotice)
        {
            string reason = _localization[status.State.LastSkipReason switch
            {
                SkipReason.OnBattery => "Schedule_Skip_OnBattery",
                SkipReason.NotIdle => "Schedule_Skip_NotIdle",
                SkipReason.FullScreen => "Schedule_Skip_FullScreen",
                _ => "Schedule_Skip_Other",
            }];
            list.Add(new ScheduleNotice(ScheduleNoticeKind.RepeatedSkips,
                Format("Schedule_Notice_Skips", ScheduledCleanupService.RepeatedSkipThreshold, reason),
                _localization["Schedule_ShowConditions"], ShowConditionsCommand));
        }
        if (status.State.LastOutcome == ScheduledOutcome.IntegrityFailed)
        {
            list.Add(new ScheduleNotice(ScheduleNoticeKind.IntegrityFailed, _localization["Schedule_Notice_Integrity"], string.Empty, null));
        }
        return list;
    }

    /// <summary>[저장]: 화면 편집 내용으로 등록한다.</summary>
    public Task SaveAsync() => RegisterAsync(reRegister: false);

    /// <summary>[다시 등록]: 저장된 설정으로 다시 등록한다.</summary>
    public Task ReRegisterAsync() => RegisterAsync(reRegister: true);

    private async Task RegisterAsync(bool reRegister)
    {
        if (IsBusy || _status is null)
        {
            return;
        }
        // [다시 등록]은 화면 편집 내용이 아니라 저장된 설정으로 다시 등록한다.
        SchedulerSettings settings = reRegister ? _status.Settings : BuildSettings();
        bool machine = reRegister ? settings.MachineScope : IncludesMachineScope;

        IsBusy = true;
        try
        {
            ScheduleRegistrationResult result = await _service.SaveAsync(settings, machine, CancellationToken.None).ConfigureAwait(true);
            SaveMessage = _localization[result switch
            {
                ScheduleRegistrationResult.Registered => "Schedule_Saved",
                ScheduleRegistrationResult.ElevationFailed => "Schedule_SaveElevation",
                ScheduleRegistrationResult.InvalidSchedule => "Schedule_SaveInvalid",
                ScheduleRegistrationResult.LicenseRequired => "Schedule_SaveLicense",
                _ => "Schedule_SaveFailed",
            }];
            if (result == ScheduleRegistrationResult.Registered)
            {
                await CheckAsync().ConfigureAwait(true);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private SchedulerSettings BuildSettings() => new()
    {
        Enabled = _enabled,
        Notify = _notify,
        Items = [.. Targets.Where(t => t.IsSelected).Select(t => t.TargetId)],
        Schedule = BuildSpec(),
    };

    private ScheduleSpec BuildSpec() => new()
    {
        Frequency = _frequency.Value,
        Hour = _time.Hour,
        Minute = _time.Minute,
        DaysOfWeek = _frequency.Value == ScheduleFrequency.Weekly ? [_day.Value] : [],
        DayOfMonth = _dayOfMonth,
    };

    private void ShowConditions()
    {
        AreConditionsHighlighted = true;
        _openSelf();
    }

    private void RaiseSelectionState()
    {
        OnPropertyChanged(nameof(IncludesMachineScope));
        OnPropertyChanged(nameof(ShowUacNote));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasTargets));
        OnPropertyChanged(nameof(CanSave));
        RaiseCommands();
    }

    private void RaiseCommands()
    {
        ((RelayCommand)SaveCommand).RaiseCanExecuteChanged();
        ((RelayCommand)ReRegisterCommand).RaiseCanExecuteChanged();
    }

    private string FormatDateTime(DateTime value) => value.ToString("f", _localization.Culture);

    private string FormatBytes(long bytes)
    {
        double gb = bytes / (1024.0 * 1024 * 1024);
        return gb >= 1
            ? gb.ToString("0.#", _localization.Culture) + " GB"
            : (bytes / (1024.0 * 1024)).ToString("0.#", _localization.Culture) + " MB";
    }

    private string Format(string key, params object[] args) =>
        string.Format(_localization.Culture, _localization[key], args);
}

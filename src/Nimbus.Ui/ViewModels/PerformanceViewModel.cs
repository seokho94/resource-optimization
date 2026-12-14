using System.Globalization;
using System.Windows.Input;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Performance;
using Nimbus.Storage.Sessions;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.ViewModels;

/// <summary>S-14 디스크 최적화 표의 한 줄. 정상 볼륨은 상태 칸이 비고, 이상한 볼륨만 '확인 권장'과 사유를 보인다.</summary>
public sealed class DiskVolumeRowViewModel(
    LocalizationService localization, string targetId, string drive, VolumeMediaKind media, DateTimeOffset? lastOptimized,
    bool applicable, bool onBattery, ScheduledDefragStatus schedule, DateTimeOffset now)
{
    /// <summary>이 일수 넘게 최적화하지 않은 볼륨은 확인을 권한다.</summary>
    public const int StaleDays = 30;

    public string TargetId { get; } = targetId;

    public string Drive { get; } = drive;

    public bool OnBattery { get; } = onBattery;

    public bool IsApplicable { get; } = applicable;

    /// <summary>SSD는 '최적화(TRIM)'로 표기한다(자체 조각 모음을 하지 않는다).</summary>
    public string MediaText => localization[media switch
    {
        VolumeMediaKind.Ssd => "Perf_MediaSsd",
        VolumeMediaKind.Hdd => "Perf_MediaHdd",
        _ => "Perf_Unknown",
    }];

    public string LastOptimizedText => lastOptimized is not { } at ? localization["Perf_Unknown"] : AgeText(at);

    public string ScheduleText => localization[!schedule.Exists ? "Perf_ScheduleNone" : schedule.Enabled ? "Perf_ScheduleOn" : "Perf_ScheduleOff"];

    private bool ScheduleOff => schedule.Exists && !schedule.Enabled;

    private bool Stale => lastOptimized is { } at && (now - at).TotalDays >= StaleDays;

    /// <summary>예약이 꺼져 있거나 오래 최적화하지 않은 적용 대상 볼륨.</summary>
    public bool IsAbnormal => IsApplicable && (ScheduleOff || Stale);

    public string StatusText
    {
        get
        {
            if (!IsApplicable)
                return localization["Perf_NotApplicable"];
            if (!IsAbnormal)
                return string.Empty;
            var parts = new List<string>();
            if (media != VolumeMediaKind.Unknown)
                parts.Add(media == VolumeMediaKind.Ssd ? "SSD" : "HDD");
            if (lastOptimized is not null)
                parts.Add(LastOptimizedText);
            if (ScheduleOff)
                parts.Add(localization["Perf_ScheduleOffReason"]);
            return $"{localization["Perf_CheckRecommended"]} · {string.Join(" · ", parts)}";
        }
    }

    private string AgeText(DateTimeOffset at)
    {
        int days = (int)Math.Max(0, Math.Floor((now - at).TotalDays));
        return days == 0 ? localization["Perf_Today"] : string.Format(localization.Culture, localization["Perf_DaysAgo"], days);
    }
}

/// <summary>
/// S-14 성능 설정. F-23(디스크 최적화)·F-24(전원 모드)·F-25(시각 효과)·F-26(게임 모드)을 한 화면에서 보여 주고 바꾼다.
/// 변경은 S1 오케스트레이터로 적용해 이력에 남으며, [원래대로]는 이 화면에서 적용한 시각 효과 세션을 되돌린다.
/// 성능 수치를 약속하지 않고 무엇이 바뀌는지만 설명한다(N14).
/// </summary>
public sealed class PerformanceViewModel : ObservableObject
{
    private const string DiskModule = "F-23";
    private const string PowerModule = "F-24";
    private const string VisualModule = "F-25";
    private const string GameModule = "F-26";

    private readonly LocalizationService _localization;
    private readonly IModuleOrchestrator _orchestrator;
    private readonly IModuleRollbackService _rollback;
    private readonly Func<DateTimeOffset> _now;
    private readonly List<VisualUndo> _visualUndo = [];
    private IReadOnlyList<ModuleScanOutcome> _scans = [];
    private IReadOnlyList<DiskVolumeRowViewModel> _volumes = [];
    private DiskVolumeRowViewModel? _selectedVolume;
    private LocalizedOption<string>? _selectedPowerMode;
    private VisualEffectsPreset? _preset;
    private bool _gameModeEnabled = true;
    private bool _isModernStandby;
    private bool _hasVendorApp;
    private bool _overlayUnavailable;
    private bool _remoteSession;
    private bool _isBusy;
    private bool _loading;
    private string _resultText = string.Empty;

    private sealed record VisualUndo(string SessionId, IReadOnlyList<string> ItemIds);

    public PerformanceViewModel(
        LocalizationService localization, IModuleOrchestrator orchestrator, IModuleRollbackService rollback,
        Func<DateTimeOffset>? now = null)
    {
        _localization = localization;
        _orchestrator = orchestrator;
        _rollback = rollback;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        PowerModes =
        [
            new(localization, "Perf_PowerSaver", "powerSaver"),
            new(localization, "Perf_PowerBalanced", "balanced"),
            new(localization, "Perf_PowerHigh", "highPerformance"),
        ];
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        EnableScheduleCommand = new RelayCommand(() => _ = EnableScheduleAsync(), () => CanEnableSchedule);
        OptimizeNowCommand = new RelayCommand(() => _ = OptimizeNowAsync(), () => CanOptimize);
        RevertVisualEffectsCommand = new RelayCommand(() => _ = RevertVisualEffectsAsync(), () => CanRevertVisualEffects);
        _localization.PropertyChanged += (_, _) =>
        {
            RebuildVolumes();
            OnPropertyChanged(string.Empty);
        };
    }

    public ICommand RefreshCommand { get; }

    /// <summary>[예약 최적화 켜기]. 예약 작업 켜기는 롤백할 수 있다.</summary>
    public ICommand EnableScheduleCommand { get; }

    /// <summary>{Shield}[지금 최적화]. 상승 작업자로 실행한다.</summary>
    public ICommand OptimizeNowCommand { get; }

    /// <summary>시각 효과 [원래대로]. 이 화면에서 바꾼 시각 효과를 세션 롤백으로 되돌린다.</summary>
    public ICommand RevertVisualEffectsCommand { get; }

    // ---- F-23 디스크 ----

    public IReadOnlyList<DiskVolumeRowViewModel> Volumes
    {
        get => _volumes;
        private set => SetProperty(ref _volumes, value);
    }

    public bool HasVolumes => Volumes.Count > 0;

    public DiskVolumeRowViewModel? SelectedVolume
    {
        get => _selectedVolume;
        set
        {
            if (SetProperty(ref _selectedVolume, value))
                RaiseDiskChanged();
        }
    }

    /// <summary>이상한 볼륨을 골랐을 때만 [예약 최적화 켜기]·[지금 최적화]를 보인다.</summary>
    public bool ShowVolumeActions => SelectedVolume is { IsAbnormal: true };

    public bool CanEnableSchedule => !IsBusy && ShowVolumeActions && ScheduleItem is { Current.Exists: true, Proposed: not null };

    public bool CanOptimize => !IsBusy && ShowVolumeActions && SelectedVolume!.IsApplicable;

    /// <summary>선택한 볼륨의 안내 문장. 예: 'D: 예약 최적화가 꺼져 있습니다.'</summary>
    public string SelectedVolumeText => SelectedVolume is { } v && ScheduleItem is { Current.Enabled: false }
        ? string.Format(_localization.Culture, _localization["Perf_ScheduleOffNote"], v.Drive)
        : string.Empty;

    /// <summary>배터리로 작동 중일 때 최적화 전에 경고한다.</summary>
    public bool ShowBatteryWarning => Volumes.Any(v => v.OnBattery);

    private ScanItem? ScheduleItem => DiskScan?.Items.FirstOrDefault(i => i.TargetId == DiskOptimizationModule.ScheduleId);

    private ScanResult? DiskScan => _scans.FirstOrDefault(o => o.Descriptor.Id == DiskModule)?.Scan;

    // ---- F-24 전원 ----

    public IReadOnlyList<LocalizedOption<string>> PowerModes { get; }

    public LocalizedOption<string>? SelectedPowerMode
    {
        get => _selectedPowerMode;
        set
        {
            if (value is not null && SetProperty(ref _selectedPowerMode, value) && !_loading)
                _ = SetPowerModeAsync(value.Value);
        }
    }

    /// <summary>Modern Standby 기기는 구성표 대신 3단계 오버레이만 쓴다.</summary>
    public bool IsModernStandby => _isModernStandby;

    /// <summary>제조사 전원 앱이 실행 중이면 설정을 다시 바꿀 수 있다고 알린다.</summary>
    public bool ShowVendorInfoBar => _hasVendorApp;

    /// <summary>오버레이 전환이 막히면 Windows 설정으로 안내한다(ms-settings:powersleep).</summary>
    public bool ShowPowerFallback => _overlayUnavailable;

    // ---- F-25 시각 효과 ----

    public bool IsDefaultPreset
    {
        get => _preset == VisualEffectsPreset.Default;
        set => SelectPreset(VisualEffectsPreset.Default, value);
    }

    public bool IsBalancedPreset
    {
        get => _preset == VisualEffectsPreset.Balanced;
        set => SelectPreset(VisualEffectsPreset.Balanced, value);
    }

    public bool IsPerformancePreset
    {
        get => _preset == VisualEffectsPreset.Performance;
        set => SelectPreset(VisualEffectsPreset.Performance, value);
    }

    public bool CanRevertVisualEffects => !IsBusy && _visualUndo.Count > 0;

    /// <summary>원격 세션에서는 일부 효과가 이미 꺼져 있어 달라 보일 수 있다.</summary>
    public bool ShowRemoteSessionNote => _remoteSession;

    /// <summary>현재 프리셋이 끄는 항목(펼침 안). 기본이면 비어 있다.</summary>
    public string DisabledEffectsText
    {
        get
        {
            var definition = VisualEffectsPresets.Definition(_preset ?? VisualEffectsPreset.Balanced);
            var names = VisualEffectsPresets.Settings.Where(s => !definition[s.Id]).Select(s => _localization["Perf_Effect_" + s.Id]);
            return string.Join(", ", names);
        }
    }

    public string PresetDescription => _preset switch
    {
        VisualEffectsPreset.Default => _localization["Perf_PresetDefaultNote"],
        VisualEffectsPreset.Balanced => _localization["Perf_PresetBalancedNote"],
        VisualEffectsPreset.Performance => _localization["Perf_PresetPerformanceNote"],
        _ => _localization["Perf_PresetCustomNote"],
    };

    // ---- F-26 게임 모드 ----

    public bool IsGameModeEnabled
    {
        get => _gameModeEnabled;
        set
        {
            if (SetProperty(ref _gameModeEnabled, value) && !_loading)
                _ = SetGameModeAsync(value);
        }
    }

    // ---- 공통 ----

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
                RaiseCommandsChanged();
        }
    }

    public string ResultText
    {
        get => _resultText;
        private set
        {
            if (SetProperty(ref _resultText, value))
                OnPropertyChanged(nameof(HasResult));
        }
    }

    public bool HasResult => ResultText.Length > 0;

    public async Task LoadAsync()
    {
        if (IsBusy)
            return;
        IsBusy = true;
        try
        {
            await ScanCoreAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ResultText = _localization["Perf_LoadFailed"];
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task EnableScheduleAsync() =>
        ApplyAsync(DiskModule, [DiskOptimizationModule.ScheduleId], new Dictionary<string, string>());

    public Task OptimizeNowAsync() => SelectedVolume is { } volume
        ? ApplyAsync(DiskModule, [volume.TargetId], new Dictionary<string, string>())
        : Task.CompletedTask;

    public Task SetPowerModeAsync(string mode) =>
        ApplyAsync(PowerModule, [PowerModeModule.ItemId], new Dictionary<string, string> { [PowerModeModule.ModeOption] = mode });

    public Task SetGameModeAsync(bool enabled) =>
        ApplyAsync(GameModule, [GameModeModule.ItemId], new Dictionary<string, string> { [GameModeModule.EnabledOption] = enabled ? "1" : "0" });

    public Task SetVisualEffectsPresetAsync(VisualEffectsPreset preset) =>
        ApplyAsync(VisualModule, [.. VisualEffectsPresets.Settings.Select(s => s.Id)],
            new Dictionary<string, string> { [VisualEffectsPresets.PresetOption] = preset.ToString().ToLowerInvariant() });

    /// <summary>[원래대로]: 이 화면에서 시각 효과를 바꾼 세션을 최근 것부터 되돌린다.</summary>
    public async Task RevertVisualEffectsAsync()
    {
        if (IsBusy || _visualUndo.Count == 0)
            return;
        IsBusy = true;
        try
        {
            int failed = 0;
            foreach (VisualUndo undo in Enumerable.Reverse(_visualUndo).ToList())
            {
                SessionRollbackResult result = await _rollback.RollbackAsync(VisualModule, undo.SessionId, undo.ItemIds, CancellationToken.None);
                bool ok = result.Items.Count > 0 && result.AllRolledBack;
                if (ok)
                    _visualUndo.Remove(undo);
                else
                    failed++;
            }
            ResultText = _localization[failed == 0 ? "Perf_Reverted" : "Perf_RevertFailed"];
            await ScanCoreAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ResultText = _localization["Perf_RevertFailed"];
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SelectPreset(VisualEffectsPreset preset, bool selected)
    {
        if (!selected || _loading || _preset == preset)
            return;
        _ = SetVisualEffectsPresetAsync(preset);
    }

    private async Task ApplyAsync(string moduleId, IReadOnlyList<string> targetIds, IReadOnlyDictionary<string, string> options)
    {
        ModuleScanOutcome? outcome = _scans.FirstOrDefault(o => o.Descriptor.Id == moduleId && o.Scan is not null);
        if (IsBusy || outcome is null)
            return;
        IsBusy = true;
        try
        {
            var selections = new Dictionary<string, Selection> { [moduleId] = new(targetIds, options, SelectionSource.Manual) };
            ApplyPlan plan = await _orchestrator.PreviewAsync(_scans, selections, null, CancellationToken.None);
            if (plan.ChangeCount == 0)
            {
                ResultText = _localization["Perf_NothingToChange"];
            }
            else
            {
                ApplyReport report = await _orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, CancellationToken.None);
                if (moduleId == VisualModule)
                    RememberVisualUndo(report);
                ResultText = Describe(report);
            }
            await ScanCoreAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ResultText = _localization["Perf_Failed"];
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RememberVisualUndo(ApplyReport report)
    {
        foreach (SessionRecord session in report.UserSessions)
        {
            var ids = session.Items.Where(i => i.ModuleId == VisualModule && i.State == ItemState.Verified).Select(i => i.ItemId).ToList();
            if (ids.Count > 0)
                _visualUndo.Add(new VisualUndo(session.SessionId, ids));
        }
    }

    private string Describe(ApplyReport report)
    {
        if (report.Machine.Status == MachineApplyStatus.ElevationDeclined)
            return _localization["Perf_ElevationDeclined"];
        if (report.Machine.Status is MachineApplyStatus.Unavailable or MachineApplyStatus.Cancelled
            || (report.Machine.Status == MachineApplyStatus.Completed && !report.Machine.Ok))
            return _localization["Perf_Failed"];
        return report.UserFailed > 0 ? _localization["Perf_Failed"] : _localization["Perf_Applied"];
    }

    private async Task ScanCoreAsync()
    {
        IReadOnlyList<ModuleScanOutcome> all = await _orchestrator.ScanAsync(null, CancellationToken.None);
        _scans = [.. all.Where(o => o.Descriptor.Category == ModuleCategory.Performance)];
        _loading = true;
        try
        {
            ReadDisk();
            ReadPower();
            ReadVisualEffects();
            ReadGameMode();
        }
        finally
        {
            _loading = false;
        }
        OnPropertyChanged(string.Empty);
        RaiseCommandsChanged();
    }

    private void ReadDisk()
    {
        string? selectedDrive = SelectedVolume?.Drive;
        RebuildVolumes();
        _selectedVolume = Volumes.FirstOrDefault(v => v.Drive == selectedDrive);
    }

    private void RebuildVolumes()
    {
        string? selectedDrive = _selectedVolume?.Drive;
        ScanResult? scan = DiskScan;
        var rows = new List<DiskVolumeRowViewModel>();
        if (scan is not null)
        {
            ScanItem? schedule = ScheduleItem;
            var status = new ScheduledDefragStatus(schedule?.Current?.Exists == true, schedule?.Current?.Enabled == true);
            DateTimeOffset now = _now();
            foreach (ScanItem item in scan.Items.Where(i => i.TargetId.StartsWith(DiskOptimizationModule.VolumePrefix, StringComparison.Ordinal)))
            {
                var details = item.Details ?? new Dictionary<string, string>();
                Enum.TryParse(details.GetValueOrDefault(DiskOptimizationModule.DetailMedia), out VolumeMediaKind media);
                DateTimeOffset? last = DateTimeOffset.TryParse(details.GetValueOrDefault(DiskOptimizationModule.DetailLastOptimized),
                    CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : null;
                rows.Add(new DiskVolumeRowViewModel(
                    _localization, item.TargetId, item.DisplayNameLiteral ?? item.TargetId, media, last,
                    !item.Badges.Contains(DiskOptimizationModule.NotApplicableBadge),
                    item.Badges.Contains(DiskOptimizationModule.OnBatteryBadge), status, now));
            }
        }
        Volumes = rows;
        _selectedVolume = rows.FirstOrDefault(v => v.Drive == selectedDrive);
        RaiseDiskChanged();
    }

    private void ReadPower()
    {
        ModuleScanOutcome? outcome = _scans.FirstOrDefault(o => o.Descriptor.Id == PowerModule);
        ScanItem? item = outcome?.Scan?.Items.FirstOrDefault(i => i.TargetId == PowerModeModule.ItemId);
        _isModernStandby = item?.Badges.Contains(PowerModeModule.ModernStandbyBadge) == true;
        _hasVendorApp = item?.Badges.Contains(PowerModeModule.VendorAppBadge) == true;
        _overlayUnavailable = outcome?.Scan?.Issues.Any(i => i.Code == "F24.OverlayUnavailable") == true;

        var guids = _isModernStandby ? PowerModeModule.OverlayGuids : PowerModeModule.SchemeGuids;
        string? mode = item?.Current is { Exists: true, Data: { } data } && Guid.TryParse(data, out Guid current)
            ? guids.FirstOrDefault(g => g.Value == current).Key
            : null;
        _selectedPowerMode = PowerModes.FirstOrDefault(p => p.Value == mode);
    }

    private void ReadVisualEffects()
    {
        ScanResult? scan = _scans.FirstOrDefault(o => o.Descriptor.Id == VisualModule)?.Scan;
        var state = new Dictionary<string, bool>();
        foreach (ScanItem item in scan?.Items ?? [])
        {
            if (item.Current is { } current)
                state[item.TargetId] = VisualEffectsModule.IsOn(current);
        }
        _preset = state.Count == VisualEffectsPresets.Settings.Count ? VisualEffectsPresets.Detect(state) : null;
        _remoteSession = scan?.Items.Any(i => i.Badges.Contains(VisualEffectsModule.RemoteSessionBadge)) == true;
    }

    private void ReadGameMode()
    {
        ScanItem? item = _scans.FirstOrDefault(o => o.Descriptor.Id == GameModule)?.Scan?.Items.FirstOrDefault(i => i.TargetId == GameModeModule.ItemId);
        // 값이 없으면 기본(켜짐)이다.
        _gameModeEnabled = item?.Current is not { } current || GameModeModule.IsEnabled(current);
    }

    private void RaiseDiskChanged()
    {
        OnPropertyChanged(nameof(Volumes));
        OnPropertyChanged(nameof(HasVolumes));
        OnPropertyChanged(nameof(SelectedVolume));
        OnPropertyChanged(nameof(ShowVolumeActions));
        OnPropertyChanged(nameof(SelectedVolumeText));
        OnPropertyChanged(nameof(ShowBatteryWarning));
        RaiseCommandsChanged();
    }

    private void RaiseCommandsChanged()
    {
        ((RelayCommand)RefreshCommand).RaiseCanExecuteChanged();
        ((RelayCommand)EnableScheduleCommand).RaiseCanExecuteChanged();
        ((RelayCommand)OptimizeNowCommand).RaiseCanExecuteChanged();
        ((RelayCommand)RevertVisualEffectsCommand).RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanEnableSchedule));
        OnPropertyChanged(nameof(CanOptimize));
        OnPropertyChanged(nameof(CanRevertVisualEffects));
    }
}

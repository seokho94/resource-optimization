using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Nimbus.Core.History;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;

namespace Nimbus.Ui.ViewModels;

/// <summary>
/// S-02 홈 / 상태 대시보드. S7 상태 요약(F-16·F-22)을 카드로 보여 주고 원클릭 스캔으로 들어가는 버튼을 둔다.
/// 결제·업셀 문구는 두지 않는다(UX-6).
/// </summary>
public sealed partial class HomeViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly IHomeStatusSource _source;
    private readonly Action _startScan;
    private HealthSnapshot? _health;
    private SessionRecord? _lastSession;
    private readonly IHomeInsightSource _insights;
    private readonly IRiskySettingRestorer _restorer;
    private readonly Action<string> _openLink;
    private readonly TimeSpan _insightTimeout;
    private Nimbus.Ui.Services.Win10CardInfo? _win10;
    private bool _win10Failed;
    private Nimbus.Ui.Services.DiskTileInfo? _disk;
    private bool _diskFailed;
    private RiskySettingViewModel? _pendingRestore;
    private string _restoreResult = string.Empty;

    public HomeViewModel(
        LocalizationService localization, IHomeStatusSource source, Action startScan,
        IHomeInsightSource? insights = null, IRiskySettingRestorer? restorer = null, Action? openPerformance = null,
        Action<string>? openLink = null, TimeSpan? insightTimeout = null, Action? openMemoryWhyNot = null)
    {
        _localization = localization;
        _source = source;
        _startScan = startScan;
        _insights = insights ?? new EmptyHomeInsightSource();
        _restorer = restorer ?? new NoRiskySettingRestorer();
        _openLink = openLink ?? (_ => { });
        _insightTimeout = insightTimeout ?? DefaultInsightTimeout;
        OpenPerformanceCommand = new RelayCommand(() => openPerformance?.Invoke());
        OpenMemoryWhyNotCommand = new RelayCommand(() => openMemoryWhyNot?.Invoke());
        OpenGuideCommand = new RelayCommand(() => _openLink(BiosGuideUrl));
        CheckTpmElevatedCommand = new RelayCommand(() => _ = LoadWin10Async(true));
        RequestRestoreCommand = new RelayCommand<RiskySettingViewModel>(r => PendingRestore = r);
        ConfirmRestoreCommand = new RelayCommand(() => _ = ConfirmRestoreAsync(), () => PendingRestore is not null);
        CancelRestoreCommand = new RelayCommand(() => PendingRestore = null);
        StartScanCommand = new RelayCommand(_startScan);
        RefreshCommand = new RelayCommand(Refresh);
        _localization.PropertyChanged += OnLocalizationChanged;
        Refresh();
    }

    public ICommand StartScanCommand { get; }

    public ICommand RefreshCommand { get; }

    /// <summary>상태와 최근 이력을 다시 읽는다.</summary>
    public void Refresh()
    {
        _health = _source.CaptureHealth();
        _lastSession = _source.LastApplySession();
        OnPropertyChanged(string.Empty);
        InsightsTask = Task.WhenAll(LoadWin10Async(false), LoadDiskAsync());
    }

    // ---- 상태 요약 카드 ----

    public bool HasHealth => _health is not null;

    public bool HasNoHealth => _health is null;

    public string DiskText => _health is { } h
        ? Format("Home_DiskValue", FormatBytes(h.DiskFreeBytes), FormatBytes(h.DiskTotalBytes), h.SystemVolume)
        : Unknown;

    /// <summary>디스크 사용률(0~100). 진행 막대용.</summary>
    public double DiskUsedPercent => _health is { DiskTotalBytes: > 0 } h
        ? Math.Round(100.0 * (h.DiskTotalBytes - h.DiskFreeBytes) / h.DiskTotalBytes, 1)
        : 0;

    public string MemoryText => _health is { } h
        ? Format("Home_MemoryValue", FormatBytes(h.MemoryAvailableBytes), FormatBytes(h.MemoryTotalBytes))
        : Unknown;

    public double MemoryUsedPercent => _health is { MemoryTotalBytes: > 0 } h
        ? Math.Round(100.0 * (h.MemoryTotalBytes - h.MemoryAvailableBytes) / h.MemoryTotalBytes, 1)
        : 0;

    public string StartupText => _health is { } h ? Format("Home_StartupValue", h.StartupItemCount) : Unknown;

    public string UptimeText
    {
        get
        {
            if (_health is not { } h) return Unknown;
            var up = TimeSpan.FromSeconds(h.UptimeSeconds);
            return Format("Home_UptimeValue", (int)up.TotalDays, up.Hours, up.Minutes);
        }
    }

    // ---- 안정성 지표 카드(F-22): 읽지 못한 값은 0건과 구분해 '확인 불가'로 보여 준다 ----

    public string StabilityTitle => Format("Home_StabilityTitle", _health?.StabilityWindowDays ?? 30);

    public string UnexpectedShutdownsText => CountText(_health?.UnexpectedShutdowns);

    public string DiskErrorsText => CountText(_health?.DiskErrors);

    public string AppCrashesText => CountText(_health?.AppCrashes);

    // ---- 최근 정리 결과 카드 ----

    public bool HasLastResult => _lastSession is not null;

    public bool HasNoLastResult => _lastSession is null;

    public string LastResultText => _lastSession is { } s
        ? Format("Home_LastResultValue",
            s.StartedAt.ToLocalTime().ToString("g", _localization.Culture),
            s.Result?.Succeeded ?? 0, s.Result?.Skipped ?? 0, (s.Result?.Failed ?? 0) + (s.Result?.NeedsAttention ?? 0))
        : _localization["Home_LastResultNone"];

    /// <summary>적용 전후 여유 공간 차이(해제된 용량). 기록이 없으면 빈 문자열.</summary>
    public string LastFreedText => _lastSession?.FreeSpace is { } f && f.AfterBytes > f.BeforeBytes
        ? Format("Home_LastFreedValue", FormatBytes(f.AfterBytes - f.BeforeBytes))
        : string.Empty;

    public bool HasLastFreed => LastFreedText.Length > 0;

    // ---- 복원 지점 카드 ----

    public string RestorePointText
    {
        get
        {
            var info = _lastSession?.RestorePoint;
            if (info is null) return _localization["Home_RestoreNone"];
            return info.Status switch
            {
                Nimbus.Core.History.RestorePointStatus.Created => Dated("Home_RestoreCreated", info.CreatedAt),
                Nimbus.Core.History.RestorePointStatus.ReusedRecent => Dated("Home_RestoreReused", info.CreatedAt),
                Nimbus.Core.History.RestorePointStatus.Disabled => _localization["Home_RestoreDisabled"],
                Nimbus.Core.History.RestorePointStatus.SkippedByUser => _localization["Home_RestoreSkipped"],
                _ => _localization["Home_RestoreFailed"],
            };
        }
    }

    private string Dated(string key, DateTimeOffset? at) =>
        at is { } t ? Format(key, t.ToLocalTime().ToString("g", _localization.Culture)) : _localization["Home_RestoreNone"];

    private string Unknown => _localization["Home_Unknown"];

    private string CountText(int? count) =>
        count is { } c ? Format("Home_CountValue", c) : Unknown;

    private string Format(string key, params object[] args) =>
        string.Format(_localization.Culture, _localization[key], args);

    private string FormatBytes(long bytes)
    {
        double gb = bytes / (1024.0 * 1024 * 1024);
        return gb >= 1
            ? gb.ToString("0.#", _localization.Culture) + " GB"
            : (bytes / (1024.0 * 1024)).ToString("0", _localization.Culture) + " MB";
    }

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(string.Empty);
}

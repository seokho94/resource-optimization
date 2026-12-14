using System.Windows.Input;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Modules.Health;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;

namespace Nimbus.Ui.ViewModels;

// 홈 확장: F-17 Windows 10 점검 카드와 디스크 상태 타일. 각 수집은 독립 제한 시간으로 돌고, 실패하면 해당 카드만 '정보를 가져오지 못함'이 된다.
public sealed partial class HomeViewModel
{
    /// <summary>느린 수집(F-17·디스크 타일)의 기본 제한 시간. 넘으면 해당 카드만 실패로 표시한다.</summary>
    public static readonly TimeSpan DefaultInsightTimeout = TimeSpan.FromSeconds(10);

    public const string BiosGuideUrl = "https://support.microsoft.com/windows/enable-tpm-2-0-on-your-pc-1fd5a332-360d-4f46-a1e7-ae6b0c90645c";

    /// <summary>지금 진행 중인 느린 수집. 홈 첫 표시는 기다리지 않고, 테스트가 끝을 기다린다.</summary>
    public Task InsightsTask { get; private set; } = Task.CompletedTask;

    public ICommand OpenPerformanceCommand { get; }

    public ICommand OpenGuideCommand { get; }

    /// <summary>F-27: 설정 > 도움말의 '메모리(RAM) 정리' 행을 펼친 채로 연다.</summary>
    public ICommand OpenMemoryWhyNotCommand { get; }

    /// <summary>'관리자 권한으로 확인': TPM 조회를 상승 권한으로 다시 한다.</summary>
    public ICommand CheckTpmElevatedCommand { get; }

    /// <summary>'원상 복구' 버튼. 바로 실행하지 않고 확인 단계(<see cref="PendingRestore"/>)만 연다.</summary>
    public ICommand RequestRestoreCommand { get; }

    /// <summary>확인 단계의 [확인]. 이 명령을 거친 뒤에만 복구가 실행된다.</summary>
    public ICommand ConfirmRestoreCommand { get; }

    public ICommand CancelRestoreCommand { get; }

    public static void OpenInBrowser(string url) => Nimbus.Platform.Windows.Info.SafeUriLauncher.TryOpenHttps(url);

    // ---- F-17 카드: Windows 10에서만 보인다 ----

    public bool IsWin10CardVisible => _win10 is not null || _win10Failed;

    public bool IsWin10Failed => _win10Failed;

    public bool IsWin10Ready => _win10 is not null;

    public string FetchFailedText => _localization["Home_FetchFailed"];

    public string SupportText => _win10 is { } w
        ? Format(w.Report.OsSupport switch
        {
            OsSupportState.Supported => "Home_Win10SupportSupported",
            OsSupportState.EsuPeriod => "Home_Win10SupportEsu",
            _ => "Home_Win10SupportEnded",
        }, w.Report.EndOfSupport.ToString("D", _localization.Culture), w.Report.ConsumerEsuEnd.ToString("D", _localization.Culture))
        : string.Empty;

    public IReadOnlyList<RequirementViewModel> Requirements => _win10 is { } w
        ? [.. w.Report.Requirements.Select(r => new RequirementViewModel(_localization, r))]
        : [];

    public bool IsManaged => _win10?.IsManaged == true;

    public string ManagedText => _localization["Home_Win10Managed"];

    public IReadOnlyList<RiskySettingViewModel> RiskySettings => _win10 is { IsManaged: false } w
        ? [.. w.RiskySettings.Select(r => new RiskySettingViewModel(r.TargetId, RiskyName(r)))]
        : [];

    public bool HasRiskySettings => RiskySettings.Count > 0;

    /// <summary>사용자 확인을 기다리는 복구 대상. null이면 확인 단계가 닫혀 있다.</summary>
    public RiskySettingViewModel? PendingRestore
    {
        get => _pendingRestore;
        private set
        {
            if (SetProperty(ref _pendingRestore, value))
            {
                OnPropertyChanged(nameof(HasPendingRestore));
                OnPropertyChanged(nameof(RestoreConfirmText));
                (ConfirmRestoreCommand as RelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasPendingRestore => _pendingRestore is not null;

    public string RestoreConfirmText => _pendingRestore is { } p ? Format("Home_RiskyConfirm", p.Name) : string.Empty;

    public string RollbackWarningText => _localization["Home_RiskyRollbackWarning"];

    public string RestoreResultText
    {
        get => _restoreResult;
        private set
        {
            if (SetProperty(ref _restoreResult, value))
                OnPropertyChanged(nameof(HasRestoreResult));
        }
    }

    public bool HasRestoreResult => _restoreResult.Length > 0;

    private string RiskyName(RiskySettingInfo info) => info.TargetId switch
    {
        Win10ReadinessModule.WuauservItemId => _localization["Home_Risky_wuauserv"],
        Win10ReadinessModule.AntiSpywareItemId => _localization["Home_Risky_antiSpyware"],
        Win10ReadinessModule.RealtimeItemId => _localization["Home_Risky_realtime"],
        _ => info.Name,
    };

    private async Task LoadWin10Async(bool useElevatedTpm)
    {
        var (ok, info) = await RunIsolatedAsync(ct => _insights.CaptureWin10Async(useElevatedTpm, ct));
        _win10 = ok ? info : null;
        _win10Failed = !ok;
        foreach (var name in new[]
        {
            nameof(IsWin10CardVisible), nameof(IsWin10Failed), nameof(IsWin10Ready), nameof(SupportText), nameof(Requirements),
            nameof(IsManaged), nameof(RiskySettings), nameof(HasRiskySettings),
        })
        {
            OnPropertyChanged(name);
        }
    }

    private async Task ConfirmRestoreAsync()
    {
        if (_pendingRestore is not { } item)
            return;
        PendingRestore = null;
        bool ok;
        try
        {
            ok = await _restorer.RestoreAsync(item.TargetId, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ok = false;
        }

        RestoreResultText = _localization[ok ? "Home_RiskyDone" : "Home_RiskyFailed"];
        if (ok)
            await LoadWin10Async(false);
    }

    // ---- 디스크 상태 타일(F-23 수집기) ----

    public bool IsDiskFailed => _diskFailed;

    public bool HasDiskTile => _disk is not null;

    public string DiskMediaText => _disk?.Media switch
    {
        VolumeMediaKind.Ssd => "SSD",
        VolumeMediaKind.Hdd => "HDD",
        _ => Unknown,
    };

    public string DiskLastOptimizedText
    {
        get
        {
            if (_disk is not { Applicable: true, LastOptimizedUtc: { } at })
                return Unknown;
            int days = (int)Math.Max(0, Math.Floor((DateTimeOffset.UtcNow - at).TotalDays));
            return days == 0 ? _localization["Home_DiskToday"] : Format("Home_DiskDaysAgo", days);
        }
    }

    public string DiskTrimText => _disk?.TrimEnabled is { } t ? _localization[t ? "Home_DiskTrimOn" : "Home_DiskTrimOff"] : Unknown;

    public bool DiskNeedsAction => _disk?.NeedsAction == true;

    public string DiskStatusText => _localization[DiskNeedsAction ? "Home_DiskActionNeeded" : "Home_DiskOk"];

    private async Task LoadDiskAsync()
    {
        var (ok, info) = await RunIsolatedAsync(ct => _insights.CaptureDiskAsync(ct));
        _disk = ok ? info : null;
        _diskFailed = !ok;
        foreach (var name in new[]
        {
            nameof(IsDiskFailed), nameof(HasDiskTile), nameof(DiskMediaText), nameof(DiskLastOptimizedText), nameof(DiskTrimText),
            nameof(DiskNeedsAction), nameof(DiskStatusText),
        })
        {
            OnPropertyChanged(name);
        }
    }

    /// <summary>수집 하나를 별도 스레드에서 독립 제한 시간으로 실행한다. 예외·시간 초과는 실패로만 알리고 다른 카드에 번지지 않는다.</summary>
    private async Task<(bool Ok, T? Value)> RunIsolatedAsync<T>(Func<CancellationToken, Task<T>> work)
    {
        using var cts = new CancellationTokenSource(_insightTimeout);
        Task<T> task = Task.Run(() => work(cts.Token));
        using var timer = new CancellationTokenSource();
        Task finished = await Task.WhenAny(task, Task.Delay(_insightTimeout, timer.Token));
        timer.Cancel();
        if (finished != task)
        {
            cts.Cancel();
            _ = task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            return (false, default);
        }

        try
        {
            return (true, await task);
        }
        catch (Exception)
        {
            return (false, default);
        }
    }
}

/// <summary>Windows 11 요건 한 줄. 확인 불가에는 BIOS 안내 링크를, TPM이 확인 불가면 '관리자 권한으로 확인'을 붙인다.</summary>
public sealed class RequirementViewModel(LocalizationService localization, RequirementResult result)
{
    public string Id => result.Id;

    public RequirementVerdict Verdict => result.Verdict;

    public string Name => localization["Home_Req_" + result.Id];

    public string VerdictText => localization[result.Verdict switch
    {
        RequirementVerdict.Met => "Home_VerdictMet",
        RequirementVerdict.NotMet => "Home_VerdictNotMet",
        _ => "Home_VerdictUnknown",
    }];

    public bool ShowBiosGuide => result.Verdict == RequirementVerdict.Unknown;

    public bool ShowElevatedCheck => result.Verdict == RequirementVerdict.Unknown && result.Id == "tpm";
}

public sealed record RiskySettingViewModel(string TargetId, string Name);

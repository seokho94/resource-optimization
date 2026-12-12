using System.Windows.Input;
using Nimbus.Modules.AppUpdate;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;

namespace Nimbus.Ui.ViewModels;

/// <summary>S-10 업데이트가 있는 앱 한 줄. 명령 복사와 Store 열기만 있고 실행 명령은 없다.</summary>
public sealed class UpdateItemViewModel
{
    public UpdateItemViewModel(AppUpdateItem item, IClipboardService clipboard, ILinkLauncher links)
    {
        Item = item;
        CopyCommand = new RelayCommand(() => clipboard.SetText(item.UpgradeCommand));
        OpenStoreCommand = new RelayCommand(() => links.Open(AppUpdateGuide.StoreUri), () => item.OpenStore);
    }

    public AppUpdateItem Item { get; }

    public string Name => Item.Name;

    public string InstalledVersion => Item.InstalledVersion;

    public string AvailableVersion => Item.AvailableVersion;

    public string Command => Item.UpgradeCommand;

    public bool ShowStoreButton => Item.OpenStore;

    public ICommand CopyCommand { get; }

    public ICommand OpenStoreCommand { get; }
}

/// <summary>
/// S-10 앱 업데이트 안내. S9(F-12) 결과로 업데이트가 있는 앱을 현재/새 버전과 함께 보여 주고,
/// 명령 복사·Store 열기만 제공한다. 이 앱은 업데이트를 실행하지 않으므로 설치/업데이트 실행 명령은 두지 않는다.
/// </summary>
public sealed class UpdatesViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly AppUpdateGuide _guide;
    private readonly IClipboardService _clipboard;
    private readonly ILinkLauncher _links;
    private AppUpdateReport? _report;
    private IReadOnlyList<UpdateItemViewModel> _items = [];
    private bool _isBusy;

    public UpdatesViewModel(LocalizationService localization, AppUpdateGuide guide, IClipboardService clipboard, ILinkLauncher links)
    {
        _localization = localization;
        _guide = guide;
        _clipboard = clipboard;
        _links = links;
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        CopyAllCommand = new RelayCommand(
            () => _clipboard.SetText(_report!.UpgradeAllCommand!),
            () => _report?.UpgradeAllCommand is not null);
        OpenStoreCommand = new RelayCommand(() => _links.Open(AppUpdateGuide.StoreUri));
        OpenAppInstallerCommand = new RelayCommand(() => _links.Open(AppUpdateGuide.AppInstallerUri), () => IsUnavailable);
        _localization.PropertyChanged += (_, _) => OnPropertyChanged(string.Empty);
    }

    public ICommand RefreshCommand { get; }

    /// <summary>['winget upgrade --all' 복사].</summary>
    public ICommand CopyAllCommand { get; }

    /// <summary>[Microsoft Store 열기](다운로드 및 업데이트).</summary>
    public ICommand OpenStoreCommand { get; }

    /// <summary>winget을 쓸 수 없을 때 '앱 설치 관리자' 페이지를 연다.</summary>
    public ICommand OpenAppInstallerCommand { get; }

    public IReadOnlyList<UpdateItemViewModel> Items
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
                ((RelayCommand)RefreshCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasUpdates => Items.Count > 0;

    public bool IsUnavailable => _report?.Status == AppUpdateStatus.Unavailable;

    public string StatusText => _report?.Status switch
    {
        AppUpdateStatus.Available => string.Format(_localization.Culture, _localization["Updates_Count"], Items.Count),
        AppUpdateStatus.UpToDate => _localization["Updates_UpToDate"],
        AppUpdateStatus.Unavailable => _report.FallbackGuide ?? _localization["Updates_Unavailable"],
        _ => string.Empty,
    };

    /// <summary>docs/guides/app-update.md 요약.</summary>
    public string GuideText => _localization["Updates_Guide"];

    public async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }
        IsBusy = true;
        try
        {
            // COM 조회는 느릴 수 있어 화면 스레드 밖에서 실행한다(읽기 전용).
            _report = await Task.Run(_guide.Check);
            Items = [.. _report.Items.Select(i => new UpdateItemViewModel(i, _clipboard, _links))];
        }
        finally
        {
            IsBusy = false;
        }
        OnPropertyChanged(string.Empty);
        ((RelayCommand)CopyAllCommand).RaiseCanExecuteChanged();
        ((RelayCommand)OpenAppInstallerCommand).RaiseCanExecuteChanged();
    }
}

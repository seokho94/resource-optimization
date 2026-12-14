using System.Resources;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Registry;
using Nimbus.Modules.Performance;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Testing.Fakes;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.Services.Orchestration;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>S-14: 디스크 표(SSD 표기·정상 볼륨 빈 상태), 시각 효과 [원래대로]의 세션 롤백, 상승 작업자로 가는 디스크 최적화를 확인한다.</summary>
public sealed class PerformanceViewModelTests : IDisposable
{
    private const string SchedulePath = @"\Microsoft\Windows\Defrag\ScheduledDefrag";

    private const string LastOptimizedKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Defrag\VolumeLastOptimized";

    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-perf-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new();
    private readonly RecordingChannel _channel = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private sealed class RecordingChannel : IElevatedBatchChannel
    {
        public List<ApplyBatchPayload> Batches { get; } = [];

        public Task<ElevatedBatchResult> ApplyBatchAsync(ApplyBatchPayload payload, Action<IpcProgress>? onProgress, CancellationToken ct)
        {
            Batches.Add(payload);
            return Task.FromResult(new ElevatedBatchResult(ElevatedBatchStatus.Completed, new IpcResponse { Seq = 1, Ok = true }));
        }
    }

    private sealed class RecordingRollback(IModuleRollbackService inner) : IModuleRollbackService
    {
        public List<(string ModuleId, string SessionId, IReadOnlyList<string> ItemIds)> Calls { get; } = [];

        public Task<SessionRollbackResult> RollbackAsync(string moduleId, string sessionId, IReadOnlyList<string> itemIds, CancellationToken ct)
        {
            Calls.Add((moduleId, sessionId, itemIds));
            return inner.RollbackAsync(moduleId, sessionId, itemIds, ct);
        }
    }

    private static byte[] FileTime(DateTimeOffset at) => BitConverter.GetBytes(at.ToFileTime());

    /// <summary>C: SSD(3일 전, 정상), D: HDD(41일 전, 이상), E: ReFS(대상 아님). 예약 작업은 <paramref name="scheduleEnabled"/>.</summary>
    private void SeedDisks(bool scheduleEnabled)
    {
        _env.Volumes.Add("C:", "NTFS", VolumeMediaKind.Ssd).Add("D:", "NTFS", VolumeMediaKind.Hdd).Add("E:", "ReFS", VolumeMediaKind.Ssd);
        _env.Tasks.Add(SchedulePath, "<Task/>", enabled: scheduleEnabled);
        DateTimeOffset now = _env.Clock.UtcNow;
        _env.Registry.Seed("HKLM", "64", LastOptimizedKey, "C:", "REG_QWORD", FileTime(now.AddDays(-3)));
        _env.Registry.Seed("HKLM", "64", LastOptimizedKey, "D:", "REG_QWORD", FileTime(now.AddDays(-41)));
    }

    private (PerformanceViewModel Vm, RecordingRollback Rollback) Create(string lang = "ko-KR")
    {
        ModuleRegistry registry = AppComposition.CreateRegistry();
        var sessions = new ModuleSessionService(new HistoryStore(_root), SessionScope.User, _ => _env.CreateMutationContext());
        var orchestrator = new ModuleOrchestrator(registry, _env.CreateScanContext, _env.CreatePreviewContext(), sessions, _channel, _env.Clock);
        var rollback = new RecordingRollback(new ModuleRollbackService(registry, sessions));
        var localization = new LocalizationService(Resources, System.Globalization.CultureInfo.GetCultureInfo(lang));
        return (new PerformanceViewModel(localization, orchestrator, rollback, () => _env.Clock.UtcNow), rollback);
    }

    [Fact]
    public async Task Ssd_volume_is_shown_as_optimize_TRIM_and_hdd_is_not()
    {
        SeedDisks(scheduleEnabled: true);
        var (vm, _) = Create();

        await vm.LoadAsync();

        DiskVolumeRowViewModel c = Assert.Single(vm.Volumes, v => v.Drive == "C:");
        DiskVolumeRowViewModel d = Assert.Single(vm.Volumes, v => v.Drive == "D:");
        Assert.Contains("최적화(TRIM)", c.MediaText);
        Assert.DoesNotContain("TRIM", d.MediaText);
    }

    [Fact]
    public async Task Ssd_label_is_localized_in_english()
    {
        SeedDisks(scheduleEnabled: true);
        var (vm, _) = Create("en-US");

        await vm.LoadAsync();

        Assert.Contains("Optimize (TRIM)", vm.Volumes.Single(v => v.Drive == "C:").MediaText);
    }

    [Fact]
    public async Task Healthy_volume_has_an_empty_status_and_abnormal_one_is_flagged_with_reasons()
    {
        SeedDisks(scheduleEnabled: true);
        var (vm, _) = Create();

        await vm.LoadAsync();

        DiskVolumeRowViewModel c = vm.Volumes.Single(v => v.Drive == "C:");
        DiskVolumeRowViewModel d = vm.Volumes.Single(v => v.Drive == "D:");
        Assert.Equal(string.Empty, c.StatusText);
        Assert.False(c.IsAbnormal);
        Assert.True(d.IsAbnormal);
        Assert.Contains("확인 권장", d.StatusText);
        Assert.Contains("41일 전", d.StatusText);
        Assert.Equal("대상 아님", vm.Volumes.Single(v => v.Drive == "E:").StatusText);
    }

    [Fact]
    public async Task Actions_appear_only_when_an_abnormal_volume_is_selected()
    {
        SeedDisks(scheduleEnabled: false);
        var (vm, _) = Create();
        await vm.LoadAsync();

        vm.SelectedVolume = vm.Volumes.Single(v => v.Drive == "C:"); // 예약이 꺼져 있어 C:도 이상
        Assert.True(vm.ShowVolumeActions);
        Assert.True(vm.CanEnableSchedule);
        Assert.Contains("C:", vm.SelectedVolumeText);

        vm.SelectedVolume = vm.Volumes.Single(v => v.Drive == "E:");
        Assert.False(vm.ShowVolumeActions);
        vm.SelectedVolume = null;
        Assert.False(vm.ShowVolumeActions);
    }

    [Fact]
    public async Task Optimize_now_sends_the_selected_volume_to_the_elevated_worker()
    {
        SeedDisks(scheduleEnabled: true);
        var (vm, _) = Create();
        await vm.LoadAsync();
        vm.SelectedVolume = vm.Volumes.Single(v => v.Drive == "D:");

        await vm.OptimizeNowAsync();

        BatchItem item = Assert.Single(Assert.Single(_channel.Batches).Items);
        Assert.Equal(DiskOptimizationModule.OptimizeOperation, item.Operation);
        Assert.Equal("volume:D:", item.TargetId);
    }

    [Fact]
    public async Task Enable_schedule_goes_through_the_elevated_worker()
    {
        SeedDisks(scheduleEnabled: false);
        var (vm, _) = Create();
        await vm.LoadAsync();
        vm.SelectedVolume = vm.Volumes.Single(v => v.Drive == "D:");

        await vm.EnableScheduleAsync();

        BatchItem item = Assert.Single(Assert.Single(_channel.Batches).Items);
        Assert.Equal(DiskOptimizationModule.EnableScheduleOperation, item.Operation);
    }

    [Fact]
    public async Task Battery_shows_a_warning()
    {
        SeedDisks(scheduleEnabled: true);
        _env.PowerStatus.OnBattery = true;
        var (vm, _) = Create();

        await vm.LoadAsync();

        Assert.True(vm.ShowBatteryWarning);
    }

    [Fact]
    public async Task Revert_visual_effects_calls_the_rollback_service_and_restores_the_settings()
    {
        var (vm, rollback) = Create();
        await vm.LoadAsync();
        Assert.True(vm.IsDefaultPreset);
        Assert.False(vm.CanRevertVisualEffects);

        await vm.SetVisualEffectsPresetAsync(VisualEffectsPreset.Performance);
        Assert.True(vm.IsPerformancePreset);
        Assert.True(vm.CanRevertVisualEffects);

        await vm.RevertVisualEffectsAsync();

        var call = Assert.Single(rollback.Calls);
        Assert.Equal("F-25", call.ModuleId);
        Assert.NotEmpty(call.ItemIds);
        Assert.True(vm.IsDefaultPreset);
        Assert.False(vm.CanRevertVisualEffects);
    }

    [Fact]
    public async Task Game_mode_toggle_writes_the_value_and_reads_back()
    {
        var (vm, _) = Create();
        await vm.LoadAsync();
        Assert.True(vm.IsGameModeEnabled); // 값이 없으면 기본(켜짐)

        await vm.SetGameModeAsync(false);

        Assert.False(vm.IsGameModeEnabled);
    }

    [Fact]
    public async Task Power_modes_are_the_three_builtin_levels()
    {
        var (vm, _) = Create();
        await vm.LoadAsync();

        Assert.Equal(["powerSaver", "balanced", "highPerformance"], vm.PowerModes.Select(p => p.Value));
        Assert.NotNull(vm.SelectedPowerMode);
    }

    [Fact]
    public void Performance_modules_are_registered_in_the_app_registry()
    {
        string[] ids = [.. AppComposition.CreateRegistry().Modules.Select(m => m.Descriptor.Id)];

        Assert.Superset(new HashSet<string> { "F-23", "F-24", "F-25", "F-26" }, ids.ToHashSet());
    }
}

using System.IO;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Health;
using Nimbus.Modules.Performance;
using Nimbus.Ui.Services.Orchestration;
using Nimbus.Ui.ViewModels;

namespace Nimbus.Ui.Services;

/// <summary>위험 설정 한 건(F-17). <see cref="TargetId"/>는 risky.* 형식이다.</summary>
public sealed record RiskySettingInfo(string TargetId, string Name);

/// <summary>홈 F-17 카드 자료. Windows 10이 아니면 소스가 null을 돌려준다.</summary>
public sealed record Win10CardInfo(ReadinessReport Report, bool IsManaged, IReadOnlyList<RiskySettingInfo> RiskySettings);

/// <summary>홈 디스크 상태 타일 자료(F-23 수집기). 시스템 볼륨 기준이다.</summary>
public sealed record DiskTileInfo(string Volume, VolumeMediaKind Media, DateTimeOffset? LastOptimizedUtc, bool? TrimEnabled, bool Applicable, bool NeedsAction);

/// <summary>홈의 느린 수집(F-17 카드·디스크 타일). 각각 독립적으로 부르며, 예외는 호출한 쪽이 카드별로 격리한다.</summary>
public interface IHomeInsightSource
{
    /// <summary>Windows 10이 아니면 null. <paramref name="useElevatedTpm"/>이 참이면 TPM을 관리자 권한으로 다시 확인한다.</summary>
    Task<Win10CardInfo?> CaptureWin10Async(bool useElevatedTpm, CancellationToken ct);

    Task<DiskTileInfo?> CaptureDiskAsync(CancellationToken ct);
}

/// <summary>위험 설정 원상 복구(S8 RestoreRiskySetting 경로). 사용자 확인 뒤에만 부른다.</summary>
public interface IRiskySettingRestorer
{
    Task<bool> RestoreAsync(string targetId, CancellationToken ct);
}

public sealed class EmptyHomeInsightSource : IHomeInsightSource
{
    public Task<Win10CardInfo?> CaptureWin10Async(bool useElevatedTpm, CancellationToken ct) => Task.FromResult<Win10CardInfo?>(null);

    public Task<DiskTileInfo?> CaptureDiskAsync(CancellationToken ct) => Task.FromResult<DiskTileInfo?>(null);
}

public sealed class NoRiskySettingRestorer : IRiskySettingRestorer
{
    public Task<bool> RestoreAsync(string targetId, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>모듈 수집기를 일반 권한으로 읽는 실제 구현. 관리자 권한 TPM 조회는 <paramref name="elevatedTpm"/>이 있을 때만 쓴다.</summary>
public sealed class HomeInsightSource(
    Func<ScanContext> scanContextFactory, string? systemVolume = null, Func<CancellationToken, Task<TpmInfo?>>? elevatedTpm = null)
    : IHomeInsightSource
{
    private readonly Win10ReadinessModule _win10 = new();

    public async Task<Win10CardInfo?> CaptureWin10Async(bool useElevatedTpm, CancellationToken ct)
    {
        ScanContext ctx = scanContextFactory();
        if (!Win10ReadinessModule.IsActive(ctx))
            return null;

        TpmInfo? tpm = useElevatedTpm && elevatedTpm is not null ? await elevatedTpm(ct).ConfigureAwait(false) : null;
        ReadinessReport report = _win10.CheckRequirements(ctx, tpm);
        ScanResult scan = await _win10.ScanAsync(ctx, ct).ConfigureAwait(false);
        var risky = scan.Items.Select(i => new RiskySettingInfo(i.TargetId, i.DisplayNameLiteral ?? i.TargetId)).ToList();
        return new Win10CardInfo(report, ctx.ManagedPc.IsManaged, risky);
    }

    public Task<DiskTileInfo?> CaptureDiskAsync(CancellationToken ct)
    {
        ScanContext ctx = scanContextFactory();
        DiskOptimizationSnapshot snapshot = DiskOptimizationCollector.Collect(ctx);
        string drive = systemVolume ?? (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:").TrimEnd('\\');
        DiskVolumeStatus? volume = snapshot.Volumes.FirstOrDefault(v => string.Equals(v.Volume, drive, StringComparison.OrdinalIgnoreCase))
            ?? snapshot.Volumes.FirstOrDefault();
        if (volume is null)
            return Task.FromResult<DiskTileInfo?>(null);

        // S-14 표와 같은 기준: 예약이 꺼져 있거나 오래 최적화하지 않은 적용 대상 볼륨.
        bool scheduleOff = snapshot.ScheduledDefrag is { Exists: true, Enabled: false };
        bool stale = volume.LastOptimizedUtc is { } at && (ctx.Clock.UtcNow - at).TotalDays >= DiskVolumeRowViewModel.StaleDays;
        return Task.FromResult<DiskTileInfo?>(new DiskTileInfo(
            volume.Volume, volume.Media, volume.LastOptimizedUtc, snapshot.TrimEnabled, volume.Applicable, volume.Applicable && (scheduleOff || stale)));
    }
}

/// <summary>오케스트레이터(스캔 → 미리보기 → 적용)로 F-17 항목 하나를 되돌린다. 시스템 범위 변경은 상승 작업자가 처리한다.</summary>
public sealed class OrchestratorRiskySettingRestorer(IModuleOrchestrator orchestrator) : IRiskySettingRestorer
{
    public async Task<bool> RestoreAsync(string targetId, CancellationToken ct)
    {
        IReadOnlyList<ModuleScanOutcome> scans = await orchestrator.ScanAsync(null, ct).ConfigureAwait(false);
        var selections = new Dictionary<string, Selection>
        {
            ["F-17"] = new([targetId], new Dictionary<string, string>(), SelectionSource.Manual),
        };
        ApplyPlan plan = await orchestrator.PreviewAsync(scans, selections, null, ct).ConfigureAwait(false);
        if (plan.ChangeCount == 0)
            return false;
        ApplyReport report = await orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, ct).ConfigureAwait(false);
        return report.Machine is { Status: MachineApplyStatus.Completed, Ok: true } && report.UserFailed == 0;
    }
}

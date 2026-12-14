using System.IO;
using Nimbus.Core.Contracts;
using Nimbus.Core.Licensing;
using Nimbus.Core.Scheduling;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Scheduled;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.Services;

/// <summary>S-12 대상 항목 한 줄. <see cref="Selectable"/>이 false이면 예약 대상이 아니다(위험도 '낮음'·규칙 schedulable만 선택 가능).</summary>
public sealed record ScheduleTarget(string TargetId, string Name, bool Selectable, bool NeedsAdmin, bool DefaultSelected);

/// <summary>S-12가 그리는 현재 상태: 저장된 설정, 마지막 실행 기록, 등록 점검 결과.</summary>
public sealed record ScheduleStatus(SchedulerSettings Settings, SchedulerState State, ScheduleCheckResult Check);

/// <summary>예약 정리 설정 읽기·저장 통로(F-19). 테스트에서는 가짜로 바꾼다.</summary>
public interface IScheduleService
{
    /// <summary>설정·기록을 읽고 등록 상태를 점검한다(앱 시작 때도 호출). 정리 항목은 스캔하지 않는다.</summary>
    Task<ScheduleStatus> CheckAsync(CancellationToken ct);

    /// <summary>정리 범주 모듈을 스캔해 대상 항목 목록을 만든다(S-12를 열 때만).</summary>
    Task<IReadOnlyList<ScheduleTarget>> LoadTargetsAsync(CancellationToken ct);

    /// <param name="includesMachineScope">시스템 범위 항목이 있으면 상승 등록(UAC 1회) 경로를 쓴다.</param>
    Task<ScheduleRegistrationResult> SaveAsync(SchedulerSettings settings, bool includesMachineScope, CancellationToken ct);
}

/// <summary>예약 정리 모듈이 연결되지 않은 구성에서 쓰는 빈 구현. 기록·대상이 없고 저장은 실패로 돌려준다.</summary>
public sealed class EmptyScheduleService : IScheduleService
{
    public Task<ScheduleStatus> CheckAsync(CancellationToken ct) =>
        Task.FromResult(new ScheduleStatus(new SchedulerSettings { Enabled = false }, new SchedulerState(),
            new ScheduleCheckResult(ScheduleHealth.NotConfigured, false, false)));

    public Task<IReadOnlyList<ScheduleTarget>> LoadTargetsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ScheduleTarget>>([]);

    public Task<ScheduleRegistrationResult> SaveAsync(SchedulerSettings settings, bool includesMachineScope, CancellationToken ct) =>
        Task.FromResult(ScheduleRegistrationResult.Failed);
}

/// <summary>
/// 설정 파일(scheduler.json)·상태 파일(scheduler-state.json)·작업 스케줄러를 연결한다.
/// 저장은 작업 등록이 성공한 뒤에만 설정 파일에 쓴다(등록 실패 시 설정과 작업이 어긋나지 않게).
/// </summary>
public sealed class ScheduleService(
    ScheduledCleanupService cleanup,
    SchedulerStateStore stateStore,
    IModuleOrchestrator orchestrator,
    Func<string, string> localize,
    string? settingsPath = null) : IScheduleService
{
    private readonly string _settingsPath = settingsPath ?? SchedulerSettings.DefaultPath();

    public async Task<ScheduleStatus> CheckAsync(CancellationToken ct)
    {
        // 작업 스케줄러 COM은 화면 스레드 밖에서 부른다.
        return await Task.Run(() => CheckCoreAsync(ct), ct).ConfigureAwait(false);
    }

    private async Task<ScheduleStatus> CheckCoreAsync(CancellationToken ct)
    {
        SchedulerSettings settings;
        try
        {
            settings = SchedulerSettings.Load(_settingsPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or NotSupportedException)
        {
            settings = new SchedulerSettings { Enabled = false };
        }

        ScheduleCheckResult check = await cleanup.CheckAsync(settings, settings.MachineScope, ct).ConfigureAwait(false);
        return new ScheduleStatus(settings, stateStore.Load(), check);
    }

    public async Task<ScheduleRegistrationResult> SaveAsync(SchedulerSettings settings, bool includesMachineScope, CancellationToken ct)
    {
        settings = settings with { MachineScope = includesMachineScope };
        ScheduleRegistrationResult result = await cleanup.ApplyAsync(settings, includesMachineScope, ct).ConfigureAwait(false);
        if (result != ScheduleRegistrationResult.Registered)
            return result;
        try
        {
            settings.Save(_settingsPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ScheduleRegistrationResult.Failed;
        }

        return result;
    }

    public async Task<IReadOnlyList<ScheduleTarget>> LoadTargetsAsync(CancellationToken ct)
    {
        IReadOnlyList<ModuleScanOutcome> outcomes = await orchestrator.ScanAsync(null, ct).ConfigureAwait(false);
        var targets = new List<ScheduleTarget>();
        foreach (ModuleScanOutcome outcome in outcomes.Where(o => o.Descriptor.Category == ModuleCategory.Cleanup && o.Scan is not null))
        {
            foreach (ScanItem item in outcome.Scan!.Items)
            {
                bool selectable = ScheduledCleaner.IsEligible(item, elevated: true);
                targets.Add(new ScheduleTarget(
                    item.TargetId,
                    item.DisplayNameLiteral ?? localize(item.DisplayNameKey.Value),
                    selectable,
                    item.Scope == ChangeScope.Machine,
                    selectable && item.DefaultSelected));
            }
        }

        return targets;
    }
}

/// <summary>상승 작업자(IPC)에게 작업 등록을 요청한다. 시스템 범위 항목이 있는 저장에서만 쓰며 UAC는 작업자 시작 때 1회 뜬다.</summary>
public sealed class IpcElevatedScheduleRegistrar(IpcElevatedBatchChannel channel) : IElevatedScheduleRegistrar
{
    public async Task<bool> RegisterAsync(RegisterScheduledCleanupPayload payload, CancellationToken ct)
    {
        ElevatedBatchResult result = await channel.RegisterScheduledCleanupAsync(payload, ct).ConfigureAwait(false);
        return result is { Status: ElevatedBatchStatus.Completed, Response.Ok: true };
    }
}

/// <summary>다음 실행 시각 계산. 작업 스케줄러의 달력 트리거와 같은 규칙(놓친 실행은 계산하지 않는다).</summary>
public static class ScheduleCalculator
{
    public static DateTime? NextRun(ScheduleSpec spec, DateTime now)
    {
        if (!spec.IsValid())
            return null;
        DateTime today = now.Date.AddHours(spec.Hour).AddMinutes(spec.Minute);
        for (int i = 0; i <= 62; i++)
        {
            DateTime candidate = today.AddDays(i);
            if (candidate <= now)
                continue;
            bool match = spec.Frequency switch
            {
                ScheduleFrequency.Daily => true,
                ScheduleFrequency.Weekly => (spec.DaysOfWeek.Count == 0 ? [0] : spec.DaysOfWeek).Contains((int)candidate.DayOfWeek),
                _ => candidate.Day == spec.DayOfMonth,
            };
            if (match)
                return candidate;
        }

        return null;
    }
}

// 설계 근거: feature-spec 2.9절(F-19), architecture.md 2.2절, modules.md 3.1.8절. 예약 설정을 작업 스케줄러에 반영하고, 앱 실행 때 등록 상태를 점검한다.
using Nimbus.Core.Contracts;
using Nimbus.Core.Licensing;
using Nimbus.Core.Scheduling;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Scheduled;

/// <summary>시스템 범위 항목이 있을 때 쓰는 상승 작업자 호출(IpcCommand.RegisterScheduledCleanup). UI의 IPC 클라이언트가 구현한다.</summary>
public interface IElevatedScheduleRegistrar
{
    /// <returns>작업자가 등록을 마쳤으면 true. 승인 거부·실패는 false.</returns>
    Task<bool> RegisterAsync(RegisterScheduledCleanupPayload payload, CancellationToken ct);
}

public enum ScheduleRegistrationResult
{
    Registered,
    /// <summary>시스템 범위 항목이 있는데 상승 등록에 실패했다(승인 거부 포함). 작업은 바뀌지 않았다.</summary>
    ElevationFailed,
    /// <summary>작업 스케줄러 오류. 작업은 바뀌지 않았을 수 있다.</summary>
    Failed,
    InvalidSchedule,
    /// <summary>라이선스가 Pro가 아니라 등록하지 않았다.</summary>
    LicenseRequired,
}

public enum ScheduleHealth
{
    /// <summary>예약을 쓰지 않고 작업도 없다.</summary>
    NotConfigured,
    InSync,
    /// <summary>등록된 작업 XML이 저장된 설정과 다르거나 작업이 없다.</summary>
    ExternalChange,
    /// <summary>라이선스가 Pro가 아니라 작업을 끈 상태.</summary>
    LicenseDisabled,
}

/// <param name="RepeatedSkipNotice">3회 이상 연속으로 건너뛰어 안내가 필요하다.</param>
/// <param name="ShowLicenseNotice">이번 점검에서 라이선스 안내 플래그를 처음 세웠다(1회).</param>
public sealed record ScheduleCheckResult(ScheduleHealth Health, bool RepeatedSkipNotice, bool ShowLicenseNotice);

public sealed class ScheduledCleanupService(
    ITaskSchedulerReader reader,
    ITaskSchedulerWriter writer,
    ITaskRegistrar registrar,
    IElevatedScheduleRegistrar elevated,
    ILicenseProvider license,
    SchedulerStateStore stateStore,
    string? exePath = null)
{
    /// <summary>연속 건너뜀이 이 횟수 이상이면 안내 상태를 낸다.</summary>
    public const int RepeatedSkipThreshold = 3;

    private readonly string _exePath = exePath ?? ScheduledCleanupTask.ExecutablePath();

    /// <summary>
    /// 설정을 작업 스케줄러에 반영한다. 사용자 범위 항목만이면 UI가 일반 권한으로 등록하고,
    /// 시스템 범위 항목이 있으면 상승 작업자에게 RegisterScheduledCleanup을 요청해 '가장 높은 권한' 작업으로 등록한다.
    /// </summary>
    public async Task<ScheduleRegistrationResult> ApplyAsync(SchedulerSettings settings, bool includesMachineScope, CancellationToken ct = default)
    {
        if (!settings.Schedule.IsValid())
            return ScheduleRegistrationResult.InvalidSchedule;
        if (!await IsProAsync(ct).ConfigureAwait(false))
            return ScheduleRegistrationResult.LicenseRequired;

        if (includesMachineScope)
        {
            var payload = new RegisterScheduledCleanupPayload { Schedule = settings.Schedule, Enabled = settings.Enabled };
            return await elevated.RegisterAsync(payload, ct).ConfigureAwait(false)
                ? ScheduleRegistrationResult.Registered
                : ScheduleRegistrationResult.ElevationFailed;
        }

        try
        {
            registrar.Register(ScheduledCleanupTask.TaskPath,
                ScheduledTaskSnapshot.BuildXml(settings.Schedule, _exePath, settings.Enabled, highest: false));
            return ScheduleRegistrationResult.Registered;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Runtime.InteropServices.COMException or IOException)
        {
            return ScheduleRegistrationResult.Failed;
        }
    }

    /// <summary>
    /// 앱 실행 때 점검: 라이선스가 Pro가 아니면 작업을 지우지 않고 사용 안 함으로 바꾸고 안내 플래그를 1회 세운다.
    /// 그렇지 않으면 등록된 작업이 저장된 설정과 같은지 비교해 다르거나 없으면 '외부 변경'으로 알린다.
    /// </summary>
    public async Task<ScheduleCheckResult> CheckAsync(SchedulerSettings settings, bool includesMachineScope, CancellationToken ct = default)
    {
        SchedulerState state = stateStore.Load();
        bool repeatedSkips = state.ConsecutiveSkips >= RepeatedSkipThreshold;

        if (!await IsProAsync(ct).ConfigureAwait(false))
        {
            if (reader.GetXml(ScheduledCleanupTask.TaskPath) is not null
                && reader.Enumerate(includeHidden: true).Any(t => t.TaskPath == ScheduledCleanupTask.TaskPath && t.Enabled))
            {
                writer.SetEnabled(ScheduledCleanupTask.TaskPath, false);
            }

            bool first = !state.LicenseNoticeRaised;
            if (first)
                stateStore.Save(state with { LicenseNoticeRaised = true });
            return new ScheduleCheckResult(ScheduleHealth.LicenseDisabled, repeatedSkips, first);
        }

        if (state.LicenseNoticeRaised)
            stateStore.Save(state with { LicenseNoticeRaised = false });

        string? xml = reader.GetXml(ScheduledCleanupTask.TaskPath);
        if (xml is null)
            return new ScheduleCheckResult(settings.Enabled ? ScheduleHealth.ExternalChange : ScheduleHealth.NotConfigured, repeatedSkips, false);

        var expected = ScheduledTaskSnapshot.FromSpec(settings.Schedule, _exePath, settings.Enabled, includesMachineScope);
        bool same = ScheduledTaskSnapshot.TryParse(xml) == expected;
        return new ScheduleCheckResult(same ? ScheduleHealth.InSync : ScheduleHealth.ExternalChange, repeatedSkips, false);
    }

    private async Task<bool> IsProAsync(CancellationToken ct) =>
        (await license.GetStatusAsync(ct).ConfigureAwait(false)).Edition == LicenseEdition.Pro;
}

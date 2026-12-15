// 설계 근거: modules.md 3.1.8절, feature-spec 2.9절(F-19). 무인 정리: 실행 전 검사 → 스캔 → 위험도 '하'·schedulable 항목만 Preview →
// SessionRunner 적용(Selection.Source = Scheduled) → 이력(Trigger = Scheduled, 확보 용량, HealthSnapshot 전후) → scheduler-state.json.
using Nimbus.Core.History;
using Nimbus.Core.Safety;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Registry;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;

namespace Nimbus.Scheduled;

public sealed record ScheduledRunResult(
    ScheduledOutcome Outcome,
    SkipReason SkipReason,
    IReadOnlyList<string> SessionIds,
    long FreedBytes,
    int ModuleCount);

public sealed record ScheduledRunOptions
{
    /// <summary>전체 실행 시간 제한(NFR-P6, F-19). 넘으면 스스로 멈추고 '시간 초과'를 기록한다.</summary>
    public static readonly TimeSpan DefaultTimeLimit = TimeSpan.FromMinutes(30);

    /// <summary>재부팅 대기 중이면 건너뛰는 모듈(F-03 업데이트 캐시).</summary>
    public const string RebootSensitiveModuleId = "F-03";

    public TimeSpan TimeLimit { get; init; } = DefaultTimeLimit;

    /// <summary>'가장 높은 권한' 작업으로 실행 중인지. 아니면 시스템 범위 항목은 처리하지 않는다.</summary>
    public bool IsElevated { get; init; }
}

public sealed class ScheduledCleaner(
    ModuleRegistry registry,
    Func<ScanContext> scanContext,
    PreviewContext preview,
    ModuleSessionService userSessions,
    ModuleSessionService? machineSessions,
    HistoryStore store,
    SchedulerStateStore stateStore,
    IScheduleConditions conditions,
    IRebootPendingProbe rebootProbe,
    Func<HealthSnapshot?> health,
    Func<bool> integrityCheck,
    IClock clock,
    ScheduledRunOptions? options = null,
    IToastNotifier? toast = null,
    ISafetyGate? safety = null)
{
    private readonly ScheduledRunOptions _options = options ?? new ScheduledRunOptions();
    private readonly ISafetyGate _safety = safety ?? NullSafetyGate.Instance;

    /// <summary>Scheduled 호스트 레지스트리. 설정 변경형 모듈은 AllowedHosts와 무관하게 제외된다.</summary>
    public static ModuleRegistry CreateRegistry() =>
        ModuleRegistry.Create(HostKind.Scheduled,
            Nimbus.Engine.Generated.Nimbus_Modules_StartupModuleCatalog.Registrations,
            Nimbus.Engine.Generated.Nimbus_Modules_CleanupModuleCatalog.Registrations);

    /// <summary>스캔 항목이 예약 실행 대상인지: 위험도 하, 규칙 schedulable, 시스템 범위는 상승 실행에서만.</summary>
    public static bool IsEligible(ScanItem item, bool elevated) =>
        item.Risk == RiskLevel.Low
        && item.Details is { } d && d.TryGetValue(Nimbus.Modules.Cleanup.FileCleanupModuleBase.SchedulableDetail, out string? flag) && flag == "true"
        && (item.Scope == ChangeScope.User || elevated);

    public async Task<ScheduledRunResult> RunAsync(SchedulerSettings settings, CancellationToken ct = default)
    {
        SchedulerState state = stateStore.Load();
        DateTimeOffset now = clock.UtcNow;

        // 실행 파일 무결성(ADR-001: IBinaryTrustVerifier, TrustPurpose.ScheduledCleaner)이 틀어지면 아무것도 지우지 않는다.
        if (!integrityCheck())
        {
            stateStore.Save(state with { LastRunAt = now, LastOutcome = ScheduledOutcome.IntegrityFailed, IntegrityFailures = state.IntegrityFailures + 1 });
            return new ScheduledRunResult(ScheduledOutcome.IntegrityFailed, SkipReason.None, [], 0, 0);
        }

        // 로컬 안전 스위치(safety.json)를 읽을 수 없으면 무엇이 꺼졌는지 모르므로 실행하지 않는다(security-and-release.md 6.3절 '캐시 만료 시 실행 안 함' 대응).
        _safety.Refresh();
        if (!_safety.IsReadable)
        {
            stateStore.Save(state with { LastRunAt = now, LastOutcome = ScheduledOutcome.SafetyUnavailable });
            return new ScheduledRunResult(ScheduledOutcome.SafetyUnavailable, SkipReason.None, [], 0, 0);
        }

        SkipReason reason = conditions.Check();
        if (reason != SkipReason.None)
        {
            stateStore.Save(state with
            {
                LastRunAt = now,
                LastOutcome = ScheduledOutcome.Skipped,
                ConsecutiveSkips = state.ConsecutiveSkips + 1,
                LastSkipReason = reason,
            });
            return new ScheduledRunResult(ScheduledOutcome.Skipped, reason, [], 0, 0);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_options.TimeLimit);

        HealthSnapshot? before = Collect();
        var sessions = new List<SessionRecord>();
        int moduleCount = 0;
        var outcome = ScheduledOutcome.Completed;
        try
        {
            moduleCount = await RunModulesAsync(settings, sessions, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            outcome = ScheduledOutcome.TimedOut;
        }
        catch (Exception)
        {
            outcome = ScheduledOutcome.Failed;
        }

        if (limit.IsCancellationRequested && outcome == ScheduledOutcome.Completed)
            outcome = ScheduledOutcome.TimedOut;

        HealthSnapshot? after = Collect();
        IReadOnlyList<SessionRecord> saved = Finalize(sessions, before, after);
        long freed = FreedBytes(saved);

        stateStore.Save(state with
        {
            LastRunAt = now,
            LastOutcome = outcome,
            LastFreedBytes = outcome == ScheduledOutcome.Failed ? state.LastFreedBytes : freed,
            ConsecutiveSkips = 0,
            LastSkipReason = SkipReason.None,
            LastSessionId = saved.Count > 0 ? saved[^1].SessionId : state.LastSessionId,
        });
        // 정리를 마친 실행마다 알림 센터 토스트 1건. 건너뜀·무결성 실패·시간 초과·실패에는 보내지 않는다.
        if (outcome == ScheduledOutcome.Completed)
            Notify(freed);
        return new ScheduledRunResult(outcome, SkipReason.None, [.. saved.Select(s => s.SessionId)], freed, moduleCount);
    }

    private void Notify(long freedBytes)
    {
        if (toast is null)
            return;
        try
        {
            toast.Show("Nimbus", $"예약 정리를 마쳤습니다. 확보한 공간: {FormatBytes(freedBytes)}");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // 알림 실패가 정리 결과를 바꾸지 않는다.
        }
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.#} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.#} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0.#} KB",
        _ => $"{bytes} B",
    };

    private async Task<int> RunModulesAsync(SchedulerSettings settings, List<SessionRecord> sessions, CancellationToken ct)
    {
        bool rebootPending = rebootProbe.IsRebootPending();
        var selected = registry.Modules
            .Where(m => settings.Modules.Count == 0 || settings.Modules.Contains(m.Descriptor.Id))
            .Where(m => !(rebootPending && m.Descriptor.Id == ScheduledRunOptions.RebootSensitiveModuleId))
            .Where(m => !_safety.IsModuleDisabled(m.Descriptor.Id))
            .ToList();

        foreach (ModuleRegistration registration in selected)
        {
            ct.ThrowIfCancellationRequested();
            // 모듈마다 적용 직전에 다시 확인한다. 실행 중에 꺼진 모듈·철회된 규칙의 남은 항목은 건너뛴다.
            _safety.Refresh();
            if (!_safety.IsReadable || _safety.IsModuleDisabled(registration.Descriptor.Id))
                continue;
            IOptimizationModule module = registration.Create();
            ScanResult scan;
            using (var scanTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                scanTimeout.CancelAfter(registration.Descriptor.ScanTimeout);
                try
                {
                    scan = await module.ScanAsync(scanContext(), scanTimeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    continue; // 모듈 하나의 스캔 시간 초과는 건너뛴다.
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    continue;
                }
            }

            var eligible = _safety.WithoutRevoked(scan).Items.Where(i => IsEligible(i, _options.IsElevated)).ToList();
            IEnumerable<ScanItem> chosen = settings.Items.Count > 0
                ? eligible.Where(i => settings.Items.Contains(i.TargetId))
                : eligible.Where(i => i.DefaultSelected);
            string[] ids = [.. chosen.Select(i => i.TargetId)];
            if (ids.Length == 0)
                continue;

            var selection = new Selection(ids, new Dictionary<string, string>(), SelectionSource.Scheduled);
            ChangeSet set = await module.PreviewAsync(scan, selection, preview, ct).ConfigureAwait(false);
            // 계획 단계의 마지막 방어선: 위험도 하가 아닌 변경은 무엇이든 실행하지 않는다.
            PlannedChange[] changes = [.. set.Changes.Where(c => c.Risk == RiskLevel.Low && !_safety.IsChangeRevoked(c))];

            await ApplyScopeAsync(module, userSessions, changes.Where(c => c.Scope == ChangeScope.User), set.PlanHash, sessions, ct).ConfigureAwait(false);
            if (_options.IsElevated && machineSessions is not null)
                await ApplyScopeAsync(module, machineSessions, changes.Where(c => c.Scope == ChangeScope.Machine), set.PlanHash, sessions, ct).ConfigureAwait(false);
        }

        return selected.Count;
    }

    private static async Task ApplyScopeAsync(
        IOptimizationModule module, ModuleSessionService service, IEnumerable<PlannedChange> changes, string planHash,
        List<SessionRecord> sessions, CancellationToken ct)
    {
        PlannedChange[] list = [.. changes];
        if (list.Length == 0)
            return;
        var (session, _) = await service.ApplyAsync(module, list, planHash, null, SessionTrigger.Scheduled, ct).ConfigureAwait(false);
        sessions.Add(session);
    }

    /// <summary>
    /// 이력에 Trigger=Scheduled 세션을 남긴다. 마지막 세션에 확보 용량(시스템 볼륨 전후 여유 공간)을, 모든 세션에 효과 리포트용
    /// 전후 스냅숏을 붙인다. 적용한 세션이 없으면(스캔 시간 초과 등) 빈 세션 한 건으로 실행 사실을 남긴다.
    /// </summary>
    private IReadOnlyList<SessionRecord> Finalize(List<SessionRecord> sessions, HealthSnapshot? before, HealthSnapshot? after)
    {
        if (sessions.Count == 0)
        {
            DateTimeOffset at = clock.UtcNow;
            sessions.Add(new SessionRecord
            {
                SchemaVersion = HistorySchema.CurrentVersion,
                SessionId = SessionIds.New(at, false),
                Scope = SessionScope.User,
                Trigger = SessionTrigger.Scheduled,
                Kind = SessionKind.Apply,
                StartedAt = at,
                EndedAt = at,
                AppVersion = typeof(ScheduledCleaner).Assembly.GetName().Version?.ToString() ?? "0.0.0",
                OsBuild = Environment.OSVersion.Version.ToString(),
                Result = new SessionResult { Succeeded = 0, Skipped = 0, Failed = 0, NeedsAttention = 0 },
                Items = [],
            });
        }

        var pair = before is null && after is null ? null : new HealthSnapshotPair { Before = before, After = after };
        for (int i = 0; i < sessions.Count; i++)
        {
            SessionRecord s = sessions[i] with { Health = pair };
            if (i == sessions.Count - 1 && before is not null && after is not null)
                s = s with { FreeSpace = new FreeSpaceInfo { Volume = before.SystemVolume, BeforeBytes = before.DiskFreeBytes, AfterBytes = after.DiskFreeBytes } };
            sessions[i] = s;
            store.SaveSession(s);
        }

        return sessions;
    }

    /// <summary>적용한 항목의 변경 전·후 파일 크기 차이를 합친다(삭제형은 남은 크기를 After에 기록한다).</summary>
    private static long FreedBytes(IEnumerable<SessionRecord> sessions) =>
        sessions.SelectMany(s => s.Items)
            .Where(i => i.State == ItemState.Verified && i.Before?.TotalBytes is not null)
            .Sum(i => Math.Max(0, i.Before!.TotalBytes!.Value - (i.After?.TotalBytes ?? 0)));

    private HealthSnapshot? Collect()
    {
        try
        {
            return health();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null; // 전후 스냅숏은 부가 정보다. 읽기에 실패해도 정리 결과는 남긴다.
        }
    }
}

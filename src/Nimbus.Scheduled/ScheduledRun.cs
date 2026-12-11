// 설계 근거: tech-stack.md 8.4절 4번(NFR-P6). 설정 읽기 → 모듈 레지스트리 필터(Scheduled 허용 모듈만) → 빈 실행 → 이력 저장.
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Registry;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;

namespace Nimbus.Scheduled;

public sealed record ScheduledRunResult(string SessionId, int ModuleCount, string SessionPath);

public static class ScheduledRun
{
    /// <summary>Scheduled 호스트 레지스트리. 설정 변경형 모듈은 AllowedHosts와 무관하게 제외된다.</summary>
    public static ModuleRegistry CreateRegistry() =>
        ModuleRegistry.Create(HostKind.Scheduled, Nimbus.Engine.Generated.Nimbus_Modules_StartupModuleCatalog.Registrations);

    /// <summary>
    /// 허용된 모듈 중 설정이 고른 것만 실행 대상으로 삼는다. M0에는 Schedulable 모듈이 없어 실행 대상이 0건인 '빈 실행'이며,
    /// 그래도 세션 레코드는 이력에 남긴다.
    /// </summary>
    public static ScheduledRunResult Execute(SchedulerSettings settings, ModuleRegistry registry, HistoryStore store, TimeProvider time)
    {
        var selected = registry.Modules
            .Where(m => settings.Modules.Count == 0 || settings.Modules.Contains(m.Descriptor.Id))
            .ToList();

        var startedAt = time.GetUtcNow();
        var sessionId = SessionIds.New(startedAt, false);
        // 실행할 변경 항목이 없는 세션이다. 모듈별 계획·적용은 M1(F-19)에서 SessionRunner로 이어 붙인다.
        var session = new SessionRecord
        {
            SchemaVersion = HistorySchema.CurrentVersion,
            SessionId = sessionId,
            Scope = SessionScope.User,
            Trigger = SessionTrigger.Scheduled,
            Kind = SessionKind.Apply,
            StartedAt = startedAt,
            EndedAt = time.GetUtcNow(),
            AppVersion = typeof(ScheduledRun).Assembly.GetName().Version?.ToString() ?? "0.0.0",
            OsBuild = Environment.OSVersion.Version.ToString(),
            Result = new SessionResult { Succeeded = 0, Skipped = 0, Failed = 0, NeedsAttention = 0 },
            Items = [],
        };
        store.SaveSession(session);
        return new ScheduledRunResult(sessionId, selected.Count, store.SessionPath(session));
    }
}

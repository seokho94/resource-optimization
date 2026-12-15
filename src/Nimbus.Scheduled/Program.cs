// Nimbus.Scheduled — F-19 예약 정리기(Native AOT 콘솔). 작업 스케줄러가 실행하며 위험도 '하' 정리만 무인으로 돌린다.
// 사용법: Nimbus.Scheduled [--settings <scheduler.json>] [--history-root <dir>] [--state <scheduler-state.json>]
using Nimbus.Core.History;
using Nimbus.Core.Trust;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Safety;
using Nimbus.Modules.Health;
using Nimbus.Platform.Windows.Events;
using Nimbus.Platform.Windows.Files;
using Nimbus.Platform.Windows.Hosting;
using Nimbus.Platform.Windows.Info;
using Nimbus.Platform.Windows.Registry;
using Nimbus.Platform.Windows.Safety;
using Nimbus.Platform.Windows.Trust;
using Nimbus.Scheduled;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;

try
{
    string? settingsPath = null;
    string? historyRoot = null;
    string? statePath = null;
    bool ignoreConditions = false;
    for (var i = 0; i < args.Length; i++)
    {
        bool hasValue = i < args.Length - 1;
        if (args[i] == "--settings" && hasValue) settingsPath = args[++i];
        else if (args[i] == "--history-root" && hasValue) historyRoot = args[++i];
        else if (args[i] == "--state" && hasValue) statePath = args[++i];
#if DEBUG
        else if (args[i] == "--ignore-conditions") ignoreConditions = true;
#endif
    }

    var settings = SchedulerSettings.Load(settingsPath ?? SchedulerSettings.DefaultPath());
    if (!settings.Enabled)
    {
        return 0;
    }

    // NFR-P6: BELOW_NORMAL + PROCESS_MODE_BACKGROUND_BEGIN(I/O Very Low). 실패해도 정리는 계속한다.
    ProcessThrottle.Apply();

    var clock = SystemClock.Instance;
    var windowsRegistry = new WindowsRegistry();
    var files = new EngineFileSystem(UserAllowedRoots.Resolve());
    var store = historyRoot is null ? HistoryStore.CreateUserScope() : new HistoryStore(historyRoot);
    var stateStore = new SchedulerStateStore(statePath
        ?? (historyRoot is null ? SchedulerStateStore.DefaultPath() : Path.Combine(historyRoot, "scheduler-state.json")));
    var env = new EnvironmentDetector(new WindowsManagementProbe(), new WindowsEnvironmentInfo(windowsRegistry)).Detect();
    string appVersion = typeof(ScheduledCleaner).Assembly.GetName().Version?.ToString() ?? "0.0.0";

    var sessions = new ModuleSessionService(store, SessionScope.User,
        id => ModuleHostContexts.CreateMutation(HostKind.Scheduled, ChangeScope.User, id, windowsRegistry, clock, files: files), appVersion);
    var collector = new HealthSnapshotCollector(
        new WindowsSystemStatsReader(), new WindowsEventLogReader(), new EngineRegistryAdapter(windowsRegistry), clock);

    // 시스템 범위 항목은 '가장 높은 권한' 작업 + 상승 작업자 경유가 필요하다. 이 실행기는 사용자 범위만 처리한다.
    var cleaner = new ScheduledCleaner(
        ScheduledCleaner.CreateRegistry(),
        () => ModuleHostContexts.CreateScan(HostKind.Scheduled, windowsRegistry, clock, files: files),
        ModuleHostContexts.CreatePreview(env.ManagedPc, env.Edition, clock),
        sessions, null, store, stateStore,
        ignoreConditions ? new AlwaysReady() : WindowsScheduleConditions.Create(),
        new RegistryRebootPendingProbe(),
        () => collector.Collect(),
        VerifyOwnBinary,
        clock,
        toast: settings.Notify ? new Nimbus.Platform.Windows.Notifications.WindowsToastNotifier() : null,
        safety: SafetySwitchStore.CreateDefault(new WindowsAclChecker()));

    var result = await cleaner.RunAsync(settings);
    Console.Out.WriteLine($"outcome={result.Outcome} skip={result.SkipReason} sessions={result.SessionIds.Count} freed={result.FreedBytes}");
    return result.Outcome is ScheduledOutcome.IntegrityFailed or ScheduledOutcome.Failed or ScheduledOutcome.SafetyUnavailable ? 1 : 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Nimbus.Scheduled 실패: {ex.Message}");
    return 1;
}

// ADR-001: 코드 서명 대신 허용 경로 + 관리자 전용 ACL + 해시 허용 목록. Debug는 빌드 출력 폴더를 허용한다.
static bool VerifyOwnBinary()
{
    string? self = Environment.ProcessPath;
    if (self is null)
        return false;
#if DEBUG
    IBinaryTrustVerifier verifier = new DevelopmentTrustVerifier();
#else
    IBinaryTrustVerifier verifier = new HashAllowlistVerifier();
#endif
    TrustResult trust = verifier.VerifyFile(self, TrustPurpose.ScheduledCleaner);
    trust.PinnedHandle?.Dispose();
    return trust.IsTrusted;
}

internal sealed class AlwaysReady : IScheduleConditions
{
    public SkipReason Check() => SkipReason.None;
}

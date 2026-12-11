// Nimbus.Scheduled — F-19 예약 정리기(Native AOT 콘솔). 작업 스케줄러 등록은 M1이며 M0에서는 수동 실행만 한다.
// 사용법: Nimbus.Scheduled [--settings <scheduler.json>] [--history-root <dir>]
using System.Diagnostics;
using Nimbus.Scheduled;
using Nimbus.Storage;

try
{
    // NFR-P6: 낮은 CPU 우선순위(I/O 우선순위 Low는 M1에서 Win32 호출로 추가).
    using (var self = Process.GetCurrentProcess())
    {
        self.PriorityClass = ProcessPriorityClass.BelowNormal;
    }

    string? settingsPath = null;
    string? historyRoot = null;
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (args[i] == "--settings") settingsPath = args[i + 1];
        else if (args[i] == "--history-root") historyRoot = args[i + 1];
    }

    var settings = SchedulerSettings.Load(settingsPath ?? SchedulerSettings.DefaultPath());
    if (!settings.Enabled)
    {
        return 0;
    }

    var registry = ScheduledRun.CreateRegistry();
    var store = historyRoot is null ? HistoryStore.CreateUserScope() : new HistoryStore(historyRoot);
    var result = ScheduledRun.Execute(settings, registry, store, TimeProvider.System);
    Console.Out.WriteLine($"session={result.SessionId} modules={result.ModuleCount}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Nimbus.Scheduled 실패: {ex.Message}");
    return 1;
}

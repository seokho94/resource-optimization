// 설계 근거: modules.md 3.1.8절. 예약 실행 결과를 scheduler-state.json에 남기고 UI가 다음 실행 때 읽는다.
using System.Text.Json;
using System.Text.Json.Serialization;
using Nimbus.Storage;

namespace Nimbus.Scheduled;

/// <summary>마지막 예약 실행의 결과 종류.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ScheduledOutcome>))]
public enum ScheduledOutcome
{
    None,
    Completed,
    Skipped,
    TimedOut,
    IntegrityFailed,
    Failed,
    /// <summary>로컬 안전 스위치(safety.json)를 읽을 수 없어 실행하지 않았다.</summary>
    SafetyUnavailable,
}

/// <summary>조건이 맞지 않아 건너뛴 이유.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SkipReason>))]
public enum SkipReason
{
    None,
    OnBattery,
    NotIdle,
    FullScreen,
}

public sealed record SchedulerState
{
    public const int CurrentVersion = 1;

    public int SchemaVersion { get; init; } = CurrentVersion;
    public DateTimeOffset? LastRunAt { get; init; }
    public ScheduledOutcome LastOutcome { get; init; }

    /// <summary>마지막으로 실제 정리를 마친 실행에서 확보한 바이트.</summary>
    public long LastFreedBytes { get; init; }

    /// <summary>정리 없이 건너뛴 실행이 연달아 몇 번인지. 정리가 실제로 돌면 0으로 돌아간다.</summary>
    public int ConsecutiveSkips { get; init; }
    public SkipReason LastSkipReason { get; init; }

    /// <summary>실행 파일 무결성 검증(TrustPurpose.ScheduledCleaner)에 실패한 누적 횟수.</summary>
    public int IntegrityFailures { get; init; }
    public string? LastSessionId { get; init; }

    /// <summary>라이선스가 Pro가 아니라 작업을 끈 뒤 사용자 안내 플래그를 이미 세웠는지. Pro로 돌아오면 지운다.</summary>
    public bool LicenseNoticeRaised { get; init; }
}

/// <summary>scheduler-state.json 읽기·쓰기. 읽기에 실패하면 빈 상태로 시작한다(상태 파일 때문에 정리가 멈추지 않게).</summary>
public sealed class SchedulerStateStore(string path)
{
    public static string DefaultPath() =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), NimbusPaths.ProductFolder, "scheduler-state.json");

    public string Path { get; } = path;

    public SchedulerState Load()
    {
        try
        {
            if (!File.Exists(Path))
                return new SchedulerState();
            var state = JsonSerializer.Deserialize(File.ReadAllText(Path), SchedulerJsonContext.Default.SchedulerState);
            return state is null || state.SchemaVersion > SchedulerState.CurrentVersion ? new SchedulerState() : state;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new SchedulerState();
        }
    }

    public void Save(SchedulerState state)
    {
        string? dir = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        AtomicFile.WriteAllBytes(Path, JsonSerializer.SerializeToUtf8Bytes(state, SchedulerJsonContext.Default.SchedulerState));
    }
}

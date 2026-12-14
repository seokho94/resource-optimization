// 설계 근거: security-and-release.md 6.1절 '크래시 루프 방지'. 앱이 짧은 시간 안에 3회 연속 비정상 종료하면 다음 실행을 안전 모드로 연다.
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nimbus.Storage;

namespace Nimbus.Ui.Services;

/// <summary>시작 기록 한 건. 안정 상태(시작 후 일정 시간 생존)나 정상 종료로 표시되지 않은 기록은 비정상 종료로 본다.</summary>
public sealed record StartRecord(DateTimeOffset StartedAt, bool Stable = false, bool CleanExit = false);

/// <summary>안전 모드 상태. 셸이 켜고 오케스트레이터가 읽어 적용을 막는다.</summary>
public sealed class SafeModeState
{
    public volatile bool IsActive;
}

/// <summary>
/// 시작 기록(%LocalAppData%\Nimbus\startup-log.json)으로 크래시 루프를 판정한다.
/// 시작할 때 <see cref="BeginSession"/>이 기록을 남기고, 시작 후 <see cref="StableAfter"/>가 지나면 <see cref="MarkStable"/>, 정상 종료하면 <see cref="MarkCleanExit"/>를 부른다.
/// 안정·정상 종료로 표시되지 않은 기록이 <see cref="Threshold"/>번 연속이고 첫 시작부터 <see cref="Window"/> 안이면 안전 모드다.
/// 기록 파일을 읽을 수 없으면 안전 모드로 보지 않는다(기록 손상이 사용을 막지 않게).
/// </summary>
public sealed class CrashLoopGuard(string path, Func<DateTimeOffset>? now = null)
{
    public const int Threshold = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan StableAfter = TimeSpan.FromSeconds(10);
    private const int MaxRecords = 10;

    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);
    private readonly object _gate = new();

    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), NimbusPaths.ProductFolder, "startup-log.json");

    /// <summary>이번 실행을 기록하고, 이전 기록이 크래시 루프를 가리키면 true(안전 모드).</summary>
    public bool BeginSession()
    {
        lock (_gate)
        {
            DateTimeOffset at = _now();
            List<StartRecord> records = Read();
            bool loop = IsCrashLoop(records, at);
            records.Add(new StartRecord(at));
            Write(records);
            return loop;
        }
    }

    public void MarkStable() => UpdateLast(r => r with { Stable = true });

    public void MarkCleanExit() => UpdateLast(r => r with { CleanExit = true });

    private bool IsCrashLoop(List<StartRecord> records, DateTimeOffset at)
    {
        var tail = records.AsEnumerable().Reverse().TakeWhile(r => r is { Stable: false, CleanExit: false }).Take(Threshold).ToList();
        return tail.Count >= Threshold && at - tail[^1].StartedAt <= Window;
    }

    private void UpdateLast(Func<StartRecord, StartRecord> update)
    {
        lock (_gate)
        {
            List<StartRecord> records = Read();
            if (records.Count == 0)
                return;
            records[^1] = update(records[^1]);
            Write(records);
        }
    }

    private List<StartRecord> Read()
    {
        try
        {
            if (!File.Exists(path))
                return [];
            return JsonSerializer.Deserialize(File.ReadAllText(path), CrashLoopJsonContext.Default.ListStartRecord) ?? [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void Write(List<StartRecord> records)
    {
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(records.TakeLast(MaxRecords).ToList(), CrashLoopJsonContext.Default.ListStartRecord));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 기록 실패가 앱 시작을 막지 않는다.
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<StartRecord>))]
internal sealed partial class CrashLoopJsonContext : JsonSerializerContext;

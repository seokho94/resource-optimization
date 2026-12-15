// 설계 근거: architecture.md 5.1절(%ProgramData%\Nimbus\scheduler.json). 읽기만 하며 쓰기는 UI(S11)의 설정 저장 몫이다.
using System.Text.Json;
using System.Text.Json.Serialization;
using Nimbus.Core.Scheduling;

namespace Nimbus.Scheduled;

/// <summary>예약 정리 설정. 파일이 없으면 기본값(비활성)으로 본다.</summary>
public sealed record SchedulerSettings
{
    public const int CurrentVersion = 1;

    public int SchemaVersion { get; init; } = CurrentVersion;

    /// <summary>false이면 아무것도 하지 않고 종료한다.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>실행할 모듈의 기능 ID 목록. 비어 있으면 레지스트리가 허용한 모든 모듈.</summary>
    public IReadOnlyList<string> Modules { get; init; } = [];

    /// <summary>실행할 정리 항목의 대상 ID(ScanItem.TargetId). 비어 있으면 스캔이 기본 선택한 항목. 어느 쪽이든 위험도 하·schedulable 규칙만 실제 대상이 된다.</summary>
    public IReadOnlyList<string> Items { get; init; } = [];

    /// <summary>정리를 마치면 토스트를 한 번 보낼지(S-12 알림 토글). 기본 켬.</summary>
    public bool Notify { get; init; } = true;

    /// <summary>UI가 저장할 때 기록한다: 시스템 범위 항목이 있어 작업을 '가장 높은 권한'으로 등록했는지(앱 시작 점검의 기대 값).</summary>
    public bool MachineScope { get; init; }

    /// <summary>예약 일정. 작업 스케줄러 등록(<see cref="ScheduledCleanupService"/>)이 쓰고, 실행기는 읽지 않는다.</summary>
    public ScheduleSpec Schedule { get; init; } = new();

    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Nimbus", "scheduler.json");

    /// <summary>파일을 쓴다(S-12 [저장]). 디렉터리가 없으면 만든다.</summary>
    public void Save(string path)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        Nimbus.Storage.AtomicFile.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(this, SchedulerJsonContext.Default.SchedulerSettings));
    }

    /// <summary>파일을 읽는다. 없으면 기본값, 상위 버전이면 <see cref="NotSupportedException"/>.</summary>
    public static SchedulerSettings Load(string path)
    {
        if (!File.Exists(path))
        {
            return new SchedulerSettings();
        }

        var settings = JsonSerializer.Deserialize(File.ReadAllText(path), SchedulerJsonContext.Default.SchedulerSettings)
            ?? throw new JsonException("scheduler.json이 비어 있다.");
        if (settings.SchemaVersion > CurrentVersion)
        {
            throw new NotSupportedException($"scheduler.json 스키마 버전 {settings.SchemaVersion}은 지원하지 않는다.");
        }

        return settings;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(SchedulerSettings))]
[JsonSerializable(typeof(SchedulerState))]
internal sealed partial class SchedulerJsonContext : JsonSerializerContext;

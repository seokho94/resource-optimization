// 설계 근거: docs/design/modules.md 1.3절(플랫폼 추상화 표).
// Engine은 인터페이스만 선언한다. 구현은 Nimbus.Platform.Windows(실제)와 테스트 페이크에 둔다.
// 읽기/쓰기 인터페이스를 타입으로 분리해 Scan 단계의 쓰기를 컴파일 수준에서 막는다(P-4).
// 메서드 표면은 M0 계약 수준의 최소 집합이며 모듈 구현(M1) 시 확장한다.
using Nimbus.Engine.Model;

namespace Nimbus.Engine.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public static readonly SystemClock Instance = new();
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public readonly record struct ScanProgress(string ModuleId, int Completed, int? Total, ResourceKey? MessageKey);

public enum LogLevel { Debug, Information, Warning, Error }

/// <summary>모듈용 로그 싱크. 경로·사용자명 등 민감 값을 직접 넣지 않는다.</summary>
public interface IModuleLog
{
    void Write(LogLevel level, string eventId, string? detail = null);
}

// --- 파일 ---
public sealed record FileEntry(string RelativePath, long Size, DateTime LastWriteUtc, FileAttributes Attributes, bool IsReparsePoint, int LinkCount);

public interface IFileSystemReader
{
    IAsyncEnumerable<FileEntry> EnumerateAsync(string allowedRootId, CancellationToken ct);
    long GetVolumeFreeSpace(string volume);

    /// <summary>허용 루트 ID가 가리키는 폴더의 전체 경로. 알 수 없으면 null(서명·크기 조회를 건너뛴다).</summary>
    string? ResolveRootPath(string allowedRootId) => null;

    /// <summary>파일 크기(바이트). 파일이 없거나 알 수 없으면 null. 시작 영향 근사에만 쓴다.</summary>
    long? GetFileSize(string fullPath) => null;
}

public enum DeleteResult { Deleted, Locked, AccessDenied, Changed, Gone }

public interface IFileSystemWriter
{
    /// <summary>허용 루트 ID 아래의 항목만 지운다. 경로 문자열 삭제 API는 없다(M-2).</summary>
    DeleteResult DeleteUnderRoot(string allowedRootId, FileEntry entry, DateTime expectedLastWriteUtc);
}

// --- 레지스트리 ---
public sealed record RegValue(bool Exists, string? Kind, byte[]? Bytes);

public interface IRegistryReader
{
    RegValue GetValue(string hive, string view, string key, string name);

    /// <summary>키 바로 아래 값 이름 목록(기본값 제외, 키가 없으면 빈 목록).</summary>
    IReadOnlyList<string> GetValueNames(string hive, string view, string key);

    /// <summary>키 바로 아래 하위 키 이름 목록(키가 없으면 빈 목록).</summary>
    IReadOnlyList<string> GetSubKeyNames(string hive, string view, string key);

    /// <summary>키가 있는지(값이 하나도 없는 표지 키 포함). 구현이 없으면 값 이름이 있는 키만 있는 것으로 본다.</summary>
    bool KeyExists(string hive, string view, string key) => GetValueNames(hive, view, key).Count > 0;
}

public interface IRegistryWriter
{
    void SetValue(string hive, string view, string key, string name, string kind, byte[] data);
    void DeleteValue(string hive, string view, string key, string name);
}

// --- 서비스 · 예약 작업 ---
public sealed record ServiceConfig(string StartType, bool DelayedAutoStart, bool HasTriggers, bool IsRunning, string ImagePath);

public interface IServiceReader
{
    ServiceConfig? QueryConfig(string serviceName);
}

public interface IServiceController
{
    void ChangeStartType(string serviceName, string startType);
    void Start(string serviceName);
    void Stop(string serviceName);
}

public sealed record TaskInfo(string TaskPath, bool Enabled, bool Hidden);

public interface ITaskSchedulerReader
{
    IReadOnlyList<TaskInfo> Enumerate(bool includeHidden);
    string? GetXml(string taskPath);
}

public interface ITaskSchedulerWriter
{
    void SetEnabled(string taskPath, bool enabled);
}

/// <summary>예약 작업 등록·삭제(F-19). 정의는 XML 한 덩어리로 넘기며, 호출자가 경로·실행 파일을 고정해 만든다.</summary>
public interface ITaskRegistrar
{
    void Register(string taskPath, string xml);
    void Delete(string taskPath);
}

/// <summary>알림 센터 토스트 1건을 보낸다(F-19 정리 완료). 실패해도 예외를 밖으로 내지 않는다.</summary>
public interface IToastNotifier
{
    void Show(string title, string message);
}

// --- 조회 전용 ---
public sealed record SignerInfo(string? Subject, string? Thumbprint, bool IsMicrosoft, bool IsCatalogSigned);

public interface ISignatureInspector
{
    SignerInfo? GetSigner(string path);
}

public interface IProcessInspector
{
    /// <summary>이미지 경로 기준 실행 여부 확인만 한다. 종료 기능은 없다(M-5).</summary>
    bool IsRunning(string imagePath);
}

public interface IEventLogReader
{
    IReadOnlyList<string> Query(string channel, string xpath, int max);
}

public sealed record EditionInfo(string Name, bool IsHome, bool IsEnterpriseOrEducation);

public interface IEnvironmentInfo
{
    string OsBuild { get; }
    EditionInfo Edition { get; }
    string Architecture { get; }
    string UserSid { get; }
}

/// <summary>서명 검증을 마친 정의 파일 집합(4장). 규칙 형식은 Nimbus.Definitions 몫이다.</summary>
public interface IDefinitionSet
{
    string? Version { get; }
}

// --- 변경 전용 ---
public interface IRecoveryFlagStore
{
    void Write(string name, string content);
    void Delete(string name);
}

public interface IArtifactStore
{
    /// <summary>backup\&lt;sessionId&gt;\&lt;itemId&gt; 아래에 저장하고 상대 경로와 SHA-256을 돌려준다.</summary>
    BackupArtifact Save(string sessionId, string itemId, string kind, ReadOnlySpan<byte> content);
}

// --- 외부 도구 ---

/// <summary>모듈이 실행할 수 있는 고정 외부 명령. 명령줄은 어댑터가 절대 경로와 고정 인수로 만들며 모듈은 문자열을 넘기지 않는다(M-7).</summary>
public enum ExternalTool
{
    /// <summary>배달 최적화 캐시 삭제(Delete-DeliveryOptimizationCache -Force).</summary>
    DeliveryOptimizationClear,

    /// <summary>DISM /Online /Cleanup-Image /AnalyzeComponentStore (읽기 전용 분석).</summary>
    DismAnalyzeComponentStore,

    /// <summary>DISM /Online /Cleanup-Image /StartComponentCleanup. 강제 종료하면 서비싱 상태가 위험하므로 시간이 지나도 끝내지 않는다.</summary>
    DismStartComponentCleanup,
}

/// <param name="ExitCode">종료 코드. 시간 초과로 기다리기를 멈췄거나 시작하지 못했으면 null.</param>
/// <param name="TimedOut">제한 시간이 지나 기다리기를 멈췄다.</param>
/// <param name="Output">표준 출력(영어 고정). 길이는 어댑터가 제한한다.</param>
public sealed record ToolRunResult(int? ExitCode, bool TimedOut, string Output);

public interface IExternalToolRunner
{
    /// <summary>고정 명령 하나를 실행하고 <paramref name="timeout"/>까지 기다린다. 시작하지 못하면 예외를 던진다.</summary>
    Task<ToolRunResult> RunAsync(ExternalTool tool, TimeSpan timeout, CancellationToken ct);
}

/// <summary>실행기를 연결하지 않은 호스트용. 호출하면 예외를 던진다.</summary>
public sealed class UnsupportedToolRunner : IExternalToolRunner
{
    public static readonly UnsupportedToolRunner Instance = new();

    public Task<ToolRunResult> RunAsync(ExternalTool tool, TimeSpan timeout, CancellationToken ct) =>
        throw new NotSupportedException("외부 도구 실행기가 연결되지 않았습니다.");
}

// --- 정책 ---
public sealed record PolicyVerdict(PolicyDecision Decision, string? ReasonCode);

public interface IPolicyEvaluator
{
    /// <summary>보호 목록 L1~L4와 관리되는 PC 규칙(A-6.2)을 평가한다. 순수 함수여야 한다.</summary>
    PolicyVerdict Evaluate(TargetRef target, ChangeScope scope, RiskLevel risk);
}

/// <summary>관리되는 PC로 판정한 근거(여러 개일 수 있다).</summary>
[Flags]
public enum ManagedReason
{
    None = 0,
    Domain = 1,
    EntraJoined = 2,
    MdmEnrolled = 4,
    GroupPolicy = 8,

    /// <summary>감지 API가 하나라도 실패해 안전하게 관리되는 PC로 간주했다(P-6).</summary>
    DetectionFailed = 16,
}

public sealed record ManagedPcState(bool IsManaged, ManagedReason Reason = ManagedReason.None);

public sealed record UserSettings(IReadOnlyList<string> UserExclusions, int RecycleBinMinAgeDays);

// --- 디스크 최적화(F-23) ---

public enum VolumeMediaKind { Unknown, Ssd, Hdd }

/// <summary>고정 볼륨 하나의 정보. <paramref name="Volume"/>은 "C:" 형식, 매체·TRIM은 알 수 없으면 Unknown·null.</summary>
public sealed record VolumeInfo(string Volume, string FileSystem, VolumeMediaKind Media, bool? TrimSupported);

/// <summary>볼륨 조회(접근 권한 0 핸들 + IOCTL_STORAGE_QUERY_PROPERTY). 일반 권한으로 읽는다.</summary>
public interface IVolumeInspector
{
    IReadOnlyList<VolumeInfo> Enumerate();
}

/// <summary>전원 상태. 배터리 전원일 때만 true, 알 수 없으면 null.</summary>
public interface IPowerStatus
{
    bool? IsOnBattery();
}

public sealed class UnsupportedVolumeInspector : IVolumeInspector
{
    public static readonly UnsupportedVolumeInspector Instance = new();

    public IReadOnlyList<VolumeInfo> Enumerate() => throw new NotSupportedException("볼륨 조회기가 연결되지 않았습니다.");
}

public sealed class UnknownPowerStatus : IPowerStatus
{
    public static readonly UnknownPowerStatus Instance = new();

    public bool? IsOnBattery() => null;
}

/// <summary>
/// defrag.exe 명령줄. 인수는 <c>&lt;볼륨&gt; /O /U</c> 하나뿐이며 호출자가 옵션을 더할 수 없다(전통 조각 모음 금지, modules.md 3.8절).
/// 볼륨은 "C:" 형식 한 글자 드라이브만 받는다.
/// </summary>
public sealed class DefragCommand
{
    private DefragCommand(string volume) => Volume = volume;

    public string Volume { get; }

    public IReadOnlyList<string> Arguments => [Volume, "/O", "/U"];

    public static bool IsValidVolume(string? volume) =>
        volume is { Length: 2 } && volume[1] == ':' && char.IsAsciiLetterUpper(volume[0]);

    public static DefragCommand? Create(string? volume) => IsValidVolume(volume) ? new DefragCommand(volume!) : null;
}

/// <summary>defrag.exe 실행기. 명령줄은 <see cref="DefragCommand"/>로만 만든다.</summary>
public interface IDefragRunner
{
    Task<ToolRunResult> RunAsync(DefragCommand command, TimeSpan timeout, CancellationToken ct);
}

public sealed class UnsupportedDefragRunner : IDefragRunner
{
    public static readonly UnsupportedDefragRunner Instance = new();

    public Task<ToolRunResult> RunAsync(DefragCommand command, TimeSpan timeout, CancellationToken ct) =>
        throw new NotSupportedException("defrag 실행기가 연결되지 않았습니다.");
}

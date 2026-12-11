// 설계 근거: docs/design/modules.md 2.4절(BackupRecord · RollbackToken · RollbackRequest), 2.5절(결과 타입·오류 코드).
using Nimbus.Engine.Abstractions;

namespace Nimbus.Engine.Model;

public sealed record BackupArtifact(string RelativePath, string Kind, string Sha256);

public sealed record BackupRecord(
    TargetState State,
    IReadOnlyList<BackupArtifact> Artifacts,
    DateTimeOffset CapturedAt,
    string Sha256);

public sealed record RollbackToken(
    string SessionId,
    string ItemId,
    string ModuleId,
    ChangeScope Scope,
    string TargetKey,
    string BeforeSha256,
    RollbackKind Kind,
    DateTimeOffset IssuedAt);

public enum ConflictResolution { StopOnConflict, OverwriteConfirmedByUser }

public sealed record RollbackRequest(
    RollbackToken Token,
    BackupRecord Before,
    TargetState? ExpectedAfter,
    ConflictResolution Conflict,
    string RollbackSessionId);

public sealed record ErrorInfo(string Code, int? Win32Error = null, int? HResult = null, string? DetailCode = null);

public sealed record ApplyOutcome(
    bool Success,
    TargetState? After,
    long? FreedBytesEstimate,
    int ProcessedCount,
    int SkippedCount,
    long SkippedBytes,
    bool RebootRequired,
    ErrorInfo? Error);

public enum VerifyStatus { Matched, Mismatch, NotVerifiable }

public sealed record VerifyOutcome(VerifyStatus Status, TargetState? Observed, string? DetailCode);

public enum RollbackStatus { RolledBack, AlreadyAtBefore, Conflict, NotRollbackable, TargetGone, Failed }

public sealed record RollbackOutcome(RollbackStatus Status, TargetState? Observed, ErrorInfo? Error);

/// <summary>modules.md 2.5절 오류 코드 표.</summary>
public static class ErrorCodes
{
    public const string AccessDenied = "E_ACCESS_DENIED";
    public const string Locked = "E_LOCKED";
    public const string TargetGone = "E_TARGET_GONE";
    public const string TargetChanged = "E_TARGET_CHANGED";
    public const string PolicyLocked = "E_POLICY_LOCKED";
    public const string Protected = "E_PROTECTED";
    public const string Precondition = "E_PRECONDITION";
    public const string NotPermittedInHost = "E_NOT_PERMITTED_IN_HOST";
    public const string JournalWrite = "E_JOURNAL_WRITE";
    public const string Timeout = "E_TIMEOUT";
    public const string TokenMismatch = "E_TOKEN_MISMATCH";
    public const string ExternalTool = "E_EXTERNAL_TOOL";
}

/// <summary>BackupRecord.Sha256 계산. 상태의 정규 문자열 해시이며 롤백 토큰의 BeforeSha256과 맞춰 본다(M-8).</summary>
public static class BackupHash
{
    public static string Compute(TargetState state)
    {
        var canonical = string.Join('|', state.Exists, state.Kind, state.Data, state.Enabled, state.StartType);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(canonical)));
    }
}

/// <summary>RollbackToken.TargetKey 형식. 롤백 요청이 대상 참조를 따로 갖지 않으므로 토큰의 키로 대상을 되찾는다.</summary>
public static class TargetKeys
{
    public static string Of(TargetRef t) =>
        string.Join('|', t.Type, t.Hive, t.View, t.Key, t.ValueName, t.ServiceName, t.TaskPath, t.PackageId);

    /// <summary>키 형식이 아니면 null. 값 이름·키에 '|'가 있으면 모호하므로 <see cref="Of"/> 전에 걸러야 한다.</summary>
    public static TargetRef? Parse(string key)
    {
        var p = key.Split('|');
        if (p.Length != 8 || !Enum.TryParse(p[0], out TargetType type)) return null;
        static string? N(string s) => s.Length == 0 ? null : s;
        return new TargetRef
        {
            Type = type, Hive = N(p[1]), View = N(p[2]), Key = N(p[3]), ValueName = N(p[4]),
            ServiceName = N(p[5]), TaskPath = N(p[6]), PackageId = N(p[7]),
        };
    }
}

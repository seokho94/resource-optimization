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

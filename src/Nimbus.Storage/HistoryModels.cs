using Nimbus.Core.History;

namespace Nimbus.Storage;

/// <summary>저널 읽기 결과. 손상 줄은 건너뛰고 <see cref="Warnings"/>에 남긴다.</summary>
public sealed record JournalReadResult(IReadOnlyList<JournalRecord> Records, IReadOnlyList<string> Warnings)
{
    public bool HasWarnings => Warnings.Count > 0;
}

/// <summary>보존 정책 값(architecture.md 5.3.4: 1년 또는 500세션 중 먼저 도달하는 쪽).</summary>
public sealed record RetentionPolicy(TimeSpan MaxAge, int MaxSessions)
{
    public static RetentionPolicy Default { get; } = new(TimeSpan.FromDays(365), 500);
}

/// <summary>보존 정리 결과.</summary>
public sealed record RetentionResult(IReadOnlyList<string> DeletedSessionIds, IReadOnlyList<string> QuarantinedFiles);

/// <summary>저장소 옵션.</summary>
public sealed class HistoryStoreOptions
{
    public RetentionPolicy Retention { get; init; } = RetentionPolicy.Default;
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>세션 파일 교체 직전 훅(테스트용 예외 주입).</summary>
    public Action<string>? BeforeAtomicCommit { get; init; }
}

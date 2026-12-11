// F-18 효과 리포트 데이터: 적용 전후 스냅숏의 차이. 값이 나빠졌으면 그대로 음수·양수로 보여 준다(UX-2).
using Nimbus.Core.History;

namespace Nimbus.Modules.Health;

/// <summary>두 스냅숏의 차이(After - Before). 안정성 건수는 한쪽이라도 null이면 null.</summary>
public sealed record HealthSnapshotDiff(
    long DiskFreeBytesDelta,
    long MemoryAvailableBytesDelta,
    int StartupItemCountDelta,
    int? UnexpectedShutdownsDelta,
    int? DiskErrorsDelta,
    int? AppCrashesDelta,
    TimeSpan Elapsed)
{
    public static HealthSnapshotDiff Compare(HealthSnapshot before, HealthSnapshot after) => new(
        after.DiskFreeBytes - before.DiskFreeBytes,
        after.MemoryAvailableBytes - before.MemoryAvailableBytes,
        after.StartupItemCount - before.StartupItemCount,
        Delta(before.UnexpectedShutdowns, after.UnexpectedShutdowns),
        Delta(before.DiskErrors, after.DiskErrors),
        Delta(before.AppCrashes, after.AppCrashes),
        after.CapturedAt - before.CapturedAt);

    /// <summary>세션에 전후가 모두 있을 때만 차이를 계산한다.</summary>
    public static HealthSnapshotDiff? Compare(HealthSnapshotPair? pair) =>
        pair is { Before: { } b, After: { } a } ? Compare(b, a) : null;

    private static int? Delta(int? before, int? after) => before is { } b && after is { } a ? a - b : null;
}

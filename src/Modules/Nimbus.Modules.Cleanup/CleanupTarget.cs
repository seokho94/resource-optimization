using Nimbus.Core.History;
using Nimbus.Core.Paths;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Cleanup;

/// <summary>삭제 후보 한 개. <paramref name="PairId"/>가 같은 후보는 한 묶음이며, <paramref name="IsMarker"/> 후보는 묶음의 나머지를 모두 지운 뒤에만 지운다(휴지통 $I).</summary>
internal sealed record CleanupCandidate(FileEntry Entry, string? PairId = null, bool IsMarker = false);

internal sealed record CleanupSelection(IReadOnlyList<CleanupCandidate> Candidates, int SkippedReparsePoints);

/// <summary>
/// 지금 스캔으로 확인된 정리 대상 하나(규칙 또는 규칙+프로필, 휴지통). 대상 참조는 <see cref="Ref"/> 하나로 식별하며,
/// 적용 단계는 같은 방식으로 다시 만든 목록에서 일치하는 것만 쓴다. 목록에 없는 참조(허용 루트 밖, 위조된 규칙 ID, 사라진 프로필)는 거부된다.
/// </summary>
internal sealed record CleanupTarget(
    string TargetId,
    AllowedRootId Root,
    TargetRef Ref,
    ResourceKey NameKey,
    string? NameLiteral,
    string? DescriptionId,
    RiskLevel Risk,
    bool DefaultSelected,
    IReadOnlyList<string> ProcessNames,
    IReadOnlyList<string> LockFiles,
    Func<IReadOnlyList<FileEntry>, DateTimeOffset, IReadOnlyDictionary<string, string>, CleanupSelection> Select)
{
    /// <summary>시스템 범위 대상은 상승 작업자에서만 지운다(UI 프로세스는 크기 추정까지만).</summary>
    public ChangeScope Scope { get; init; } = ChangeScope.User;

    /// <summary>규칙의 schedulable 값. false이거나 규칙이 아닌 대상(휴지통 등)이면 예약 정리기가 실행하지 않는다.</summary>
    public bool Schedulable { get; init; }
}

/// <summary>스캔·적용 한 번 동안 허용 루트별 열거 결과를 한 번만 읽도록 보관한다.</summary>
internal sealed class RootListings(IFileSystemReader files)
{
    private readonly Dictionary<AllowedRootId, IReadOnlyList<FileEntry>> _cache = [];

    public async Task<IReadOnlyList<FileEntry>> GetAsync(AllowedRootId root, CancellationToken ct)
    {
        if (_cache.TryGetValue(root, out var cached))
        {
            return cached;
        }

        var list = new List<FileEntry>();
        await foreach (var entry in files.EnumerateAsync(root.ToString(), ct))
        {
            list.Add(entry with { RelativePath = entry.RelativePath.Replace('/', '\\').TrimStart('\\') });
        }

        _cache[root] = list;
        return list;
    }
}

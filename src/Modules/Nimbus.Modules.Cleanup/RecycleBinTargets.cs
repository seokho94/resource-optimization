using Nimbus.Core.History;
using Nimbus.Core.Paths;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Cleanup;

/// <summary>
/// F-04 휴지통. 본인 SID 휴지통 폴더(<see cref="AllowedRootId.RecycleBin"/>, 읽기 쪽이 본인 폴더 기준 상대 경로로 돌려준다)에서
/// <c>$I</c>(정보)·<c>$R</c>(원본) 쌍을 찾는다. 삭제 시각은 <c>$I</c> 파일의 마지막 수정 시각으로 근사한다(셸이 삭제 때 만든다).
/// 전체 비우기(<c>SHEmptyRecycleBinW</c>)는 쓰지 않고, 같은 쌍 삭제를 경과일 0으로 실행한다.
/// </summary>
internal static class RecycleBinTargets
{
    public const string ExpiredId = "recyclebin.expired";
    public const string AllId = "recyclebin.all";
    public const string MinAgeParameter = "minAgeDays";
    public const int DefaultMinAgeDays = 7;

    public static IReadOnlyList<CleanupTarget> Build() =>
    [
        Create(ExpiredId, RiskLevel.Low, defaultSelected: true, allItems: false),
        Create(AllId, RiskLevel.Medium, defaultSelected: false, allItems: true),
    ];

    private static CleanupTarget Create(string id, RiskLevel risk, bool defaultSelected, bool allItems) => new(
        id,
        AllowedRootId.RecycleBin,
        new TargetRef { Type = TargetType.FileSet, Key = nameof(AllowedRootId.RecycleBin), ValueName = id },
        new ResourceKey("cleanup.rule." + id),
        id,
        id,
        risk,
        defaultSelected,
        [],
        [],
        (all, now, parameters) => Select(all, now, allItems ? 0 : MinAgeDays(parameters)));

    internal static int MinAgeDays(IReadOnlyDictionary<string, string> parameters) =>
        parameters.TryGetValue(MinAgeParameter, out var text) && int.TryParse(text, out var days) && days >= 0 ? days : DefaultMinAgeDays;

    internal static CleanupSelection Select(IReadOnlyList<FileEntry> all, DateTimeOffset now, int minAgeDays)
    {
        var cutoff = now.UtcDateTime - TimeSpan.FromDays(minAgeDays);
        var skippedReparse = 0;
        var pairs = new Dictionary<string, List<(FileEntry Entry, bool IsInfo)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in all)
        {
            var segments = RuleTargets.Split(entry.RelativePath);
            var index = Array.FindIndex(segments, s => s.Length > 2 && s[0] == '$' && (s[1] is 'I' or 'R'));
            if (index < 0 || segments.Any(s => s is "." or ".."))
            {
                continue;
            }

            if (entry.IsReparsePoint || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                skippedReparse++;
                continue;
            }

            if (entry.LinkCount > 1 || entry.Attributes.HasFlag(FileAttributes.Directory))
            {
                continue;
            }

            var isInfo = segments[index][1] == 'I' && index == segments.Length - 1;
            var pairId = string.Join('\\', segments.Take(index)) + "|" + segments[index][2..];
            if (!pairs.TryGetValue(pairId, out var list))
            {
                pairs[pairId] = list = [];
            }

            list.Add((entry, isInfo));
        }

        var candidates = new List<CleanupCandidate>();
        foreach (var (pairId, items) in pairs.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            var info = items.FirstOrDefault(i => i.IsInfo);
            var deletedAt = info.Entry is not null ? info.Entry.LastWriteUtc : items.Max(i => i.Entry.LastWriteUtc);
            if (deletedAt > cutoff)
            {
                continue;
            }

            candidates.AddRange(items.Select(i => new CleanupCandidate(i.Entry, pairId, i.IsInfo)));
        }

        return new CleanupSelection(candidates, skippedReparse);
    }
}

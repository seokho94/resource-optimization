using Nimbus.Core.Policy;

namespace Nimbus.Core.Paths;

/// <summary>
/// Platform이 해석해 주입한 허용 루트의 실제 경로 집합. 만들 때 모든 경로를 정규화하며,
/// 정규화에 실패하거나 드라이브 루트이거나 L1 거부 대상인 루트는 받지 않는다(<see cref="ArgumentException"/>).
/// 환경 변수 확장과 8.3 짧은 이름의 긴 이름 변환은 Platform이 끝내고 넘긴다.
/// </summary>
public sealed class AllowedRootSet
{
    private readonly Dictionary<AllowedRootId, string[]> _roots;

    private AllowedRootSet(Dictionary<AllowedRootId, string[]> roots) => _roots = roots;

    public static AllowedRootSet Empty { get; } = new([]);

    public static AllowedRootSet Create(IReadOnlyDictionary<AllowedRootId, IReadOnlyList<string>> resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var roots = new Dictionary<AllowedRootId, string[]>();
        foreach (var (id, paths) in resolved)
        {
            var list = new List<string>();
            foreach (var raw in paths)
            {
                var result = PathNormalizer.Normalize(raw);
                if (!result.IsValid)
                {
                    throw new ArgumentException($"허용 루트 {id}의 경로가 올바르지 않습니다: {result.Rejection}", nameof(resolved));
                }

                var normalized = result.Path!;
                if (PathNormalizer.GetSegments(normalized).Length == 0)
                {
                    throw new ArgumentException($"허용 루트 {id}는 드라이브 루트일 수 없습니다.", nameof(resolved));
                }

                if (L1Rules.IsDeniedPath(normalized))
                {
                    throw new ArgumentException($"허용 루트 {id}가 L1 거부 대상입니다.", nameof(resolved));
                }

                if (!list.Exists(p => PathComparer.AreEqual(p, normalized)))
                {
                    list.Add(normalized);
                }
            }

            roots[id] = [.. list];
        }

        return new AllowedRootSet(roots);
    }

    public IReadOnlyList<string> GetRoots(AllowedRootId id) => _roots.TryGetValue(id, out var r) ? r : [];

    public bool Contains(AllowedRootId id) => GetRoots(id).Count > 0;

    /// <summary>정규화된 <paramref name="normalizedPath"/>가 루트 <paramref name="id"/> 아래(기본은 루트 자체 제외)에 있는지.</summary>
    public bool IsWithin(AllowedRootId id, string normalizedPath, bool includeRoot = false)
    {
        foreach (var root in GetRoots(id))
        {
            if (PathComparer.IsUnder(root, normalizedPath, includeRoot))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>경로를 포함하는 첫 허용 루트를 찾는다.</summary>
    public bool TryFindContainingRoot(string normalizedPath, out AllowedRootId id)
    {
        foreach (var candidate in _roots.Keys)
        {
            if (IsWithin(candidate, normalizedPath))
            {
                id = candidate;
                return true;
            }
        }

        id = default;
        return false;
    }
}

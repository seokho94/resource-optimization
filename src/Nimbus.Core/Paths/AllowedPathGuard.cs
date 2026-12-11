namespace Nimbus.Core.Paths;

public enum PathGuardStatus
{
    Ok,
    InvalidPath,
    OutsideAllowedRoot,
}

/// <summary>경로 검사 결과. <see cref="Status"/>가 Ok일 때만 <see cref="NormalizedPath"/>를 쓸 수 있다.</summary>
public readonly record struct PathGuardResult(PathGuardStatus Status, string? NormalizedPath, PathRejection Rejection)
{
    public bool IsOk => Status == PathGuardStatus.Ok;
}

/// <summary>
/// 파일 시스템 어댑터가 OS를 호출하기 전에 반드시 거치는 경로 검사: <see cref="PathNormalizer"/>로 정규화하고
/// 지정한 허용 루트(<see cref="AllowedRootSet"/>) 안(루트 자체 포함)인지 확인한다. 순수 함수.
/// 재분석 지점(정션·심볼릭 링크) 거부는 OS 상태가 필요하므로 어댑터가 이어서 검사한다.
/// </summary>
public static class AllowedPathGuard
{
    public static PathGuardResult Check(AllowedRootSet roots, AllowedRootId root, string? path)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var normalized = PathNormalizer.Normalize(path);
        if (!normalized.IsValid)
        {
            return new PathGuardResult(PathGuardStatus.InvalidPath, null, normalized.Rejection);
        }

        return roots.IsWithin(root, normalized.Path!, includeRoot: true)
            ? new PathGuardResult(PathGuardStatus.Ok, normalized.Path, PathRejection.None)
            : new PathGuardResult(PathGuardStatus.OutsideAllowedRoot, null, PathRejection.None);
    }

    /// <summary>
    /// 허용 루트 바로 아래부터 <paramref name="normalizedPath"/>까지 거치는 경로를 순서대로 돌려준다(루트 자체 포함).
    /// 어댑터가 각 단계의 재분석 지점 여부를 검사하는 데 쓴다.
    /// </summary>
    public static IReadOnlyList<string> ChainFromRoot(AllowedRootSet roots, AllowedRootId root, string normalizedPath)
    {
        foreach (var r in roots.GetRoots(root))
        {
            if (!PathComparer.IsUnder(r, normalizedPath, includeSelf: true))
            {
                continue;
            }

            var chain = new List<string> { r };
            var rootDepth = PathNormalizer.GetSegments(r).Length;
            var segments = PathNormalizer.GetSegments(normalizedPath);
            var current = r;
            for (var i = rootDepth; i < segments.Length; i++)
            {
                current = $@"{current}\{segments[i]}";
                chain.Add(current);
            }

            return chain;
        }

        return [];
    }
}

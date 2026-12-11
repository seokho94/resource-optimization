using System.Text.RegularExpressions;

namespace Nimbus.Definitions;

public enum DescriptionMatchKind
{
    /// <summary>실행 파일명(과 게시자 조건)이 정확히 일치.</summary>
    Exact,

    /// <summary>경로 패턴으로 일치.</summary>
    Pattern,
}

/// <summary>설명을 붙일 항목의 식별 정보. 시작 프로그램(S6)·예약 작업(S17) 모두 이 모양으로 넘긴다.</summary>
public sealed record DescriptionQuery(string? Path, string? Publisher);

public sealed record DescriptionMatchResult(DescriptionEntry Entry, DescriptionMatchKind Kind);

/// <summary>설명 DB 매칭 엔진. 정확 일치(실행 파일명) → 패턴 일치(경로) 순으로 찾고, 없으면 null(미일치).</summary>
public sealed class DescriptionMatcher(DescriptionsFile file)
{
    private readonly IReadOnlyList<DescriptionEntry> _entries = file.Entries;

    public DescriptionMatchResult? Match(DescriptionQuery query)
    {
        if (string.IsNullOrWhiteSpace(query.Path))
        {
            return null;
        }

        var path = query.Path.Replace('/', '\\');
        var fileName = path[(path.LastIndexOf('\\') + 1)..];

        DescriptionMatchResult? pattern = null;
        foreach (var entry in _entries)
        {
            if (!PublisherOk(entry.Match, query.Publisher))
            {
                continue;
            }

            if (entry.Match.ExecutableNames?.Any(n => string.Equals(n, fileName, StringComparison.OrdinalIgnoreCase)) == true)
            {
                return new DescriptionMatchResult(entry, DescriptionMatchKind.Exact);
            }

            if (pattern is null && entry.Match.PathPatterns?.Any(p => GlobMatch(p, path)) == true)
            {
                pattern = new DescriptionMatchResult(entry, DescriptionMatchKind.Pattern);
            }
        }

        return pattern;
    }

    private static bool PublisherOk(DescriptionMatch match, string? publisher) =>
        match.Publishers is not { Count: > 0 }
        || (!string.IsNullOrWhiteSpace(publisher)
            && match.Publishers.Any(p => string.Equals(p, publisher.Trim(), StringComparison.OrdinalIgnoreCase)));

    private static bool GlobMatch(string pattern, string path)
    {
        var regex = "^" + Regex.Escape(pattern.Replace('/', '\\')).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return Regex.IsMatch(path, regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    }
}

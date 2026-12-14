using Nimbus.Core.History;
using Nimbus.Core.Paths;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Cleanup;

/// <summary>
/// 정리 규칙(F-02·F-05)을 정리 대상으로 바꾼다. 사용자 범위 규칙은 UI·예약 호스트, 시스템 범위 규칙은 상승 작업자(UI는 크기 추정용)가 다룬다.
/// 대상 참조: <c>Key</c> = 허용 루트 이름, <c>ValueName</c> = 규칙 ID, <c>View</c> = 프로필 폴더 이름(프로필 규칙만).
/// </summary>
internal static class RuleTargets
{
    public static async Task<IReadOnlyList<CleanupTarget>> BuildAsync(
        string moduleId, CleanupRulesFile rules, ScanContext ctx, RootListings listings, CancellationToken ct)
    {
        var targets = new List<CleanupTarget>();
        var osBuild = ParseBuild(ctx.Environment.OsBuild);
        foreach (var rule in rules.Rules.Where(r => r.ModuleId == moduleId))
        {
            ct.ThrowIfCancellationRequested();
            if (!Enum.TryParse<AllowedRootId>(rule.Root, false, out var root))
            {
                continue;
            }

            // 규칙 범위와 루트가 어긋나는 규칙, 이 호스트가 지울 수 없는 범위의 규칙은 대상으로 만들지 않는다.
            var scope = rule.Scope == "machine" ? ChangeScope.Machine : ChangeScope.User;
            if (rule.Scope is not ("user" or "machine") || AllowedRootCatalog.IsMachineScope(root) != (scope == ChangeScope.Machine)
                || !HostHandles(ctx.Host, scope))
            {
                continue;
            }

            if ((rule.Os?.MinBuild is { } min && osBuild < min) || (rule.Os?.MaxBuild is { } max && osBuild > max))
            {
                continue;
            }

            var entries = await listings.GetAsync(root, ct);
            if (rule.App?.Detect?.AnyPathExists is { Count: > 0 } detect && !detect.Any(p => PathExists(entries, p)))
            {
                continue;
            }

            if (rule.Profiles is null)
            {
                targets.Add(Create(rule, root, null, scope));
                continue;
            }

            foreach (var profile in DetectProfiles(rule.Profiles, entries))
            {
                targets.Add(Create(rule, root, profile, scope));
            }
        }

        return targets;
    }

    /// <summary>UI는 시스템 범위 대상도 크기 추정을 위해 만들고, 상승 작업자는 시스템 범위만, 예약 호스트는 사용자 범위만 다룬다.</summary>
    internal static bool HostHandles(HostKind host, ChangeScope scope) => host switch
    {
        HostKind.Elevated => scope == ChangeScope.Machine,
        HostKind.Ui => true,
        _ => scope == ChangeScope.User,
    };

    private static CleanupTarget Create(CleanupRule rule, AllowedRootId root, string? profile, ChangeScope scope)
    {
        var prefixes = rule.Paths
            .Select(p => Split(rule.Profiles?.Base).Concat(Split(profile is null ? p : p.Replace("{profile}", profile, StringComparison.Ordinal))).ToArray())
            .ToArray();
        return new CleanupTarget(
            profile is null ? rule.Id : $"{rule.Id}:{profile}",
            root,
            new TargetRef { Type = TargetType.FileSet, Key = root.ToString(), ValueName = rule.Id, View = profile },
            new ResourceKey("cleanup.rule." + rule.Id),
            profile is null ? rule.Text.En.Name : $"{rule.Text.En.Name} ({profile})",
            rule.Id,
            rule.Risk switch { "medium" => RiskLevel.Medium, "high" => RiskLevel.High, _ => RiskLevel.Low },
            rule.DefaultSelected,
            rule.RequiresClosed?.ProcessNames ?? [],
            rule.RequiresClosed?.LockFiles ?? [],
            (all, now, _) => Collect(rule.Filters, prefixes, all, now, root is AllowedRootId.UserTemp or AllowedRootId.WindowsTemp))
        {
            Scope = scope,
            Schedulable = rule.Schedulable,
        };
    }

    /// <summary>규칙 경로 아래 파일 중 필터를 통과한 것만 고른다. 재분석 지점·하드 링크·폴더·'..' 경로는 후보가 되지 못한다.</summary>
    internal static CleanupSelection Collect(
        RuleFilters filters, IReadOnlyList<string[]> prefixes, IReadOnlyList<FileEntry> all, DateTimeOffset now, bool protectActiveFolders)
    {
        var skippedReparse = 0;
        var cutoff = now.UtcDateTime - TimeSpan.FromHours(filters.MinAgeHours);
        var reparseDirs = all.Where(IsReparse).Select(e => Split(e.RelativePath)).ToArray();
        var matched = new List<(FileEntry Entry, string[] Segments, int PrefixLength)>();
        foreach (var entry in all)
        {
            var segments = Split(entry.RelativePath);
            var prefix = prefixes.FirstOrDefault(p => StartsWith(segments, p));
            if (prefix is null || segments.Length <= prefix.Length || segments.Any(s => s is "." or ".."))
            {
                continue;
            }

            // 재분석 지점이거나 그 아래에 있으면 따라가지 않는다. 건너뛴 수만 센다.
            if (IsReparse(entry) || reparseDirs.Any(r => r.Length < segments.Length && StartsWith(segments, r)))
            {
                skippedReparse++;
                continue;
            }

            if (entry.LinkCount > 1 || entry.Attributes.HasFlag(FileAttributes.Directory))
            {
                continue;
            }

            var depth = segments.Length - prefix.Length;
            if ((!filters.Recursive && depth > 1) || depth - 1 > filters.MaxDepth)
            {
                continue;
            }

            var name = segments[^1];
            if (filters.Include is { Count: > 0 } include && !include.Any(p => FileGlob.IsMatch(p, name)))
            {
                continue;
            }

            if (filters.Exclude is { Count: > 0 } exclude && exclude.Any(p => FileGlob.IsMatch(p, name)))
            {
                continue;
            }

            matched.Add((entry, segments, prefix.Length));
        }

        // 임시 폴더 바로 아래 폴더 안에 최근에 바뀐 파일이 하나라도 있으면 그 폴더 전체를 남긴다(실행 중인 설치 프로그램의 작업 폴더 보호, modules.md 3.1.6).
        var freshFolders = protectActiveFolders && filters.MinAgeHours > 0
            ? matched.Where(m => m.Segments.Length > m.PrefixLength + 1 && m.Entry.LastWriteUtc > cutoff)
                .Select(m => FolderKey(m.Segments, m.PrefixLength)).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : [];
        var candidates = matched
            .Where(m => m.Entry.LastWriteUtc <= cutoff)
            .Where(m => m.Segments.Length <= m.PrefixLength + 1 || !freshFolders.Contains(FolderKey(m.Segments, m.PrefixLength)))
            .Select(m => new CleanupCandidate(m.Entry))
            .ToList();
        return new CleanupSelection(candidates, skippedReparse);
    }

    private static string FolderKey(string[] segments, int prefixLength) => string.Join('\\', segments.Take(prefixLength + 1));

    /// <summary>Chromium은 <c>Default</c>와 <c>Profile N</c> 폴더, Firefox는 프로필 폴더 전부. 파일이 하나라도 있는 폴더만 센다.</summary>
    private static IEnumerable<string> DetectProfiles(RuleProfiles profiles, IReadOnlyList<FileEntry> entries)
    {
        var baseSegments = Split(profiles.Base);
        return entries
            .Select(e => Split(e.RelativePath))
            .Where(s => s.Length > baseSegments.Length + 1 && StartsWith(s, baseSegments))
            .Select(s => s[baseSegments.Length])
            .Where(name => profiles.Kind == "firefox" ? IsPlainName(name) : IsChromiumProfile(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsChromiumProfile(string name) =>
        name.Equals("Default", StringComparison.OrdinalIgnoreCase)
        || (name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) && name.Length > 8 && name[8..].All(char.IsAsciiDigit));

    private static bool IsPlainName(string name) => name is not ("." or "..") && name.IndexOfAny(['\\', '/', ':', '*', '?']) < 0;

    private static bool PathExists(IReadOnlyList<FileEntry> entries, string path)
    {
        var prefix = Split(path);
        return entries.Any(e => StartsWith(Split(e.RelativePath), prefix));
    }

    private static bool IsReparse(FileEntry e) => e.IsReparsePoint || e.Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static int ParseBuild(string osBuild) =>
        int.TryParse(osBuild.Split('.')[0], out var build) ? build : 0;

    internal static string[] Split(string? path) =>
        string.IsNullOrEmpty(path) ? [] : path.Replace('/', '\\').Trim('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>접두어의 각 세그먼트와 같은 앞부분인지. 접두어의 <c>*</c>는 세그먼트 하나와 일치한다.</summary>
    internal static bool StartsWith(string[] segments, string[] prefix)
    {
        if (segments.Length < prefix.Length)
        {
            return false;
        }

        for (var i = 0; i < prefix.Length; i++)
        {
            if (prefix[i] != "*" && !string.Equals(segments[i], prefix[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }
}

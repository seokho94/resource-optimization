using Nimbus.Core.Paths;
using Nimbus.Core.Policy;

namespace Nimbus.Definitions;

/// <summary>
/// 스키마로 표현하지 못하는 L2 의미 검사(modules.md 4.4 V-1~V-8)와 L1 거부 목록 대조.
/// 하나라도 어기면 파일 전체를 거부한다(서명된 파일이 이상하다는 것은 배포 사고이므로 일부 규칙만 버리지 않는다).
/// V-7의 '이전 배포본보다 revision이 작아지지 않음'은 이전 배포본이 있어야 하므로 로더가 따로 확인하지 않고 id 중복만 본다.
/// </summary>
public static class CleanupRulesPolicyChecker
{
    private const string ProfilePlaceholder = "{profile}";
    private const int MinMachineAgeHours = 24;

    /// <summary>L1 대조용 대표 루트 경로. 실제 경로는 Platform이 해석하지만 L1은 경로 모양만 보므로 대표값으로 충분하다.</summary>
    private static readonly Dictionary<AllowedRootId, string> RepresentativeRoots = new()
    {
        [AllowedRootId.UserTemp] = @"C:\Users\user\AppData\Local\Temp",
        [AllowedRootId.WindowsTemp] = @"C:\Windows\Temp",
        [AllowedRootId.WerUser] = @"C:\Users\user\AppData\Local\Microsoft\Windows\WER\ReportArchive",
        [AllowedRootId.WerMachine] = @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive",
        [AllowedRootId.ExplorerCache] = @"C:\Users\user\AppData\Local\Microsoft\Windows\Explorer",
        [AllowedRootId.MemoryDump] = @"C:\Windows\Minidump",
        [AllowedRootId.LocalAppData] = @"C:\Users\user\AppData\Local",
        [AllowedRootId.RoamingAppData] = @"C:\Users\user\AppData\Roaming",
    };

    /// <summary>위반 목록을 반환한다. 비어 있으면 통과.</summary>
    public static IReadOnlyList<string> Check(CleanupRulesFile file)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in file.Rules)
        {
            if (!ids.Add(rule.Id))
            {
                errors.Add($"{rule.Id}: V-7 id 중복");
            }

            CheckRule(rule, errors);
        }

        return errors;
    }

    private static void CheckRule(CleanupRule rule, List<string> errors)
    {
        void Fail(string code, string message) => errors.Add($"{rule.Id}: {code} {message}");

        if (!Enum.TryParse<AllowedRootId>(rule.Root, ignoreCase: false, out var root) || !RepresentativeRoots.ContainsKey(root))
        {
            Fail("L2", $"허용 루트가 아님: {rule.Root}");
            return;
        }

        var isMachineRoot = AllowedRootCatalog.IsMachineScope(root);
        if (rule.Scope == "machine")
        {
            if (!isMachineRoot)
            {
                Fail("V-6", "machine 범위 규칙의 루트가 시스템 허용 루트가 아님");
            }

            if (rule.Filters.MinAgeHours < MinMachineAgeHours)
            {
                Fail("V-6", $"machine 범위 규칙의 minAgeHours는 {MinMachineAgeHours} 이상이어야 함");
            }
        }
        else if (isMachineRoot)
        {
            Fail("V-6", "user 범위 규칙이 시스템 루트를 지정함");
        }

        var hasProfiles = rule.Profiles is not null;
        if (rule.Profiles is not null)
        {
            CheckSegments(rule.Profiles.Base, allowProfile: false, allowWildcard: false, "profiles.base", Fail);
        }

        var personalRoot = L2Rules.IsPersonalDataRoot(root);
        foreach (var path in rule.Paths)
        {
            var segments = CheckSegments(path, hasProfiles, allowWildcard: true, "paths", Fail);
            if (segments.Length == 0)
            {
                if (personalRoot)
                {
                    Fail("V-4", "AppData 루트 자체를 대상으로 지정할 수 없음");
                }

                continue;
            }

            foreach (var segment in segments.Where(s => L2Rules.DeniedSegmentNames.Contains(s)))
            {
                Fail("V-3", $"개인 데이터 이름 포함: {segment}");
            }

            if (personalRoot)
            {
                if (segments.Length < 2)
                {
                    Fail("V-4", $"AppData 루트 바로 아래는 지정할 수 없음: {path}");
                }

                if (!L2Rules.AllowedLeafNames.Contains(segments[^1]))
                {
                    Fail("V-2", $"허용 목록에 없는 마지막 세그먼트: {segments[^1]}");
                }
            }

            CheckL1(rule, root, path, errors);
        }

        if (rule.Profiles is not null)
        {
            foreach (var segment in SplitPath(rule.Profiles.Base).Where(s => L2Rules.DeniedSegmentNames.Contains(s)))
            {
                Fail("V-3", $"profiles.base에 개인 데이터 이름 포함: {segment}");
            }
        }

        foreach (var pattern in (rule.Filters.Include ?? []).Concat(rule.Filters.Exclude ?? []))
        {
            if (pattern.Length == 0 || pattern.IndexOfAny(['\\', '/', ':']) >= 0)
            {
                Fail("V-5", $"filters 패턴은 파일 이름 패턴만 가능: {pattern}");
            }
        }

        foreach (var path in rule.App?.Detect?.AnyPathExists ?? [])
        {
            CheckSegments(path, allowProfile: false, allowWildcard: false, "app.detect.anyPathExists", Fail);
        }

        foreach (var path in rule.RequiresClosed?.LockFiles ?? [])
        {
            CheckSegments(path, allowProfile: false, allowWildcard: false, "requiresClosed.lockFiles", Fail);
        }
    }

    /// <summary>V-1: 한 경로를 세그먼트로 나눠 검사하고 세그먼트를 돌려준다. 빈 문자열은 루트 자체(세그먼트 없음).</summary>
    private static string[] CheckSegments(string path, bool allowProfile, bool allowWildcard, string field, Action<string, string> fail)
    {
        if (path.Length == 0)
        {
            return [];
        }

        if (path.Contains('/'))
        {
            fail("V-1", $"{field}: '/' 구분자 금지: {path}");
        }

        var segments = path.Split('\\');
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length == 0)
            {
                fail("V-1", $"{field}: 빈 세그먼트(앞 구분자·UNC·연속 구분자): {path}");
            }
            else if (segment is "." or "..")
            {
                fail("V-1", $"{field}: '.'·'..' 금지: {path}");
            }
            else if (segment.IndexOfAny([':', '%']) >= 0)
            {
                fail("V-1", $"{field}: 드라이브 문자·'%' 금지: {path}");
            }
            else if (segment == ProfilePlaceholder)
            {
                if (!allowProfile || i != 0)
                {
                    fail("V-1", $"{field}: {{profile}}은 profiles가 있을 때 첫 세그먼트로만 가능: {path}");
                }
            }
            else if (segment.Contains('*') && (!allowWildcard || segment != "*" || i == 0))
            {
                fail("V-1", $"{field}: '*'는 첫 세그먼트가 아닌 세그먼트 전체로만 가능: {path}");
            }
            else if (segment.IndexOfAny(['{', '}', '?']) >= 0)
            {
                fail("V-1", $"{field}: 허용되지 않는 문자: {path}");
            }
        }

        return segments;
    }

    private static string[] SplitPath(string path) => path.Length == 0 ? [] : path.Split('\\');

    private static void CheckL1(CleanupRule rule, AllowedRootId root, string path, List<string> errors)
    {
        var parts = new List<string> { RepresentativeRoots[root] };
        if (rule.Profiles is not null)
        {
            parts.AddRange(SplitPath(rule.Profiles.Base));
        }

        foreach (var segment in SplitPath(path))
        {
            parts.Add(segment == ProfilePlaceholder ? "Default" : segment == "*" ? "wildcard" : segment);
        }

        var full = string.Join('\\', parts);
        if (L1Rules.IsDeniedPath(full))
        {
            errors.Add($"{rule.Id}: L1 거부 대상 경로로 해석됨: {full}");
        }
    }
}

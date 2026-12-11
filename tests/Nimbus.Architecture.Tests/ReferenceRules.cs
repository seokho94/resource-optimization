namespace Nimbus.Architecture.Tests;

/// <summary>architecture.md 8장 '프로젝트 참조 규칙' 표. 직접·전이 참조를 모두 검사한다.</summary>
internal static class ReferenceRules
{
    private const string Core = "Nimbus.Core";
    private const string Platform = "Nimbus.Platform.Windows";
    private const string Engine = "Nimbus.Engine";
    private const string Generators = "Nimbus.Engine.Generators";
    private const string Definitions = "Nimbus.Definitions";
    private const string Ipc = "Nimbus.Ipc";
    private const string Ui = "Nimbus.Ui";
    private const string ModulesPrefix = "Nimbus.Modules.";

    private static readonly string[] Lower = [Engine, "Nimbus.Storage", Definitions, Ipc];

    public static IReadOnlyList<string> Check(IReadOnlyDictionary<string, string[]> graph)
    {
        var violations = new List<string>();
        foreach (var project in graph.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            foreach (var target in Reachable(graph, project).OrderBy(k => k, StringComparer.Ordinal))
            {
                var reason = Forbidden(project, target);
                if (reason is not null)
                    violations.Add($"{project} → {target}: {reason}");
            }
        }
        return violations;
    }

    private static string? Forbidden(string from, string to)
    {
        if (from == Ui) return null;

        if (from == Core || from == Generators)
            return "Core·Generators는 다른 프로젝트를 참조할 수 없다";

        if (from == Platform)
            return to == Core ? null : "Platform.Windows는 Core만 참조할 수 있다";

        if (Lower.Contains(from))
            return to is Core or Platform
                ? null
                : "Engine/Storage/Definitions/Ipc는 Core, Platform만 참조할 수 있다(Ui·Elevated 금지)";

        if (from.StartsWith(ModulesPrefix, StringComparison.Ordinal))
        {
            if (to is Core or Platform or Engine or Definitions or Generators) return null;
            if (to == Ui) return "Modules는 Ui를 참조할 수 없다";
            if (to == Ipc) return "Modules는 Ipc를 참조할 수 없다";
            if (to.StartsWith(ModulesPrefix, StringComparison.Ordinal)) return "Modules 간 직접 참조 금지(M-6)";
            return "Modules는 Core, Platform, Engine, Definitions만 참조할 수 있다";
        }

        if (from is "Nimbus.Elevated" or "Nimbus.Scheduled")
        {
            if (to == Ui) return "Elevated/Scheduled는 Ui를 참조할 수 없다";
            if (to == ModulesPrefix + "AppUpdate") return "Elevated/Scheduled는 Modules.AppUpdate를 참조할 수 없다";
            return null;
        }

        return $"규칙 표에 없는 프로젝트 {from}: ReferenceRules에 규칙을 추가해야 한다";
    }

    private static HashSet<string> Reachable(IReadOnlyDictionary<string, string[]> graph, string start)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>(graph.TryGetValue(start, out var first) ? first : []);
        while (stack.Count > 0)
        {
            var next = stack.Pop();
            if (!seen.Add(next)) continue;
            if (graph.TryGetValue(next, out var children))
                foreach (var c in children) stack.Push(c);
        }
        return seen;
    }
}

using Xunit;

namespace Nimbus.Architecture.Tests;

public class ReferenceRuleTests
{
    [Fact]
    public void Current_solution_satisfies_reference_rules()
    {
        var violations = ReferenceRules.Check(ProjectGraph.LoadSrc());
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Core_referencing_Platform_is_rejected()
    {
        var graph = Mutate(g => g["Nimbus.Core"] = ["Nimbus.Platform.Windows"]);
        Assert.Contains(ReferenceRules.Check(graph), v => v.StartsWith("Nimbus.Core → Nimbus.Platform.Windows", StringComparison.Ordinal));
    }

    [Fact]
    public void Engine_referencing_Ui_is_rejected()
    {
        var graph = Mutate(g => g["Nimbus.Engine"] = [.. g["Nimbus.Engine"], "Nimbus.Ui"]);
        Assert.Contains(ReferenceRules.Check(graph), v => v.StartsWith("Nimbus.Engine → Nimbus.Ui", StringComparison.Ordinal));
    }

    [Fact]
    public void Module_referencing_Ipc_is_rejected()
    {
        var graph = Mutate(g => g["Nimbus.Modules.Startup"] = [.. g["Nimbus.Modules.Startup"], "Nimbus.Ipc"]);
        Assert.Contains(ReferenceRules.Check(graph), v => v.StartsWith("Nimbus.Modules.Startup → Nimbus.Ipc", StringComparison.Ordinal));
    }

    [Fact]
    public void Module_referencing_other_module_is_rejected()
    {
        var graph = Mutate(g =>
        {
            g["Nimbus.Modules.Other"] = [];
            g["Nimbus.Modules.Startup"] = [.. g["Nimbus.Modules.Startup"], "Nimbus.Modules.Other"];
        });
        Assert.Contains(ReferenceRules.Check(graph), v => v.Contains("Modules 간", StringComparison.Ordinal));
    }

    [Fact]
    public void Elevated_reaching_Ui_transitively_is_rejected()
    {
        var graph = Mutate(g => g["Nimbus.Ipc"] = [.. g["Nimbus.Ipc"], "Nimbus.Ui"]);
        Assert.Contains(ReferenceRules.Check(graph), v => v.StartsWith("Nimbus.Elevated → Nimbus.Ui", StringComparison.Ordinal));
    }

    private static Dictionary<string, string[]> Mutate(Action<Dictionary<string, string[]>> change)
    {
        var graph = new Dictionary<string, string[]>(ProjectGraph.LoadSrc(), StringComparer.Ordinal);
        change(graph);
        return graph;
    }
}

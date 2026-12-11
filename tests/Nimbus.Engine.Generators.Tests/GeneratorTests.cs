using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Nimbus.Engine.Generators.Tests;

public class GeneratorTests
{
    private static readonly ImmutableArray<MetadataReference> References = BuildReferences();

    private static ImmutableArray<MetadataReference> BuildReferences()
    {
        var tpa = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        return tpa
            .Where(p => Path.GetFileName(p) is "System.Runtime.dll" or "System.Private.CoreLib.dll" or "netstandard.dll"
                or "System.Collections.dll" or "System.Threading.Tasks.dll" or "System.Runtime.InteropServices.dll")
            .Concat([typeof(SampleModuleBase).Assembly.Location,
                     typeof(Nimbus.Engine.Abstractions.IOptimizationModule).Assembly.Location,
                     typeof(Nimbus.Engine.Registry.ModuleRegistry).Assembly.Location,
                     typeof(Nimbus.Core.History.RiskLevel).Assembly.Location])
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToImmutableArray();
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, string[] Sources, Compilation Output) Run(string source)
    {
        var compilation = CSharpCompilation.Create("Snippet",
            [CSharpSyntaxTree.ParseText(source)], References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ModuleGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diags);
        var result = driver.GetRunResult();
        return (diags, result.GeneratedTrees.Select(t => t.GetText().ToString()).ToArray(), output);
    }

    private const string Usings = """
        using Nimbus.Core.History;
        using Nimbus.Engine.Abstractions;
        using Nimbus.Engine.Generators.Tests;

        """;

    private static string ModuleSource(string id, string cls, string attrExtra = "", string body = "") =>
        $$"""
        {{Usings}}
        [Module("{{id}}", "k.{{cls}}", ModuleCategory.Cleanup, ElevationRequirement.None, RiskLevel.Low, RollbackKind.None, 100{{attrExtra}})]
        public sealed class {{cls}} : SampleModuleBase
        {
            {{body}}
            public override ModuleDescriptor Descriptor => throw new System.NotSupportedException();
        }
        """;

    [Fact]
    public void Generates_catalog_with_direct_constructor_calls_and_no_reflection()
    {
        // 두 클래스를 한 소스에 넣으므로 using 중복을 피하려고 두 번째는 별도 네임스페이스 없이 이어 붙인다.
        var source = ModuleSource("F-01", "A") + "\n" + ModuleSource("F-02", "B", ", Schedulable = true, AllowedHosts = HostKind.Scheduled")
            .Replace(Usings, "");
        var (diags, sources, output) = Run(source);

        Assert.Empty(diags);
        var src = Assert.Single(sources);
        Assert.Contains("public static class SnippetModuleCatalog", src);
        Assert.Contains("static () => new global::A()", src);
        Assert.Contains("static () => new global::B()", src);
        Assert.Contains("\"F-01\"", src);
        Assert.DoesNotContain("Activator", src);
        Assert.DoesNotContain("typeof", src);
        Assert.DoesNotContain("GetType", src);
        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Output_is_ordered_by_id_regardless_of_declaration_order()
    {
        var source = ModuleSource("F-09", "Z") + "\n" + ModuleSource("F-03", "Y").Replace(Usings, "");
        var (_, sources, _) = Run(source);
        var src = Assert.Single(sources);
        Assert.True(src.IndexOf("\"F-03\"", StringComparison.Ordinal) < src.IndexOf("\"F-09\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_feature_id_is_an_error_and_nothing_is_generated()
    {
        var source = ModuleSource("F-01", "A") + "\n" + ModuleSource("F-01", "B").Replace(Usings, "");
        var (diags, sources, _) = Run(source);

        var d = Assert.Single(diags);
        Assert.Equal("NIMBUS001", d.Id);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Contains("F-01", d.GetMessage());
        Assert.Empty(sources);
    }

    [Fact]
    public void Class_not_implementing_module_interface_is_an_error()
    {
        var (diags, _, _) = Run(Usings + """
            [Module("F-01", "k", ModuleCategory.Cleanup, ElevationRequirement.None, RiskLevel.Low, RollbackKind.None, 100)]
            public sealed class NotAModuleClass { }
            """);
        Assert.Contains(diags, d => d.Id == "NIMBUS002" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Class_without_public_default_constructor_is_an_error()
    {
        var (diags, _, _) = Run(ModuleSource("F-01", "A", body: "public A(int x) { }"));
        Assert.Contains(diags, d => d.Id == "NIMBUS003" && d.Severity == DiagnosticSeverity.Error);

        (diags, _, _) = Run(ModuleSource("F-01", "A", body: "private A() { }"));
        Assert.Contains(diags, d => d.Id == "NIMBUS003");
    }

    [Fact]
    public void Schedulable_module_with_risk_above_low_is_an_error()
    {
        var (diags, sources, _) = Run(Usings + """
            [Module("F-01", "k", ModuleCategory.Cleanup, ElevationRequirement.None, RiskLevel.Medium, RollbackKind.None, 100, Schedulable = true)]
            public sealed class A : SampleModuleBase
            {
                public override ModuleDescriptor Descriptor => throw new System.NotSupportedException();
            }
            """);
        Assert.Contains(diags, d => d.Id == "NIMBUS004" && d.Severity == DiagnosticSeverity.Error);
        Assert.Empty(sources);
    }

    [Fact]
    public void Abstract_class_is_an_error()
    {
        var (diags, _, _) = Run(Usings + """
            [Module("F-01", "k", ModuleCategory.Cleanup, ElevationRequirement.None, RiskLevel.Low, RollbackKind.None, 100)]
            public abstract class A : SampleModuleBase { }
            """);
        Assert.Contains(diags, d => d.Id == "NIMBUS005");
    }

    [Fact]
    public void No_module_classes_generates_nothing()
    {
        var (diags, sources, _) = Run("public class Plain { }");
        Assert.Empty(diags);
        Assert.Empty(sources);
    }
}

using Xunit;

namespace Nimbus.Architecture.Tests;

/// <summary>금지 API 설정(BannedSymbols)이 빌드에 연결되어 있는지 검사한다. 실제 위반은 BannedApiAnalyzers가 RS0030 오류로 막는다.</summary>
public class BannedSymbolsTests
{
    private static string Read(string relative) => File.ReadAllText(Path.Combine(ProjectGraph.RepoRoot, relative));

    [Fact]
    public void Core_bans_File_Registry_Process()
    {
        var text = Read("build/BannedSymbols.Core.txt");
        Assert.Contains("T:System.IO.File;", text, StringComparison.Ordinal);
        Assert.Contains("T:Microsoft.Win32.Registry;", text, StringComparison.Ordinal);
        Assert.Contains("T:System.Diagnostics.Process;", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Elevated_bans_Assembly_Load()
        => Assert.Contains("Assembly.Load(", Read("build/BannedSymbols.Elevated.txt"), StringComparison.Ordinal);

    [Fact]
    public void All_projects_ban_unverified_Process_Start()
        => Assert.Contains("Process.Start(", Read("build/BannedSymbols.txt"), StringComparison.Ordinal);

    [Fact]
    public void Build_props_wires_analyzer_and_symbol_files()
    {
        var props = Read("Directory.Build.props");
        Assert.Contains("Microsoft.CodeAnalysis.BannedApiAnalyzers", props, StringComparison.Ordinal);
        Assert.Contains(@"build\BannedSymbols.txt", props, StringComparison.Ordinal);
        Assert.Contains(@"build\BannedSymbols.Core.txt", props, StringComparison.Ordinal);
        Assert.Contains(@"build\BannedSymbols.Elevated.txt", props, StringComparison.Ordinal);
    }
}

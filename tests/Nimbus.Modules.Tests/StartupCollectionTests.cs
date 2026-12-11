using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Startup;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Modules.Tests;

/// <summary>F-06 시작 폴더·StartupTask 수집과 서명자·시작 영향 표시.</summary>
public class StartupCollectionTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private const string UserFolder = @"C:\Users\u\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup";
    private const string CommonFolder = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Startup";
    private const string ApprovedFolderKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    private const string PackagedRoot =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
    private static readonly DateTime Stamp = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly StartupAppsModule _module = new();

    private static ModuleTestEnvironment NewEnv()
    {
        var env = new ModuleTestEnvironment();
        env.Files.SetRootPath("StartupFolderUser", UserFolder).SetRootPath("StartupFolderCommon", CommonFolder);
        return env;
    }

    private static void AddFolderFile(ModuleTestEnvironment env, string root, string name, long size = 1024) =>
        env.Files.AddFile(root, name, size, Stamp);

    private Task<ScanResult> ScanAsync(ModuleTestEnvironment env) => _module.ScanAsync(env.CreateScanContext(), Ct);

    private static void SeedPackaged(ModuleTestEnvironment env, string family, string task, int state) =>
        env.Registry.Seed("HKCU", "64", $@"{PackagedRoot}\{family}\{task}", "State", "REG_DWORD", BitConverter.GetBytes(state));

    private static Selection Pick(params string[] ids) => new(ids, new Dictionary<string, string>(), SelectionSource.Manual);

    [Fact]
    public async Task Scan_collects_user_and_common_startup_folders_and_packaged_tasks()
    {
        var env = NewEnv();
        AddFolderFile(env, "StartupFolderUser", "Notes.lnk");
        AddFolderFile(env, "StartupFolderUser", "desktop.ini");
        AddFolderFile(env, "StartupFolderCommon", "Tool.exe");
        env.Files.AddReparsePoint("StartupFolderCommon", "Junction.lnk", Stamp);
        SeedPackaged(env, "Contoso.App_abc", "MyStartup", 2);
        SeedPackaged(env, "Fabrikam.App_xyz", "Boot", 1);
        env.Registry.Seed("HKCU", "64", StartupSeeds.RunUserKey, "Alpha", "REG_SZ", StartupSeeds.Command(@"C:\Alpha\alpha.exe"));

        var scan = await ScanAsync(env);

        Assert.Equal(
            ["PackagedStartupTask:Contoso.App_abc/MyStartup", "PackagedStartupTask:Fabrikam.App_xyz/Boot", "RunUser:Alpha",
             "StartupFolderCommon:Tool.exe", "StartupFolderUser:Notes.lnk"],
            scan.Items.Select(i => i.TargetId).Order(StringComparer.Ordinal).ToArray());
        var folder = scan.Items.Single(i => i.TargetId == "StartupFolderCommon:Tool.exe");
        Assert.Equal(ChangeScope.Machine, folder.Scope);
        Assert.Equal(ApprovedFolderKey, folder.Target.Key);
        Assert.Equal("HKLM", folder.Target.Hive);
        Assert.Equal(ChangeScope.User, scan.Items.Single(i => i.TargetId == "StartupFolderUser:Notes.lnk").Scope);
        var task = scan.Items.Single(i => i.TargetId == "PackagedStartupTask:Fabrikam.App_xyz/Boot");
        Assert.Contains("disabled", task.Badges);
        Assert.Contains("settingsOnly", task.Badges);
        Assert.DoesNotContain("disabled", scan.Items.Single(i => i.TargetId == "PackagedStartupTask:Contoso.App_abc/MyStartup").Badges);
    }

    [Fact]
    public async Task Scan_reports_folder_item_disabled_by_startup_approved()
    {
        var env = NewEnv();
        AddFolderFile(env, "StartupFolderUser", "Notes.lnk");
        env.Registry.Seed("HKCU", "64", ApprovedFolderKey, "Notes.lnk", "REG_BINARY", [3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8]);

        var item = Assert.Single((await ScanAsync(env)).Items);

        Assert.Contains("disabled", item.Badges);
        Assert.Null(item.Proposed);
    }

    [Fact]
    public async Task Packaged_task_is_display_only_and_excluded_from_the_plan()
    {
        var env = NewEnv();
        SeedPackaged(env, "Contoso.App_abc", "MyStartup", 2);
        var scan = await ScanAsync(env);

        var plan = await _module.PreviewAsync(scan, Pick(scan.Items[0].TargetId), env.CreatePreviewContext(), Ct);

        Assert.Empty(plan.Changes);
        Assert.Equal("F06.DisplayOnly", Assert.Single(plan.Excluded).ReasonCode);
        Assert.Equal(0, env.WriteCount);
    }

    [Fact]
    public async Task Signed_executable_shows_publisher_and_missing_signature_shows_unverified()
    {
        var env = NewEnv();
        env.Registry.Seed("HKCU", "64", StartupSeeds.RunUserKey, "Signed", "REG_SZ", StartupSeeds.Command("\"C:\\Program Files\\Contoso\\c.exe\" /min"));
        env.Registry.Seed("HKCU", "64", StartupSeeds.RunUserKey, "Plain", "REG_SZ", StartupSeeds.Command(@"C:\Plain\p.exe"));
        env.Registry.Seed("HKCU", "64", StartupSeeds.RunUserKey, "NoPath", "REG_SZ", StartupSeeds.Command("cmd /c something"));
        env.Inspectors.Signers[@"C:\Program Files\Contoso\c.exe"] = new SignerInfo("CN=Contoso Ltd, O=Contoso", "AB", false, false);

        var items = (await ScanAsync(env)).Items.ToDictionary(i => i.DisplayNameLiteral!);

        Assert.Equal(StartupDetails.Signed, items["Signed"].Details![StartupDetails.Signature]);
        Assert.Equal("Contoso Ltd", items["Signed"].Details![StartupDetails.Publisher]);
        Assert.Equal(@"C:\Program Files\Contoso\c.exe", items["Signed"].Details![StartupDetails.Path]);
        Assert.Equal(StartupDetails.Unverified, items["Plain"].Details![StartupDetails.Signature]);
        Assert.False(items["Plain"].Details!.ContainsKey(StartupDetails.Publisher));
        Assert.Equal(StartupDetails.Unverified, items["NoPath"].Details![StartupDetails.Signature]);
    }

    [Fact]
    public async Task Startup_folder_executable_is_inspected_by_resolved_path()
    {
        var env = NewEnv();
        AddFolderFile(env, "StartupFolderCommon", "Tool.exe");
        env.Inspectors.Signers[CommonFolder + @"\Tool.exe"] = new SignerInfo("CN=Fabrikam", null, false, false);

        var item = Assert.Single((await ScanAsync(env)).Items);

        Assert.Equal("Fabrikam", item.Details![StartupDetails.Publisher]);
    }

    [Fact]
    public async Task Impact_uses_startup_delay_events_first_then_file_size_then_not_measured()
    {
        var env = NewEnv();
        foreach (var (name, path) in new[] { ("Slow", @"C:\A\slow.exe"), ("Big", @"C:\A\big.exe"), ("Small", @"C:\A\small.exe"), ("Unknown", @"C:\A\unknown.exe") })
            env.Registry.Seed("HKCU", "64", StartupSeeds.RunUserKey, name, "REG_SZ", StartupSeeds.Command(path));
        env.Files.SetFileSize(@"C:\A\slow.exe", 1).SetFileSize(@"C:\A\big.exe", 80L * 1024 * 1024).SetFileSize(@"C:\A\small.exe", 1024);
        env.Inspectors.Events[StartupInfo.PerformanceChannel] =
        [
            "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><EventData><Data Name='FileName'>slow.exe</Data><Data Name='TotalTime'>4500</Data></EventData></Event>",
            "not xml",
        ];

        var items = (await ScanAsync(env)).Items.ToDictionary(i => i.DisplayNameLiteral!);

        Assert.Equal((StartupDetails.High, StartupDetails.BasisEvent), (items["Slow"].Details![StartupDetails.Impact], items["Slow"].Details![StartupDetails.ImpactBasis]));
        Assert.Equal((StartupDetails.High, StartupDetails.BasisSize), (items["Big"].Details![StartupDetails.Impact], items["Big"].Details![StartupDetails.ImpactBasis]));
        Assert.Equal(StartupDetails.Low, items["Small"].Details![StartupDetails.Impact]);
        Assert.Equal((StartupDetails.NotMeasured, StartupDetails.BasisNone), (items["Unknown"].Details![StartupDetails.Impact], items["Unknown"].Details![StartupDetails.ImpactBasis]));
    }

    [Theory]
    [InlineData("\"C:\\A B\\x.exe\" -k", "C:\\A B\\x.exe")]
    [InlineData("C:\\A B\\x.exe -k", "C:\\A B\\x.exe")]
    [InlineData("C:\\x.exe", "C:\\x.exe")]
    [InlineData("rundll32 foo", null)]
    [InlineData("", null)]
    public void ExecutablePath_parses_command_lines(string command, string? expected) =>
        Assert.Equal(expected, StartupInfo.ExecutablePath(command));

    [Fact]
    public async Task Disable_of_folder_item_whose_file_was_removed_reports_target_gone()
    {
        var env = NewEnv();
        AddFolderFile(env, "StartupFolderUser", "Notes.lnk");
        var scan = await ScanAsync(env);
        var plan = await _module.PreviewAsync(scan, Pick("StartupFolderUser:Notes.lnk"), env.CreatePreviewContext(), Ct);
        env.Files.DeleteUnderRoot("StartupFolderUser", new FileEntry("Notes.lnk", 1024, Stamp, FileAttributes.Normal, false, 1), Stamp);

        var outcome = await _module.ApplyAsync(plan.Changes[0], env.CreateMutationContext(), Ct);

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.TargetGone, outcome.Error!.Code);
    }
}

/// <summary>사용자 시작 폴더: 사용 안 함으로 바꿨다가 변경 전 상태(승인 값 없음·변형 바이트)로 되돌린다.</summary>
public class StartupFolderUserRoundTripTests : ModuleRoundTripTests<StartupAppsModule>
{
    protected override StartupAppsModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env)
    {
        var stamp = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        env.Files.SetRootPath("StartupFolderUser", @"C:\U\Startup");
        env.Files.AddFile("StartupFolderUser", "Notes.lnk", 900, stamp);
        env.Files.AddFile("StartupFolderUser", "Other.lnk", 900, stamp);
        env.Registry.Seed("HKCU", "64", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", "Other.lnk",
            "REG_BINARY", StartupSeeds.EnabledVariant);
    }

    protected override Selection CreateSelection(ScanResult scan) =>
        new([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual);
}

/// <summary>공용 시작 폴더(HKLM): 상승 작업자 컨텍스트에서 같은 왕복.</summary>
public class StartupFolderCommonRoundTripTests : ModuleRoundTripTests<StartupAppsModule>
{
    protected override StartupAppsModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env)
    {
        env.Host = HostKind.Elevated;
        env.Scope = ChangeScope.Machine;
        env.Files.AddFile("StartupFolderCommon", "Tool.exe", 5000, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        env.Registry.Seed("HKLM", "64", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", "Tool.exe",
            "REG_BINARY", StartupSeeds.Enabled);
    }

    protected override Selection CreateSelection(ScanResult scan) =>
        new([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual);
}

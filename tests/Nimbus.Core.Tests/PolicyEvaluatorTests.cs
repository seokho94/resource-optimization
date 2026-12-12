using Nimbus.Core.Paths;
using Nimbus.Core.Policy;
using Xunit;

namespace Nimbus.Core.Tests;

public class PolicyEvaluatorTests
{
    private static AllowedRootSet Roots(params (AllowedRootId Id, string[] Paths)[] entries)
    {
        var map = new Dictionary<AllowedRootId, IReadOnlyList<string>>();
        foreach (var (id, paths) in entries)
        {
            map[id] = paths;
        }

        return AllowedRootSet.Create(map);
    }

    private static PolicyEvaluator Evaluator() => new(Roots(
        (AllowedRootId.WindowsTemp, [@"C:\Windows\Temp"]),
        (AllowedRootId.UpdateDownload, [@"C:\Windows\SoftwareDistribution\Download"]),
        (AllowedRootId.UserTemp, [@"C:\Users\Kim\AppData\Local\Temp"]),
        (AllowedRootId.LocalAppData, [@"C:\Users\Kim\AppData\Local"]),
        (AllowedRootId.RoamingAppData, [@"C:\Users\Kim\AppData\Roaming"]),
        (AllowedRootId.MemoryDump, [@"C:\Windows\Minidump"])));

    // 일부러 넓은 루트를 넣어도 L1은 항상 이긴다.
    private static PolicyEvaluator Broad() => new(Roots(
        (AllowedRootId.WindowsTemp, [@"C:\Windows\Temp"]),
        (AllowedRootId.MemoryDump, [@"C:\Users\Kim"])));

    // ---- 허용 루트 포함 판정 ----

    [Fact]
    public void FileUnderRoot_IsAllowed()
    {
        var d = Evaluator().EvaluateFileTarget(AllowedRootId.WindowsTemp, @"C:\windows\temp\foo\bar.tmp");
        Assert.Equal(PolicyDecisionKind.Allowed, d.Kind);
    }

    [Theory]
    [InlineData(@"C:\Windows\Temp")]                         // 루트 자체
    [InlineData(@"C:\Windows\Temp2\x")]                      // 접두 문자열만 같음
    [InlineData(@"C:\Windows\Temp\..\System32\x.dll")]       // .. 로 탈출
    [InlineData(@"C:\Windows\Temp\..\..\Users\Kim\Documents\a.docx")]
    [InlineData(@"D:\Windows\Temp\x")]
    [InlineData(@"\\server\share\Windows\Temp\x")]           // UNC
    [InlineData(@"\\?\UNC\server\share\x")]
    [InlineData(@"\\.\C:\Windows\Temp\x")]                   // 장치 경로
    [InlineData(@"C:\PROGRA~1\x")]                           // 8.3
    public void FileOutsideRootOrMalformed_IsDenied(string path)
    {
        var d = Evaluator().EvaluateFileTarget(AllowedRootId.WindowsTemp, path);
        Assert.True(d.IsDenied);
    }

    [Fact]
    public void RootNotConfigured_IsDenied()
    {
        var evaluator = new PolicyEvaluator(AllowedRootSet.Empty);
        var d = evaluator.EvaluateFileTarget(AllowedRootId.WindowsTemp, @"C:\Windows\Temp\x");
        Assert.Equal(PolicyReasonCodes.L2RootUnavailable, d.ReasonCode);
    }

    [Fact]
    public void FileTargetWithoutRootId_FindsContainingRoot()
    {
        Assert.False(Evaluator().EvaluateFileTarget(@"C:\Users\Kim\AppData\Local\Temp\x").IsDenied);
        Assert.True(Evaluator().EvaluateFileTarget(@"C:\Users\Kim\Documents\x").IsDenied);
    }

    [Fact]
    public void AllowedRootSet_RejectsDriveRootAndInvalidAndL1Roots()
    {
        Assert.Throws<ArgumentException>(() => Roots((AllowedRootId.UserTemp, [@"C:\"])));
        Assert.Throws<ArgumentException>(() => Roots((AllowedRootId.UserTemp, [@"\\server\share"])));
        Assert.Throws<ArgumentException>(() => Roots((AllowedRootId.UserTemp, [@"C:\Users\LONGUS~1\Temp"])));
        Assert.Throws<ArgumentException>(() => Roots((AllowedRootId.UpdateDownload, [@"C:\Windows\SoftwareDistribution\DataStore"])));
    }

    // ---- L1: 허용 루트·L2 접두어가 포함해도 항상 거부 ----

    [Theory]
    [InlineData(@"C:\Windows\SoftwareDistribution\DataStore")]
    [InlineData(@"C:\Windows\SoftwareDistribution\DataStore\Logs\edb.log")]
    [InlineData(@"C:\windows\softwaredistribution\datastore\x")]
    [InlineData(@"C:\Windows\SoftwareDistribution")]                 // 루트 자체
    [InlineData(@"C:\Windows\Prefetch\a.pf")]
    [InlineData(@"C:\Windows\Installer\x.msi")]
    [InlineData(@"C:\Windows\WinSxS\x")]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts")]
    [InlineData(@"C:\Windows\System32\config\SAM")]
    [InlineData(@"C:\Windows.old\Users")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Users\Kim\AppData\Local\Google\Chrome\User Data\Default\Network\Cookies")]
    [InlineData(@"C:\Users\Kim\AppData\Local\Google\Chrome\User Data\Default\Login Data")]
    [InlineData(@"C:\Users\Kim\AppData\Roaming\Mozilla\Firefox\Profiles\x\cookies.sqlite")]
    [InlineData(@"C:\Users\Kim\AppData\Roaming\Mozilla\Firefox\Profiles\x\key4.db")]
    public void L1Path_IsAlwaysDenied_EvenInsideAllowedRoots(string path)
    {
        Assert.True(L1Rules.IsDeniedPath(path));
        var evaluator = Broad();
        Assert.True(evaluator.EvaluateFileTarget(path).IsDenied);
        foreach (var root in Enum.GetValues<AllowedRootId>())
        {
            Assert.True(evaluator.EvaluateFileTarget(root, path).IsDenied, $"{root} {path}");
        }
    }

    [Fact]
    public void L1Path_CheckedBeforeRoot_ReasonIsL1()
    {
        var d = Broad().EvaluateFileTarget(AllowedRootId.MemoryDump, @"C:\Users\Kim\AppData\Local\Google\Chrome\User Data\Default\Login Data");
        Assert.Equal(PolicyReasonCodes.L1Path, d.ReasonCode);
    }

    [Theory]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows Defender\Features")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU")]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate")]
    [InlineData(@"HKCU\Software\Microsoft\Windows\CurrentVersion\RunOnce")]       // L2 접두어 안이어도 거부
    [InlineData(@"HKCU\Software\Microsoft\Windows\CurrentVersion\RunOnce\x")]
    [InlineData(@"HKCU\Software\Microsoft\Windows\CurrentVersion\AppHost")]       // SmartScreen
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon")]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows")]    // AppInit_DLLs
    [InlineData(@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows NT\CurrentVersion\Windows")]
    [InlineData(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows Defender")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios")]  // VBS/HVCI
    [InlineData(@"HKLM\SYSTEM\ControlSet001\Control\DeviceGuard")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\wuauserv")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\DiagTrack\Parameters")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\WinDefend")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\WindowsFirewall")]
    public void L1RegistryKey_IsAlwaysDenied(string key)
    {
        Assert.True(L1Rules.IsDeniedRegistryKey(key));
        var d = new PolicyEvaluator(AllowedRootSet.Empty).EvaluateRegistryKey(key);
        Assert.True(d.IsDenied);
        Assert.Equal(PolicyReasonCodes.L1RegistryKey, d.ReasonCode);
    }

    [Theory]
    [InlineData("wuauserv")]
    [InlineData("WUAUSERV")]
    [InlineData("bits")]
    [InlineData("WinDefend")]
    [InlineData("DiagTrack")]
    [InlineData("dmwappushservice")]
    [InlineData("mpssvc")]
    [InlineData("NimbusSvc")]
    [InlineData("")]
    public void L1Service_IsDenied(string name) => Assert.True(PolicyEvaluator.EvaluateService(name).IsDenied);

    [Fact]
    public void UnlistedService_IsNotDeniedByL1() => Assert.False(PolicyEvaluator.EvaluateService("Spooler").IsDenied);

    [Theory]
    [InlineData(@"\Microsoft\Windows\UpdateOrchestrator\Schedule Scan")]
    [InlineData(@"\microsoft\windows\defrag\ScheduledDefrag")]
    [InlineData(@"Microsoft\Windows\X")]                  // 앞 구분자 생략
    [InlineData(@"/Microsoft/Windows/X")]
    [InlineData(@"\Microsoft")]
    [InlineData(@"\\Microsoft\\X")]                       // 중복 구분자
    [InlineData(@"\Vendor\..\Microsoft\X")]               // .. 우회
    [InlineData(@"\Nimbus\ScheduledCleanup")]             // 제품 자신의 작업
    [InlineData("")]
    public void L1MicrosoftTask_IsDenied(string taskPath) =>
        Assert.True(PolicyEvaluator.EvaluateScheduledTask(taskPath).IsDenied);

    [Theory]
    [InlineData(@"\Adobe\Updater")]
    [InlineData(@"\MicrosoftEdgeUpdateTaskMachineCore")] // 접두 문자열만 비슷한 루트 작업
    public void NonMicrosoftTask_IsNotDeniedByL1(string taskPath) =>
        Assert.False(PolicyEvaluator.EvaluateScheduledTask(taskPath).IsDenied);

    [Theory]
    [InlineData(@"Dism.exe /Online /Cleanup-Image /StartComponentCleanup /ResetBase")]
    [InlineData(@"dism /resetbase")]
    [InlineData(@"cmd /c rd /s C:\Windows\SoftwareDistribution\DataStore")]
    public void ForbiddenCommandLine_IsDenied(string cmd) => Assert.True(PolicyEvaluator.EvaluateCommandLine(cmd).IsDenied);

    // ---- L2 레지스트리 접두어 ----

    [Theory]
    [InlineData(@"HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager")]
    [InlineData(@"hkcu\software\microsoft\windows\currentversion\explorer\advanced")]
    [InlineData(@"HKCU\Control Panel\International\User Profile\ko-KR")]
    [InlineData(@"HKCU\Software\Microsoft\GameBar")]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")]
    public void RegistryKeyUnderL2Prefix_IsAllowed(string key) =>
        Assert.False(new PolicyEvaluator(AllowedRootSet.Empty).EvaluateRegistryKey(key).IsDenied);

    [Theory]
    [InlineData(@"HKCU\Software\Microsoft\Windows\CurrentVersion")]                 // 접두어 키 자체
    [InlineData(@"HKCU\Software\Vendor\App")]
    [InlineData(@"HKCU\Software\Microsoft\GameBarOther")]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run")]
    [InlineData(@"HKCU\Software\Microsoft\Windows\CurrentVersion\..\..\..\Policies")]
    [InlineData(@"HKCR\.txt")]
    [InlineData(@"")]
    public void RegistryKeyOutsideL2Prefix_IsDenied(string key) =>
        Assert.True(new PolicyEvaluator(AllowedRootSet.Empty).EvaluateRegistryKey(key).IsDenied);

    // ---- P-5: 정의 파일은 범위를 넓힐 수 없다 ----

    [Theory]
    [InlineData(@"C:\Windows")]                                  // 루트의 상위
    [InlineData(@"C:\")]
    [InlineData(@"C:\Windows\Temp")]                             // 루트 자체(넓히기·동일)
    [InlineData(@"C:\Windows\System32")]                         // 형제
    [InlineData(@"C:\Users\Kim\Documents")]
    [InlineData(@"D:\Windows\Temp\x")]
    [InlineData(@"\\server\share\x")]
    [InlineData(@"C:\Windows\Temp\..")]                          // .. 로 상위
    [InlineData(@"C:\Windows\Temp\..\..\Users")]
    public void DefinitionProposal_ToWidenRoot_IsDenied(string proposed)
    {
        var d = Evaluator().EvaluateDefinitionRootProposal(AllowedRootId.WindowsTemp, proposed);
        Assert.True(d.IsDenied);
    }

    [Fact]
    public void DefinitionProposal_WidenReason_IsP5()
    {
        var d = Evaluator().EvaluateDefinitionRootProposal(AllowedRootId.WindowsTemp, @"C:\Users\Kim\Documents");
        Assert.Equal(PolicyReasonCodes.P5WidenRoot, d.ReasonCode);
    }

    [Fact]
    public void DefinitionProposal_ToNarrowRoot_IsAllowed()
    {
        var d = Evaluator().EvaluateDefinitionRootProposal(AllowedRootId.WindowsTemp, @"C:\Windows\Temp\MyApp\Cache");
        Assert.Equal(PolicyDecisionKind.Allowed, d.Kind);
    }

    [Fact]
    public void DefinitionProposal_ForL1Path_IsDenied_EvenWhenInsideRoot()
    {
        var d = Broad().EvaluateDefinitionRootProposal(AllowedRootId.MemoryDump, @"C:\Users\Kim\AppData\Roaming\Mozilla\Firefox\Profiles\x\key4.db");
        Assert.Equal(PolicyReasonCodes.L1Path, d.ReasonCode);
    }

    [Theory]
    [InlineData(AllowedRootId.LocalAppData, @"Google\Chrome\User Data\Default\Cache")]
    [InlineData(AllowedRootId.LocalAppData, @"Vendor\App\Code Cache")]
    [InlineData(AllowedRootId.LocalAppData, @"{profile}\GPUCache")]
    [InlineData(AllowedRootId.LocalAppData, @"Vendor\Profiles\*\Cache")]
    [InlineData(AllowedRootId.WindowsTemp, @"MyApp\anything")]
    public void DefinitionRule_NarrowingWithinRoot_IsAllowed(AllowedRootId root, string relative)
    {
        var rule = new DefinitionPathRule(root, relative, IsMachineScope: false, MinAgeHours: 0);
        Assert.Equal(PolicyDecisionKind.Allowed, Evaluator().EvaluateDefinitionRule(rule).Kind);
    }

    [Theory]
    [InlineData(AllowedRootId.LocalAppData, @"..\..\Documents\Cache", PolicyReasonCodes.V1RelativeSegment)]
    [InlineData(AllowedRootId.LocalAppData, @"Vendor\..\App\Cache", PolicyReasonCodes.V1RelativeSegment)]
    [InlineData(AllowedRootId.LocalAppData, @"C:\Windows\Cache", PolicyReasonCodes.V1Absolute)]
    [InlineData(AllowedRootId.LocalAppData, @"\\server\share\Cache", PolicyReasonCodes.V1Absolute)]
    [InlineData(AllowedRootId.LocalAppData, @"%APPDATA%\Cache", PolicyReasonCodes.V1Absolute)]
    [InlineData(AllowedRootId.LocalAppData, @"*\App\Cache", PolicyReasonCodes.V1Wildcard)]
    [InlineData(AllowedRootId.LocalAppData, @"Vendor\a*b\Cache", PolicyReasonCodes.V1Wildcard)]
    [InlineData(AllowedRootId.LocalAppData, @"Vendor\{profile}\Cache", PolicyReasonCodes.V1Profile)]
    [InlineData(AllowedRootId.LocalAppData, @"Vendor\Network\Cache", PolicyReasonCodes.V3DeniedSegment)]
    [InlineData(AllowedRootId.LocalAppData, @"Vendor\Documents\Cache", PolicyReasonCodes.V3DeniedSegment)]
    [InlineData(AllowedRootId.LocalAppData, @"Cache", PolicyReasonCodes.V4TooShallow)]
    [InlineData(AllowedRootId.LocalAppData, @"Vendor\App\User Data", PolicyReasonCodes.V2LeafNotAllowed)]
    [InlineData(AllowedRootId.RoamingAppData, @"Vendor\Settings", PolicyReasonCodes.V2LeafNotAllowed)]
    public void DefinitionRule_WideningOrUnsafe_IsDenied(AllowedRootId root, string relative, string reason)
    {
        var rule = new DefinitionPathRule(root, relative, IsMachineScope: false, MinAgeHours: 0);
        var d = Evaluator().EvaluateDefinitionRule(rule);
        Assert.True(d.IsDenied);
        Assert.Equal(reason, d.ReasonCode);
    }

    [Fact]
    public void DefinitionRule_MachineScope_RequiresMachineRootAndMinAge()
    {
        var evaluator = Evaluator();
        Assert.Equal(PolicyReasonCodes.V6MachineScope,
            evaluator.EvaluateDefinitionRule(new DefinitionPathRule(AllowedRootId.WindowsTemp, "MyApp", true, 23)).ReasonCode);
        Assert.Equal(PolicyReasonCodes.V6MachineScope,
            evaluator.EvaluateDefinitionRule(new DefinitionPathRule(AllowedRootId.LocalAppData, @"Vendor\Cache", true, 48)).ReasonCode);
        Assert.False(evaluator.EvaluateDefinitionRule(new DefinitionPathRule(AllowedRootId.WindowsTemp, "MyApp", true, 24)).IsDenied);
    }

    [Fact]
    public void DefinitionRule_ResolvingIntoL1_IsDenied()
    {
        // MemoryDump 루트를 넓게 잡아 둔 환경에서도 정의 파일이 L1 폴더를 가리킬 수 없다.
        var d = Broad().EvaluateDefinitionRule(new DefinitionPathRule(AllowedRootId.MemoryDump, @"AppData\Roaming\Mozilla\Firefox\Profiles\x\key4.db", false, 0));
        Assert.Equal(PolicyReasonCodes.L1Path, d.ReasonCode);
    }
}

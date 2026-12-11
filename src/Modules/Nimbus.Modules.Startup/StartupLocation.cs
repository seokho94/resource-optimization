using Nimbus.Engine.Abstractions;

namespace Nimbus.Modules.Startup;

internal enum StartupSource { Run, Folder }

/// <summary>
/// F-06이 다루는 시작 위치(modules.md 3.2.2). Run 키 위치는 모두 64비트 뷰에서 경로 그대로 읽는다
/// (32비트 Run은 WOW6432Node 경로를 명시하므로 뷰 리디렉션에 의존하지 않는다).
/// 시작 폴더 위치는 <see cref="FolderRoot"/>(허용 루트 ID)의 파일을 열거하며, 승인 값 이름은 파일 이름이다.
/// </summary>
internal sealed record StartupLocation(string Id, string Hive, string RunKey, string ApprovedKey, ChangeScope Scope,
    StartupSource Source = StartupSource.Run, string? FolderRoot = null)
{
    public const string View = "64";
    private const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    /// <summary>패키지 앱 StartupTask 상태 위치(사용자 범위). 값은 [가정] 비공개 구조라 표시 전용으로만 쓴다.</summary>
    public const string PackagedRoot = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    public const string PackagedLocationId = "PackagedStartupTask";

    public static readonly StartupLocation RunUser = new("RunUser", "HKCU",
        @"Software\Microsoft\Windows\CurrentVersion\Run", Explorer + @"\Run", ChangeScope.User);

    public static readonly StartupLocation RunMachine64 = new("RunMachine64", "HKLM",
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", Explorer + @"\Run", ChangeScope.Machine);

    public static readonly StartupLocation RunMachine32 = new("RunMachine32", "HKLM",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Explorer + @"\Run32", ChangeScope.Machine);

    public static readonly StartupLocation FolderUser = new("StartupFolderUser", "HKCU", "", Explorer + @"\StartupFolder",
        ChangeScope.User, StartupSource.Folder, "StartupFolderUser");

    public static readonly StartupLocation FolderCommon = new("StartupFolderCommon", "HKLM", "", Explorer + @"\StartupFolder",
        ChangeScope.Machine, StartupSource.Folder, "StartupFolderCommon");

    public static readonly StartupLocation[] All = [RunUser, RunMachine64, RunMachine32, FolderUser, FolderCommon];

    public static StartupLocation? Find(string id) => All.FirstOrDefault(l => l.Id == id);

    /// <summary>Approved 값의 대상 참조에서 위치를 되찾는다.</summary>
    public static StartupLocation? Find(string hive, string approvedKey) =>
        All.FirstOrDefault(l => l.Hive == hive && string.Equals(l.ApprovedKey, approvedKey.Trim('\\'), StringComparison.OrdinalIgnoreCase));
}

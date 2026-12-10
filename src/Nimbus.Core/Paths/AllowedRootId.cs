namespace Nimbus.Core.Paths;

/// <summary>컴파일된 허용 루트(L2) ID. 실제 경로는 Platform이 <see cref="AllowedRootSet"/>으로 주입한다.</summary>
public enum AllowedRootId
{
    UserTemp,
    WindowsTemp,
    WerUser,
    WerMachine,
    ExplorerCache,
    MemoryDump,
    LocalAppData,
    RoamingAppData,
    UpdateDownload,
    RecycleBin,
}

/// <summary>허용 루트의 고정 속성. 경로 해석 규칙(환경 변수 표기)은 설명용이며 Platform이 확장한다.</summary>
public static class AllowedRootCatalog
{
    public static bool IsMachineScope(AllowedRootId id) => id switch
    {
        AllowedRootId.WindowsTemp or AllowedRootId.WerMachine or AllowedRootId.MemoryDump or AllowedRootId.UpdateDownload => true,
        _ => false,
    };

    /// <summary>해석 규칙(문서용). 하나의 ID가 여러 경로로 해석될 수 있다.</summary>
    public static IReadOnlyList<string> ResolutionTemplates(AllowedRootId id) => id switch
    {
        AllowedRootId.UserTemp => [@"%TEMP%"],
        AllowedRootId.WindowsTemp => [@"%WINDIR%\Temp"],
        AllowedRootId.WerUser => [@"%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive", @"%LOCALAPPDATA%\Microsoft\Windows\WER\ReportQueue"],
        AllowedRootId.WerMachine => [@"%ProgramData%\Microsoft\Windows\WER\ReportArchive", @"%ProgramData%\Microsoft\Windows\WER\ReportQueue"],
        AllowedRootId.ExplorerCache => [@"%LOCALAPPDATA%\Microsoft\Windows\Explorer"],
        AllowedRootId.MemoryDump => [@"%WINDIR%\Minidump"],
        AllowedRootId.LocalAppData => [@"%LOCALAPPDATA%"],
        AllowedRootId.RoamingAppData => [@"%APPDATA%"],
        AllowedRootId.UpdateDownload => [@"%WINDIR%\SoftwareDistribution\Download"],
        AllowedRootId.RecycleBin => [@"<drive>:\$Recycle.Bin"],
        _ => [],
    };
}

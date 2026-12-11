namespace Nimbus.Storage;

/// <summary>저장 경로 상수와 기본 루트 해석(architecture.md 5.1).</summary>
public static class NimbusPaths
{
    public const string ProductFolder = "Nimbus";
    public const string HistoryFolder = "history";
    public const string SessionsFolder = "sessions";
    public const string JournalFolder = "journal";
    public const string CorruptFolder = "corrupt";
    public const string RecoveryFolder = "recovery";

    /// <summary>%LocalAppData%\Nimbus\history</summary>
    public static string UserHistoryRoot() => Combine(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>%ProgramData%\Nimbus\history</summary>
    public static string MachineHistoryRoot() => Combine(Environment.SpecialFolder.CommonApplicationData);

    private static string Combine(Environment.SpecialFolder folder) =>
        Path.Combine(Environment.GetFolderPath(folder), ProductFolder, HistoryFolder);
}

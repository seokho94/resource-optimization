namespace Nimbus.Core.Platform;

public enum ElevatedStartStatus
{
    Started,

    /// <summary>사용자가 UAC 동의 화면에서 취소(ERROR_CANCELLED 1223).</summary>
    Cancelled,
    Failed,
}

/// <param name="ProcessId">시작한 프로세스 PID. <see cref="ElevatedStartStatus.Started"/>일 때만 의미가 있다.</param>
/// <param name="Win32Error">실패·취소 시 Win32 오류 코드.</param>
public readonly record struct ElevatedStartResult(ElevatedStartStatus Status, int ProcessId, int Win32Error);

/// <summary>상승(runas)으로 프로세스를 시작한다. architecture.md 3.1절: ShellExecuteEx + SEE_MASK_NOCLOSEPROCESS.</summary>
public interface IElevatedProcessStarter
{
    ElevatedStartResult Start(string executablePath, string arguments);
}

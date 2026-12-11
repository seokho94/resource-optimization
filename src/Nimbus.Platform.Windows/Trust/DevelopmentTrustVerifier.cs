#if DEBUG
using Microsoft.Win32.SafeHandles;
using Nimbus.Core.Platform;
using Nimbus.Core.Trust;
using Nimbus.Platform.Windows.Info;

namespace Nimbus.Platform.Windows.Trust;

/// <summary>
/// Debug 개발 모드 전용: Program Files 설치 없이 빌드 출력 폴더의 작업자·UI를 허용한다.
/// 경로(빌드 출력 루트 아래)와 파일 이름만 확인하고 해시·ACL은 보지 않는다.
/// <c>#if DEBUG</c>로만 컴파일되며 Release 산출물에는 이 형식이 존재하지 않는다(build/verify-release-no-dev-mode.ps1이 확인).
/// </summary>
public sealed class DevelopmentTrustVerifier : IBinaryTrustVerifier
{
    private readonly string _outputRoot;
    private readonly IProcessInspector _processInspector;

    /// <param name="outputRoot">허용할 빌드 출력 루트. null이면 <see cref="FindDefaultOutputRoot"/>.</param>
    public DevelopmentTrustVerifier(string? outputRoot = null, IProcessInspector? processInspector = null)
    {
        _outputRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputRoot ?? FindDefaultOutputRoot()));
        _processInspector = processInspector ?? new WindowsProcessInspector();
    }

    /// <summary>실행 파일 위로 올라가며 처음 만나는 <c>artifacts</c> 폴더(ArtifactsPath), 없으면 실행 폴더.</summary>
    public static string FindDefaultOutputRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (string.Equals(dir.Name, "artifacts", StringComparison.OrdinalIgnoreCase))
                return dir.FullName;
        }
        return AppContext.BaseDirectory;
    }

    public TrustResult VerifyFile(string fullPath, TrustPurpose purpose)
    {
        string path;
        try
        {
            path = Path.GetFullPath(fullPath);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Fail(TrustFailure.PathNotAllowed);
        }

        if (!path.StartsWith(_outputRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return Fail(TrustFailure.PathNotAllowed, path);

        string[] expected = purpose switch
        {
            TrustPurpose.ElevatedWorker => ["Nimbus.Elevated.exe"],
            TrustPurpose.ScheduledCleaner => ["Nimbus.Scheduled.exe"],
            // 개발 도구(tools/Nimbus.DevCli)도 UI 역할로 작업자에 연결해 볼 수 있다. 이 클래스는 Debug 빌드에만 있다.
            TrustPurpose.UiClient => ["Nimbus.Ui.exe", "Nimbus.DevCli.exe"],
            _ => [],
        };
        if (expected.Length > 0 && !expected.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
            return Fail(TrustFailure.PurposeMismatch, path);

        SafeFileHandle handle;
        try
        {
            handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Fail(TrustFailure.FileNotFound, path);
        }

        return new TrustResult(true, TrustFailure.None, path, null, handle);
    }

    public TrustResult VerifyProcess(int processId, TrustPurpose purpose)
    {
        ProcessInfo? info = _processInspector.Query(processId);
        if (info?.ImagePath is null)
            return Fail(TrustFailure.ProcessUnavailable);

        TrustResult result = VerifyFile(info.ImagePath, purpose);
        result.PinnedHandle?.Dispose();
        return result with { PinnedHandle = null };
    }

    private static TrustResult Fail(TrustFailure failure, string? path = null) => new(false, failure, path, null, null);
}
#endif
